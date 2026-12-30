using AuraBar.WinUI.Interop;
using Windows.Media.Control;

namespace AuraBar.WinUI.Services;

public sealed record MediaPlaybackSnapshot(
    bool HasSession,
    bool IsPlaying,
    string Title,
    string Artist,
    string SourceApp);

/// <summary>
/// Controlador global de mídia do Windows (SMTC — GlobalSystemMediaTransportControls).
/// Detecta qualquer música ou vídeo em reprodução no sistema (Spotify, YouTube/Chrome/Edge, VLC, Media Player, etc.)
/// e permite Play/Pause, Próxima e Anterior diretamente pela RRZC BAR.
/// </summary>
public sealed class MediaControlService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private DateTime _lastPropsFetchUtc = DateTime.MinValue;
    private string _lastSessionSource = string.Empty;

    public MediaPlaybackSnapshot Current { get; private set; } = new(false, false, string.Empty, string.Empty, string.Empty);

    public async Task<MediaPlaybackSnapshot> RefreshAsync(bool forceMetadata = false)
    {
        try
        {
            await EnsureInitializedAsync();
            var session = GetBestSession();
            if (session == null)
            {
                _lastSessionSource = string.Empty;
                Current = new(false, false, string.Empty, string.Empty, string.Empty);
                return Current;
            }

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            string source = FormatSourceName(session.SourceAppUserModelId);

            bool needMetadata = forceMetadata
                || !string.Equals(source, _lastSessionSource, StringComparison.OrdinalIgnoreCase)
                || isPlaying != Current.IsPlaying
                || string.IsNullOrWhiteSpace(Current.Title)
                || (DateTime.UtcNow - _lastPropsFetchUtc).TotalSeconds >= 2.8;

            string title = Current.Title;
            string artist = Current.Artist;
            if (needMetadata)
            {
                try
                {
                    var props = await session.TryGetMediaPropertiesAsync();
                    if (props != null)
                    {
                        title = props.Title?.Trim() ?? string.Empty;
                        artist = props.Artist?.Trim() ?? string.Empty;
                    }
                    _lastPropsFetchUtc = DateTime.UtcNow;
                    _lastSessionSource = source;
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(title))
                title = string.IsNullOrWhiteSpace(source) ? "Reproduzindo mídia" : source;

            Current = new(true, isPlaying, title, artist, source);
            return Current;
        }
        catch
        {
            return Current;
        }
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            await EnsureInitializedAsync();
            var session = GetBestSession();
            if (session != null && await session.TryTogglePlayPauseAsync())
                return;
        }
        catch { }

        SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
    }

    public async Task NextTrackAsync()
    {
        try
        {
            await EnsureInitializedAsync();
            var session = GetBestSession();
            if (session != null && await session.TrySkipNextAsync())
                return;
        }
        catch { }

        SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK);
    }

    public async Task PreviousTrackAsync()
    {
        try
        {
            await EnsureInitializedAsync();
            var session = GetBestSession();
            if (session != null && await session.TrySkipPreviousAsync())
                return;
        }
        catch { }

        SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK);
    }

    private async Task EnsureInitializedAsync()
    {
        if (_manager != null) return;
        await _initLock.WaitAsync();
        try
        {
            if (_manager == null)
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        }
        catch { }
        finally
        {
            _initLock.Release();
        }
    }

    private GlobalSystemMediaTransportControlsSession? GetBestSession()
    {
        if (_manager == null) return null;

        try
        {
            var sessions = _manager.GetSessions();
            if (sessions != null && sessions.Count > 0)
            {
                // Prioriza a sessão que está ativamente tocando agora (independente da fonte)
                foreach (var s in sessions)
                {
                    var status = s.GetPlaybackInfo()?.PlaybackStatus;
                    if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        return s;
                }
            }

            return _manager.GetCurrentSession();
        }
        catch
        {
            return null;
        }
    }

    private static string FormatSourceName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return string.Empty;
        string clean = aumid;
        int bang = clean.IndexOf('!');
        if (bang > 0) clean = clean[..bang];
        int dot = clean.LastIndexOf('.');
        if (dot >= 0 && dot < clean.Length - 1) clean = clean[(dot + 1)..];
        if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];
        return clean;
    }

    private static void SendMediaKey(byte vk)
    {
        try
        {
            NativeMethods.keybd_event(vk, 0, 0, UIntPtr.Zero);
            NativeMethods.keybd_event(vk, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch { }
    }
}

