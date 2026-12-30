using System.Globalization;
using System.Text;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using Windows.ApplicationModel.DataTransfer;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Busca rápida categorizada da RRZC BAR (Todos, Apps, Arquivos, Imagens, Músicas, Vídeos, Documentos, Configurações):
/// - Indexação paralela/incremental por pasta (compatível com OneDrive / ReparsePoint)
/// - Busca insensível a acentos, por nome, pasta, palavra-chave de categoria e extensão (.mp3, mp3, .pdf, etc.)
/// - Descoberta completa de apps instalados (Menu Iniciar .lnk + Microsoft Store/UWP via shell:AppsFolder)
/// </summary>
public sealed class SearchService : ISearchService
{
    private sealed record IndexedFile(
        string Name,
        string NormalizedName,
        string Extension,
        string FullPath,
        string FolderLabel,
        string SearchExtra,
        SearchCategory MediaCategory,
        SearchResultKind Kind,
        string IconGlyph,
        string AccentHex,
        string Badge,
        DateTime LastWriteUtc);

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".tif", ".tiff", ".heic", ".avif", ".psd", ".raw", ".jfif"
    };

    private static readonly HashSet<string> MusicExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma", ".opus", ".mid", ".midi", ".alac", ".aiff", ".amr", ".weba"
    };

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".mpg", ".mpeg", ".3gp", ".ts", ".mts"
    };

    private static readonly HashSet<string> DocumentExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf",
        ".odt", ".ods", ".odp", ".csv", ".epub", ".json", ".xml", ".yaml", ".yml", ".log", ".html", ".htm"
    };

    private static readonly HashSet<string> IgnoredDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".vs", ".vscode", ".idea", "bin", "obj", "packages",
        "$RECYCLE.BIN", "System Volume Information", "AppData", "__pycache__", ".venv", "venv",
        "Windows", "ProgramData", "Program Files", "Program Files (x86)"
    };

    private readonly ISettingsService _settings;
    private readonly ISystemControlService _systemControl;
    private readonly List<(string Name, string Path)> _discoveredApps = [];
    private readonly List<IndexedFile> _indexedFiles = [];
    private int _indexStarted;

    public event Action<string>? AskAiRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ToggleControlCenterRequested;
    public event Action? IndexUpdated;

    public SearchService(ISettingsService settings, ISystemControlService systemControl)
    {
        _settings = settings;
        _systemControl = systemControl;
    }

    public void EnsureIndexedAsync()
    {
        if (Interlocked.Exchange(ref _indexStarted, 1) == 1) return;

        // Indexa apps e arquivos em paralelo para disponibilidade imediata
        Task.Run(() =>
        {
            IndexApps();
            IndexUpdated?.Invoke();
        });

        Task.Run(IndexUserFilesIncremental);
    }

    private void IndexApps()
    {
        var found = new Dictionary<string, (string Name, string Path)>(StringComparer.OrdinalIgnoreCase);

        // 1. Atalhos clássicos (.lnk) do Menu Iniciar e Área de Trabalho (preferidos para extração de ícone .lnk)
        var lnkRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };

        foreach (var root in lnkRoots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileNameWithoutExtension(file).Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (IsUnwantedAppName(name)) continue;

                    if (!found.ContainsKey(name))
                        found[name] = (name, file);
                }
            }
            catch { }
        }

        // 2. Todos os aplicativos de shell:AppsFolder (inclui Microsoft Store, MSIX, UWP e Win32)
        foreach (var (name, target) in ShellAppsInterop.EnumerateShellApps())
        {
            if (string.IsNullOrWhiteSpace(name) || IsUnwantedAppName(name)) continue;
            if (!found.ContainsKey(name))
                found[name] = (name, target);
        }

        var ordered = found.Values
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        lock (_discoveredApps)
        {
            _discoveredApps.Clear();
            _discoveredApps.AddRange(ordered);
        }
    }

    private static bool IsUnwantedAppName(string name)
        => name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Desinstalar", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Readme", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Help", StringComparison.OrdinalIgnoreCase);

    private void IndexUserFilesIncremental()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidateRoots = new List<(string Path, string Label)>();

        void AddRoot(string? path, string label)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                if (Directory.Exists(full) &&
                    !candidateRoots.Any(r => r.Path.Equals(full, StringComparison.OrdinalIgnoreCase)))
                {
                    candidateRoots.Add((full, label));
                }
            }
            catch { }
        }

        // Prioriza bibliotecas de mídia e Downloads primeiro para busca instantânea
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Músicas");
        AddRoot(Path.Combine(userProfile, "Music"), "Músicas");
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonMusic), "Músicas Públicas");

        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vídeos");
        AddRoot(Path.Combine(userProfile, "Videos"), "Vídeos");
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonVideos), "Vídeos Públicos");

        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Imagens");
        AddRoot(Path.Combine(userProfile, "Pictures"), "Imagens");
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonPictures), "Imagens Públicas");

        AddRoot(Path.Combine(userProfile, "Downloads"), "Downloads");
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Área de Trabalho");
        AddRoot(Path.Combine(userProfile, "Desktop"), "Área de Trabalho");

        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documentos");
        AddRoot(Path.Combine(userProfile, "Documents"), "Documentos");
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), "Documentos Públicos");

        // OneDrive (inclui subpastas como OneDrive\Music, OneDrive\Videos, etc.)
        AddRoot(Path.Combine(userProfile, "OneDrive"), "OneDrive");
        string? oneDriveEnv = Environment.GetEnvironmentVariable("OneDrive");
        AddRoot(oneDriveEnv, "OneDrive");

        const int maxPerRoot = 4000;
        const int maxTotal = 25000;
        const int maxDepth = 6;

        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allCollected = new List<IndexedFile>(2048);

        foreach (var (rootPath, rootLabel) in candidateRoots)
        {
            if (allCollected.Count >= maxTotal) break;

            var rootBucket = new List<IndexedFile>(256);
            ScanDirectory(rootPath, rootLabel, 0, maxDepth, maxPerRoot, seenFiles, visitedDirs, rootBucket);

            if (rootBucket.Count > 0)
            {
                allCollected.AddRange(rootBucket);
                var snapshot = allCollected
                    .OrderByDescending(f => f.LastWriteUtc)
                    .ToList();

                lock (_indexedFiles)
                {
                    _indexedFiles.Clear();
                    _indexedFiles.AddRange(snapshot);
                }

                IndexUpdated?.Invoke();
            }
        }
    }

    private static void ScanDirectory(
        string dirPath,
        string rootLabel,
        int depth,
        int maxDepth,
        int maxFilesInRoot,
        HashSet<string> seenFiles,
        HashSet<string> visitedDirs,
        List<IndexedFile> output)
    {
        if (depth > maxDepth || output.Count >= maxFilesInRoot) return;
        if (!visitedDirs.Add(dirPath)) return;

        try
        {
            foreach (var filePath in Directory.EnumerateFiles(dirPath))
            {
                if (output.Count >= maxFilesInRoot) return;
                if (!seenFiles.Add(filePath)) continue;

                string ext = Path.GetExtension(filePath);
                if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".ini", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".db", StringComparison.OrdinalIgnoreCase))
                    continue;

                string name = Path.GetFileName(filePath);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith('.') || name.StartsWith("~$")) continue;

                DateTime lastWrite = DateTime.MinValue;
                try { lastWrite = File.GetLastWriteTimeUtc(filePath); } catch { }

                var (mediaCat, kind, glyph, accent, badge, keywords) = ClassifyFile(ext);
                string parentName = Path.GetFileName(dirPath);
                string folderLabel = string.IsNullOrWhiteSpace(parentName) || parentName.Equals(rootLabel, StringComparison.OrdinalIgnoreCase)
                    ? rootLabel
                    : $"{rootLabel} • {parentName}";

                string extClean = ext.TrimStart('.').ToLowerInvariant();
                string normalizedName = NormalizeText(name);
                string searchExtra = NormalizeText($"{folderLabel} {badge} {keywords} {ext} {extClean}");

                output.Add(new IndexedFile(
                    Name: name,
                    NormalizedName: normalizedName,
                    Extension: ext.ToLowerInvariant(),
                    FullPath: filePath,
                    FolderLabel: folderLabel,
                    SearchExtra: searchExtra,
                    MediaCategory: mediaCat,
                    Kind: kind,
                    IconGlyph: glyph,
                    AccentHex: accent,
                    Badge: badge,
                    LastWriteUtc: lastWrite));
            }
        }
        catch { }

        if (depth >= maxDepth) return;

        try
        {
            foreach (var subDir in Directory.EnumerateDirectories(dirPath))
            {
                if (output.Count >= maxFilesInRoot) return;
                string dirName = Path.GetFileName(subDir);
                if (string.IsNullOrWhiteSpace(dirName) || dirName.StartsWith('.') || IgnoredDirNames.Contains(dirName))
                    continue;

                try
                {
                    // IMPORTANTE: NÃO ignorar FileAttributes.ReparsePoint pois pastas do OneDrive
                    // no Windows 11 possuem ReparsePoint (Cloud Files On-Demand).
                    var attrs = File.GetAttributes(subDir);
                    if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                        continue;
                }
                catch { continue; }

                ScanDirectory(subDir, rootLabel, depth + 1, maxDepth, maxFilesInRoot, seenFiles, visitedDirs, output);
            }
        }
        catch { }
    }

    private static (SearchCategory Category, SearchResultKind Kind, string Glyph, string Accent, string Badge, string Keywords) ClassifyFile(string ext)
    {
        if (ImageExts.Contains(ext))
            return (SearchCategory.Images, SearchResultKind.Image, "\uE91B", "#F472B6", "Imagem", "imagem imagens foto fotos picture image");
        if (MusicExts.Contains(ext))
            return (SearchCategory.Music, SearchResultKind.Music, "\uE8D6", "#34D399", "Música", "musica musicas audio som song track");
        if (VideoExts.Contains(ext))
            return (SearchCategory.Videos, SearchResultKind.Video, "\uE714", "#FB923C", "Vídeo", "video videos filme movie clip");
        if (DocumentExts.Contains(ext))
            return (SearchCategory.Documents, SearchResultKind.Document, "\uE8A5", "#60A5FA", "Documento", "documento documentos texto planilha apresentacao doc");
        return (SearchCategory.Files, SearchResultKind.File, "\uE7C3", "#94A3B8", "Arquivo", "arquivo arquivos file");
    }

    public IReadOnlyList<(string Name, string Path)> GetDiscoveredApps()
    {
        EnsureIndexedAsync();
        lock (_discoveredApps)
            return _discoveredApps.ToList();
    }

    public bool IsPinned(string targetPath, string? name = null)
    {
        return _settings.Current.PinnedApps.Any(a =>
            (!string.IsNullOrWhiteSpace(targetPath) && string.Equals(a.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(name) && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)));
    }

    public bool TogglePinApp(string name, string targetPath, string iconGlyph = "\uE71D", string accentHex = "#38BDF8")
    {
        if (string.IsNullOrWhiteSpace(targetPath) && string.IsNullOrWhiteSpace(name))
            return false;

        bool nowPinned = false;
        _settings.Update(cfg =>
        {
            var existing = cfg.PinnedApps.FirstOrDefault(a =>
                (!string.IsNullOrWhiteSpace(targetPath) && string.Equals(a.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(name) && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)));

            if (existing != null)
            {
                cfg.PinnedApps.Remove(existing);
                nowPinned = false;
            }
            else
            {
                string displayName = string.IsNullOrWhiteSpace(name)
                    ? Path.GetFileNameWithoutExtension(targetPath)
                    : name.Trim();

                cfg.PinnedApps.Add(new PinnedApp
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Name = string.IsNullOrWhiteSpace(displayName) ? "App" : displayName,
                    TargetPath = targetPath.Trim(),
                    IconGlyph = string.IsNullOrWhiteSpace(iconGlyph) ? "\uE71D" : iconGlyph,
                    AccentHex = string.IsNullOrWhiteSpace(accentHex) ? "#38BDF8" : accentHex,
                    UseRealIcon = !targetPath.StartsWith("ms-", StringComparison.OrdinalIgnoreCase),
                    ProcessName = targetPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : Path.GetFileNameWithoutExtension(targetPath)
                });
                nowPinned = true;
            }
        });

        return nowPinned;
    }

    public void OpenContainingFolder(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        _systemControl.LaunchTarget("explorer.exe", $"/select,\"{filePath}\"");
    }

    public IReadOnlyList<SearchResultItem> Search(string rawQuery, SearchCategory category = SearchCategory.All)
    {
        EnsureIndexedAsync();
        string query = (rawQuery ?? string.Empty).Trim();
        string normQuery = NormalizeText(query);
        bool hasQuery = !string.IsNullOrEmpty(normQuery);
        var results = new List<SearchResultItem>();

        // 1. Calculadora segura (somente em Todos)
        if (category == SearchCategory.All && hasQuery && TryEvaluateMath(query, out double mathValue))
        {
            string formatted = mathValue.ToString("G12", CultureInfo.CurrentCulture);
            results.Add(new SearchResultItem
            {
                Title = formatted,
                Subtitle = $"Resultado de: {query} (clique para copiar)",
                IconGlyph = "\uE8EF",
                AccentHex = "#A78BFA",
                Kind = SearchResultKind.Calculator,
                Category = SearchCategory.All,
                CategoryBadge = "Calc",
                Target = formatted,
                Score = 1000,
                CustomAction = () =>
                {
                    try
                    {
                        var dp = new DataPackage();
                        dp.SetText(formatted);
                        Clipboard.SetContent(dp);
                    }
                    catch { }
                }
            });
        }

        // 2. Aplicativos (Todos ou Apps)
        if (category is SearchCategory.All or SearchCategory.Apps)
        {
            var addedAppNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var app in _settings.Current.PinnedApps)
            {
                int score = ScoreNormalized(normQuery, NormalizeText(app.Name), NormalizeText(app.TargetPath));
                if (score > 0 || !hasQuery)
                {
                    addedAppNames.Add(app.Name);
                    results.Add(new SearchResultItem
                    {
                        Title = app.Name,
                        Subtitle = $"Fixado na barra • {app.TargetPath}",
                        IconGlyph = app.IconGlyph,
                        AccentHex = app.AccentHex,
                        Kind = SearchResultKind.PinnedApp,
                        Category = SearchCategory.Apps,
                        CategoryBadge = "Fixado",
                        Target = app.TargetPath,
                        Arguments = app.Arguments,
                        Score = !hasQuery ? 220 : score + 200,
                        CanPinToDock = true,
                        IsPinnedToDock = true
                    });
                }
            }

            List<(string Name, string Path)> appSnapshot;
            lock (_discoveredApps)
                appSnapshot = _discoveredApps.ToList();

            int addedInstalled = 0;
            foreach (var (name, path) in appSnapshot)
            {
                if (addedAppNames.Contains(name)) continue;

                int score = hasQuery ? ScoreNormalized(normQuery, NormalizeText(name), string.Empty) : 100;
                if (score > 0 && (hasQuery || category == SearchCategory.Apps))
                {
                    bool pinned = IsPinned(path, name);
                    results.Add(new SearchResultItem
                    {
                        Title = name,
                        Subtitle = pinned ? "Fixado na barra • Aplicativo instalado" : "Aplicativo instalado",
                        IconGlyph = "\uE71D",
                        AccentHex = "#38BDF8",
                        Kind = SearchResultKind.InstalledApp,
                        Category = SearchCategory.Apps,
                        CategoryBadge = "App",
                        Target = path,
                        Score = hasQuery ? score + 110 : 120,
                        CanPinToDock = true,
                        IsPinnedToDock = pinned
                    });

                    if (!hasQuery && ++addedInstalled >= 40)
                        break;
                }
            }
        }

        // 3. Configurações e Comandos do Sistema (Todos ou Configurações)
        if (category is SearchCategory.All or SearchCategory.Settings)
        {
            foreach (var cmd in BuildSettingsAndCommands())
            {
                int score = ScoreNormalized(normQuery, NormalizeText(cmd.Title), NormalizeText($"{cmd.Subtitle} configuracao configuracoes settings"));
                if (score > 0 || !hasQuery)
                {
                    cmd.Score = !hasQuery
                        ? (category == SearchCategory.Settings ? 180 : 110)
                        : score + (category == SearchCategory.Settings ? 180 : 120);
                    results.Add(cmd);
                }
            }
        }

        // 4. Arquivos, Imagens, Músicas, Vídeos e Documentos
        if (category is SearchCategory.All or SearchCategory.Files or SearchCategory.Images or SearchCategory.Music or SearchCategory.Videos or SearchCategory.Documents)
        {
            List<IndexedFile> fileSnapshot;
            lock (_indexedFiles)
                fileSnapshot = _indexedFiles.ToList();

            int addedFiles = 0;
            int emptyLimit = category == SearchCategory.All ? 8 : 40;
            string extQuery = normQuery.StartsWith('.') ? normQuery : "." + normQuery;

            foreach (var file in fileSnapshot)
            {
                if (!MatchesFileCategory(file, category))
                    continue;

                if (!hasQuery)
                {
                    results.Add(CreateFileResult(file, 95 - addedFiles));
                    if (++addedFiles >= emptyLimit)
                        break;
                }
                else
                {
                    int score = ScoreFileMatch(normQuery, extQuery, file);
                    if (score > 0)
                    {
                        results.Add(CreateFileResult(file, score + (category == SearchCategory.All ? 95 : 170)));
                        if (++addedFiles >= 50)
                            break;
                    }
                }
            }
        }

        // 5. Perguntar à IA & Pesquisa Web (em Todos quando há texto digitado)
        if (category == SearchCategory.All && hasQuery)
        {
            results.Add(new SearchResultItem
            {
                Title = $"Perguntar à IA: \"{query}\"",
                Subtitle = $"Assistente ({_settings.Current.AiModel})",
                IconGlyph = "\uE99A",
                AccentHex = "#C084FC",
                Kind = SearchResultKind.AskAi,
                Category = SearchCategory.All,
                CategoryBadge = "IA",
                Target = query,
                Score = 75,
                CustomAction = () => AskAiRequested?.Invoke(query)
            });

            results.Add(new SearchResultItem
            {
                Title = $"Pesquisar na Web: \"{query}\"",
                Subtitle = "Abrir no navegador padrão",
                IconGlyph = "\uE774",
                AccentHex = "#0EA5E9",
                Kind = SearchResultKind.WebSearch,
                Category = SearchCategory.All,
                CategoryBadge = "Web",
                Target = string.Format(_settings.Current.WebSearchUrlTemplate, Uri.EscapeDataString(query)),
                Score = 40
            });
        }

        int maxResults = category == SearchCategory.All ? 25 : 40;
        return results.OrderByDescending(r => r.Score).Take(maxResults).ToList();
    }

    private static int ScoreFileMatch(string normQuery, string extQuery, IndexedFile file)
    {
        // Correspondência exata por extensão (ex: ".mp3", "mp3", ".pdf", "png")
        if (!string.IsNullOrEmpty(file.Extension) &&
            (file.Extension.Equals(extQuery, StringComparison.OrdinalIgnoreCase) ||
             file.Extension.Equals(normQuery, StringComparison.OrdinalIgnoreCase)))
        {
            return 340;
        }

        return ScoreNormalized(normQuery, file.NormalizedName, file.SearchExtra);
    }

    private static bool MatchesFileCategory(IndexedFile file, SearchCategory selected) => selected switch
    {
        SearchCategory.All => true,
        SearchCategory.Files => true,
        SearchCategory.Images => file.MediaCategory == SearchCategory.Images,
        SearchCategory.Music => file.MediaCategory == SearchCategory.Music,
        SearchCategory.Videos => file.MediaCategory == SearchCategory.Videos,
        SearchCategory.Documents => file.MediaCategory == SearchCategory.Documents,
        _ => false
    };

    private static SearchResultItem CreateFileResult(IndexedFile file, int score) => new()
    {
        Title = file.Name,
        Subtitle = $"{file.FolderLabel} • {file.FullPath}",
        IconGlyph = file.IconGlyph,
        AccentHex = file.AccentHex,
        Kind = file.Kind,
        Category = file.MediaCategory,
        CategoryBadge = file.Badge,
        Target = file.FullPath,
        Score = score
    };

    public void Execute(SearchResultItem item)
    {
        if (item.CustomAction != null)
        {
            item.CustomAction.Invoke();
            return;
        }
        _systemControl.LaunchTarget(item.Target, item.Arguments);
    }

    private List<SearchResultItem> BuildSettingsAndCommands() =>
    [
        new() { Title = "Configurações & Neon da RRZC BAR", Subtitle = "Temas, posição, bordas neon, dock e IA", IconGlyph = "\uE713", AccentHex = "#A78BFA", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", CustomAction = () => OpenSettingsRequested?.Invoke() },
        new() { Title = "Central de Controle", Subtitle = "Abrir toggles rápidos da RRZC BAR", IconGlyph = "\uE9E9", AccentHex = "#38BDF8", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", CustomAction = () => ToggleControlCenterRequested?.Invoke() },
        new() { Title = "Configurações do Windows", Subtitle = "Sistema • Painel principal", IconGlyph = "\uE713", AccentHex = "#38BDF8", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:" },
        new() { Title = "Tela e Monitores", Subtitle = "Resolução, escala DPI e múltiplos monitores", IconGlyph = "\uE7F4", AccentHex = "#38BDF8", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:display" },
        new() { Title = "Som e Áudio", Subtitle = "Dispositivos de saída, volume e microfone", IconGlyph = "\uE767", AccentHex = "#34D399", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:sound" },
        new() { Title = "Configurações de Wi-Fi", Subtitle = "Abrir rede sem fio do Windows", IconGlyph = "\uE701", AccentHex = "#38BDF8", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:network-wifi" },
        new() { Title = "Configurações de Bluetooth", Subtitle = "Dispositivos sem fio pareados", IconGlyph = "\uE702", AccentHex = "#60A5FA", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:bluetooth" },
        new() { Title = "Hotspot Móvel", Subtitle = "Compartilhar conexão de internet", IconGlyph = "\uE704", AccentHex = "#34D399", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:network-mobilehotspot" },
        new() { Title = "Personalização e Cores", Subtitle = "Papel de parede, cores e tema do Windows", IconGlyph = "\uE790", AccentHex = "#EC4899", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:personalization" },
        new() { Title = "Aplicativos Instalados", Subtitle = "Gerenciar e desinstalar programas", IconGlyph = "\uE71D", AccentHex = "#60A5FA", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:appsfeatures" },
        new() { Title = "Aplicativos de Inicialização", Subtitle = "Controlar apps que iniciam com o Windows", IconGlyph = "\uE7E8", AccentHex = "#F59E0B", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:startupapps" },
        new() { Title = "Armazenamento", Subtitle = "Espaço em disco e limpeza", IconGlyph = "\uEDA2", AccentHex = "#94A3B8", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:storagesense" },
        new() { Title = "Energia e Bateria", Subtitle = "Suspensão, plano de energia e consumo", IconGlyph = "\uE83F", AccentHex = "#10B981", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:powersleep" },
        new() { Title = "Privacidade e Segurança", Subtitle = "Permissões de câmera, microfone e segurança", IconGlyph = "\uE72E", AccentHex = "#F43F5E", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:privacy" },
        new() { Title = "Windows Update", Subtitle = "Verificar atualizações do sistema", IconGlyph = "\uE895", AccentHex = "#0EA5E9", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:windowsupdate" },
        new() { Title = "Data, Hora e Idioma", Subtitle = "Fuso horário, região e teclado", IconGlyph = "\uE823", AccentHex = "#A78BFA", Kind = SearchResultKind.Setting, Category = SearchCategory.Settings, CategoryBadge = "Config", Target = "ms-settings:dateandtime" },
        new() { Title = "Alternar Modo Escuro / Claro", Subtitle = "Ação rápida • Tema Windows", IconGlyph = "\uE708", AccentHex = "#F59E0B", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.ToggleDarkMode(out _) },
        new() { Title = "Silenciar / Ativar Microfone", Subtitle = "Ação rápida • CoreAudio", IconGlyph = "\uE720", AccentHex = "#FB7185", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.ToggleMicrophoneMute(out _) },
        new() { Title = "Privacidade da Câmera", Subtitle = "Alternar permissão da câmera", IconGlyph = "\uE714", AccentHex = "#FBBF24", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.ToggleCameraAccess(out _) },
        new() { Title = "Privacidade de Localização", Subtitle = "Alternar permissão de localização", IconGlyph = "\uE707", AccentHex = "#10B981", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.ToggleLocationAccess(out _) },
        new() { Title = "Captura de Tela", Subtitle = "Abrir Ferramenta de Captura", IconGlyph = "\uE722", AccentHex = "#22D3EE", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.OpenScreenClip() },
        new() { Title = "Bloquear Computador", Subtitle = "Windows Lock Screen", IconGlyph = "\uE72E", AccentHex = "#94A3B8", Kind = SearchResultKind.SystemCommand, Category = SearchCategory.Settings, CategoryBadge = "Ação", CustomAction = () => _systemControl.LockScreen() }
    ];

    public static string NormalizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        string formD = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (char ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private static int ScoreNormalized(string normQuery, string normTitle, string normExtra)
    {
        if (string.IsNullOrEmpty(normQuery)) return 0;

        if (normTitle == normQuery) return 500;
        if (normTitle.StartsWith(normQuery, StringComparison.Ordinal)) return 360;
        if (normTitle.Contains(normQuery, StringComparison.Ordinal)) return 240;

        // Suporte a múltiplas palavras (ex: "musica rock", "foto ferias")
        if (normQuery.Contains(' '))
        {
            var tokens = normQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > 1 && tokens.All(tok =>
                normTitle.Contains(tok, StringComparison.Ordinal) ||
                normExtra.Contains(tok, StringComparison.Ordinal)))
            {
                return 210;
            }
        }

        if (normExtra.Contains(normQuery, StringComparison.Ordinal)) return 140;

        int qi = 0, consec = 0;
        for (int ti = 0; ti < normTitle.Length && qi < normQuery.Length; ti++)
        {
            if (normTitle[ti] == normQuery[qi]) { qi++; consec += 10; }
        }
        if (qi == normQuery.Length) return 110 + consec;

        return 0;
    }

    public static bool TryEvaluateMath(string input, out double result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(input)) return false;

        string expr = input.Trim().Replace(',', '.');
        bool looksLikeMath = expr.Any(char.IsDigit) &&
                             (expr.Contains('+') || expr.Contains('-') || expr.Contains('*') ||
                              expr.Contains('/') || expr.Contains('%') || expr.Contains('^') ||
                              expr.Contains("sqrt", StringComparison.OrdinalIgnoreCase) ||
                              expr.Contains("sin", StringComparison.OrdinalIgnoreCase) ||
                              expr.Contains("cos", StringComparison.OrdinalIgnoreCase) ||
                              expr.Contains("abs", StringComparison.OrdinalIgnoreCase));
        if (!looksLikeMath) return false;

        try
        {
            var parser = new MathParser(expr);
            result = parser.ParseExpression();
            parser.SkipWhitespace();
            return parser.IsAtEnd && !double.IsNaN(result) && !double.IsInfinity(result);
        }
        catch
        {
            return false;
        }
    }

    private sealed class MathParser(string text)
    {
        private int _pos;
        public bool IsAtEnd => _pos >= text.Length;
        public void SkipWhitespace() { while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++; }

        public double ParseExpression()
        {
            double left = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Match('+')) left += ParseTerm();
                else if (Match('-')) left -= ParseTerm();
                else break;
            }
            return left;
        }

        private double ParseTerm()
        {
            double left = ParsePower();
            while (true)
            {
                SkipWhitespace();
                if (Match('*')) left *= ParsePower();
                else if (Match('/')) left /= ParsePower();
                else if (Match('%')) left %= ParsePower();
                else break;
            }
            return left;
        }

        private double ParsePower()
        {
            double baseVal = ParseUnary();
            SkipWhitespace();
            return Match('^') ? Math.Pow(baseVal, ParsePower()) : baseVal;
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (Match('+')) return ParseUnary();
            if (Match('-')) return -ParseUnary();
            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (Match('('))
            {
                double inner = ParseExpression();
                SkipWhitespace();
                if (!Match(')')) throw new FormatException();
                return inner;
            }

            if (_pos < text.Length && char.IsLetter(text[_pos]))
            {
                int start = _pos;
                while (_pos < text.Length && char.IsLetter(text[_pos])) _pos++;
                string ident = text[start.._pos].ToLowerInvariant();
                if (ident == "pi") return Math.PI;
                if (ident == "e") return Math.E;

                SkipWhitespace();
                if (!Match('(')) throw new FormatException();
                double arg = ParseExpression();
                SkipWhitespace();
                if (!Match(')')) throw new FormatException();

                return ident switch
                {
                    "sqrt" => Math.Sqrt(arg),
                    "abs" => Math.Abs(arg),
                    "sin" => Math.Sin(arg),
                    "cos" => Math.Cos(arg),
                    "tan" => Math.Tan(arg),
                    _ => throw new FormatException()
                };
            }

            int numStart = _pos;
            while (_pos < text.Length && (char.IsDigit(text[_pos]) || text[_pos] == '.')) _pos++;
            if (numStart == _pos) throw new FormatException();
            return double.Parse(text[numStart.._pos], CultureInfo.InvariantCulture);
        }

        private bool Match(char expected)
        {
            if (_pos < text.Length && text[_pos] == expected) { _pos++; return true; }
            return false;
        }
    }
}
