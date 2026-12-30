using AuraBar.WinUI.Core.Interfaces;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace AuraBar.WinUI.Services;

public sealed record VoiceDescriptor(string Id, string DisplayName, string Language, VoiceGender Gender)
{
    public override string ToString() => $"{DisplayName} ({Language})";
}

/// <summary>
/// Motor de síntese de voz natural (TTS) usando WinRT Windows OneCore / Neural Voices + MediaPlayer.
/// Permite escolher voz, velocidade, volume, ler textos do ecrã e respostas da IA com pausar/parar.
/// </summary>
public sealed class NaturalVoiceService : IDisposable
{
    private readonly ISettingsService _settings;
    private readonly SpeechSynthesizer _synth = new();
    private readonly MediaPlayer _player = new();
    private SpeechSynthesisStream? _currentStream;
    private readonly object _lock = new();

    public bool IsSpeaking { get; private set; }
    public string LastSpokenText { get; private set; } = string.Empty;

    public event Action<bool, string>? SpeakingStateChanged;

    public NaturalVoiceService(ISettingsService settings)
    {
        _settings = settings;
        _player.MediaEnded += (_, _) =>
        {
            IsSpeaking = false;
            SpeakingStateChanged?.Invoke(false, string.Empty);
        };
        _player.MediaFailed += (_, _) =>
        {
            IsSpeaking = false;
            SpeakingStateChanged?.Invoke(false, string.Empty);
        };
    }

    public IReadOnlyList<VoiceDescriptor> GetInstalledVoices()
    {
        try
        {
            return SpeechSynthesizer.AllVoices
                .OrderByDescending(v => v.Language.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(v => v.DisplayName.Contains("Natural", StringComparison.OrdinalIgnoreCase) ||
                                        v.DisplayName.Contains("Francisca", StringComparison.OrdinalIgnoreCase) ||
                                        v.DisplayName.Contains("Antonio", StringComparison.OrdinalIgnoreCase) ||
                                        v.DisplayName.Contains("Maria", StringComparison.OrdinalIgnoreCase))
                .ThenBy(v => v.DisplayName)
                .Select(v => new VoiceDescriptor(v.Id, v.DisplayName, v.Language, v.Gender))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task SpeakAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        string clean = CleanTextForNaturalSpeech(text);
        if (string.IsNullOrWhiteSpace(clean)) return;

        Stop();

        try
        {
            var cfg = _settings.Current;
            VoiceInformation? voice = null;
            if (!string.IsNullOrWhiteSpace(cfg.VoiceNameId))
            {
                voice = SpeechSynthesizer.AllVoices.FirstOrDefault(v =>
                    v.Id.Equals(cfg.VoiceNameId, StringComparison.OrdinalIgnoreCase) ||
                    v.DisplayName.Equals(cfg.VoiceNameId, StringComparison.OrdinalIgnoreCase));
            }
            voice ??= SpeechSynthesizer.AllVoices
                .Where(v => v.Language.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(v => v.DisplayName.Contains("Natural", StringComparison.OrdinalIgnoreCase) ||
                                        v.DisplayName.Contains("Francisca", StringComparison.OrdinalIgnoreCase) ||
                                        v.DisplayName.Contains("Maria", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault()
                ?? SpeechSynthesizer.DefaultVoice;

            if (voice != null)
                _synth.Voice = voice;

            _synth.Options.SpeakingRate = Math.Clamp(cfg.VoiceSpeakingRate, 0.5, 2.2);
            _synth.Options.AudioVolume = Math.Clamp(cfg.VoiceVolume, 0.1, 1.0);
            _synth.Options.AudioPitch = 1.0;

            var stream = await _synth.SynthesizeTextToStreamAsync(clean);
            lock (_lock)
            {
                _currentStream?.Dispose();
                _currentStream = stream;
                _player.Volume = Math.Clamp(cfg.VoiceVolume, 0.1, 1.0);
                _player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
                IsSpeaking = true;
                LastSpokenText = clean;
                _player.Play();
            }

            SpeakingStateChanged?.Invoke(true, clean);
        }
        catch
        {
            IsSpeaking = false;
            SpeakingStateChanged?.Invoke(false, string.Empty);
        }
    }

    public void PauseOrResume()
    {
        try
        {
            if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
            {
                _player.Pause();
                IsSpeaking = false;
                SpeakingStateChanged?.Invoke(false, LastSpokenText);
            }
            else if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Paused)
            {
                _player.Play();
                IsSpeaking = true;
                SpeakingStateChanged?.Invoke(true, LastSpokenText);
            }
        }
        catch { }
    }

    public void Stop()
    {
        lock (_lock)
        {
            try
            {
                _player.Pause();
                _player.Source = null;
                _currentStream?.Dispose();
                _currentStream = null;
            }
            catch { }

            if (IsSpeaking)
            {
                IsSpeaking = false;
                SpeakingStateChanged?.Invoke(false, string.Empty);
            }
        }
    }

    private static string CleanTextForNaturalSpeech(string raw)
    {
        string s = raw.Replace("**", "").Replace("__", "").Replace("`", "").Replace("###", "").Replace("##", "").Replace("#", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"https?://\S+", "link");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 3500 ? s[..3500] : s;
    }

    public void Dispose()
    {
        Stop();
        _player.Dispose();
        _synth.Dispose();
    }
}

