using System.Collections.ObjectModel;
using AuraBar.WinUI.Interop;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;

namespace AuraBar.WinUI.Services;

public enum ClipboardEntryKind
{
    Text,
    Link,
    File
}

public sealed class ClipboardHistoryEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public ClipboardEntryKind Kind { get; init; }
    public string Content { get; init; } = string.Empty;
    public string PreviewText { get; init; } = string.Empty;
    public string SecondaryPath { get; init; } = string.Empty;
    public DateTime CopiedAt { get; init; } = DateTime.Now;
    public bool IsPinned { get; set; }

    public string TimeFormatted => CopiedAt.ToString("HH:mm:ss");
    public string KindBadge => Kind switch
    {
        ClipboardEntryKind.Link => "Link",
        ClipboardEntryKind.File => "Arquivo",
        _ => "Texto"
    };
    public string IconGlyph => Kind switch
    {
        ClipboardEntryKind.Link => "\uE774",
        ClipboardEntryKind.File => "\uE8A5",
        _ => "\uE77F"
    };
}

/// <summary>
/// Monitora e armazena o histórico da Área de Transferência do Windows (textos, links e arquivos copiados)
/// com suporte a fixar itens, recopiar em 1 clique, abrir links/arquivos/pastas e enviar à IA.
/// </summary>
public sealed class ClipboardHistoryService
{
    private const int MaxEntries = 45;
    private DispatcherQueueTimer? _pollTimer;
    private uint _lastSeq;
    private bool _suppressNextCapture;

    public ObservableCollection<ClipboardHistoryEntry> Entries { get; } = [];
    public event Action? HistoryChanged;

    public void AttachDispatcher(DispatcherQueue dispatcher)
    {
        if (_pollTimer != null) return;
        _lastSeq = NativeMethods.GetClipboardSequenceNumber();
        _ = CaptureCurrentAsync();

        _pollTimer = dispatcher.CreateTimer();
        _pollTimer.Interval = TimeSpan.FromMilliseconds(500);
        _pollTimer.Tick += async (_, _) =>
        {
            uint seq = NativeMethods.GetClipboardSequenceNumber();
            if (seq == _lastSeq) return;
            _lastSeq = seq;

            if (_suppressNextCapture)
            {
                _suppressNextCapture = false;
                return;
            }

            await CaptureCurrentAsync();
        };
        _pollTimer.Start();
    }

    public async Task CaptureCurrentAsync()
    {
        try
        {
            var dataView = Clipboard.GetContent();
            if (dataView == null) return;

            if (dataView.Contains(StandardDataFormats.StorageItems))
            {
                var items = await dataView.GetStorageItemsAsync();
                if (items != null && items.Count > 0)
                {
                    string firstPath = items[0].Path ?? items[0].Name;
                    string joined = string.Join(Environment.NewLine, items.Select(i => i.Path ?? i.Name));
                    string preview = items.Count == 1
                        ? Path.GetFileName(firstPath)
                        : $"{Path.GetFileName(firstPath)} (+{items.Count - 1} arquivo(s))";

                    AddOrPromote(new ClipboardHistoryEntry
                    {
                        Kind = ClipboardEntryKind.File,
                        Content = joined,
                        PreviewText = string.IsNullOrWhiteSpace(preview) ? firstPath : preview,
                        SecondaryPath = firstPath,
                        CopiedAt = DateTime.Now
                    });
                    return;
                }
            }

            if (dataView.Contains(StandardDataFormats.Text))
            {
                string text = (await dataView.GetTextAsync()) ?? string.Empty;
                string trimmed = text.Trim();
                if (string.IsNullOrWhiteSpace(trimmed)) return;

                bool isLink = Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                              (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

                string singleLine = trimmed.Replace("\r\n", " ↵ ").Replace("\n", " ↵ ");
                if (singleLine.Length > 140) singleLine = singleLine[..140] + "…";

                AddOrPromote(new ClipboardHistoryEntry
                {
                    Kind = isLink ? ClipboardEntryKind.Link : ClipboardEntryKind.Text,
                    Content = text,
                    PreviewText = singleLine,
                    SecondaryPath = isLink ? trimmed : $"{trimmed.Length} caracteres",
                    CopiedAt = DateTime.Now
                });
            }
        }
        catch
        {
            // Ignora bloqueios temporários de clipboard por outros apps
        }
    }

    private void AddOrPromote(ClipboardHistoryEntry entry)
    {
        var existing = Entries.FirstOrDefault(e => string.Equals(e.Content, entry.Content, StringComparison.Ordinal));
        bool wasPinned = existing?.IsPinned ?? false;
        if (existing != null)
            Entries.Remove(existing);

        entry.IsPinned = wasPinned;
        Entries.Insert(0, entry);

        // Mantém itens fixados sempre preservados ao podar o limite
        while (Entries.Count > MaxEntries)
        {
            var lastUnpinned = Entries.LastOrDefault(e => !e.IsPinned);
            if (lastUnpinned == null) break;
            Entries.Remove(lastUnpinned);
        }

        HistoryChanged?.Invoke();
    }

    public void CopyBackToClipboard(ClipboardHistoryEntry entry)
    {
        try
        {
            _suppressNextCapture = true;
            var dp = new DataPackage();
            dp.SetText(entry.Content);
            Clipboard.SetContent(dp);
        }
        catch { }
    }

    public void TogglePin(ClipboardHistoryEntry entry)
    {
        entry.IsPinned = !entry.IsPinned;
        HistoryChanged?.Invoke();
    }

    public void Remove(ClipboardHistoryEntry entry)
    {
        Entries.Remove(entry);
        HistoryChanged?.Invoke();
    }

    public void ClearUnpinned()
    {
        var toRemove = Entries.Where(e => !e.IsPinned).ToList();
        foreach (var item in toRemove)
            Entries.Remove(item);
        HistoryChanged?.Invoke();
    }
}

