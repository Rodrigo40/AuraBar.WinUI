using AuraBar.WinUI.Core.Interfaces;
using Microsoft.UI.Dispatching;

namespace AuraBar.WinUI.Services;

public enum TimerModeKind
{
    Timer,
    Stopwatch,
    Pomodoro
}

public sealed class AlarmEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public int Hour { get; set; }
    public int Minute { get; set; }
    public string Label { get; set; } = "Alarme";
    public bool IsEnabled { get; set; } = true;
    public DateTime LastTriggeredDate { get; set; } = DateTime.MinValue;
    public string FormattedTime => $"{Hour:D2}:{Minute:D2}";
}

public sealed record TimerStateSnapshot(
    TimerModeKind Mode,
    bool IsRunning,
    bool IsPaused,
    TimeSpan DisplayTime,
    TimeSpan TotalDuration,
    double Progress,
    string FormattedText,
    string StatusLabel,
    bool IsFinalCountdown);

/// <summary>
/// Motor central de Timer, Cronômetro, Pomodoro e Alarmes da RRZC BAR.
/// Compartilha o estado ao vivo com a barra principal, a janela do Timer e o Robô Vivo.
/// </summary>
public sealed class TimerService
{
    private readonly MascotSoundSynthesizer _sound;
    private readonly ISettingsService _settings;

    private DispatcherQueueTimer? _tickTimer;
    private DateTime _lastTickUtc;

    private TimerModeKind _mode = TimerModeKind.Timer;
    private bool _isRunning;
    private bool _isPaused;
    private TimeSpan _totalDuration = TimeSpan.FromMinutes(5);
    private TimeSpan _remaining = TimeSpan.FromMinutes(5);
    private TimeSpan _elapsed = TimeSpan.Zero;
    private int _pomodoroCycle = 1;
    private bool _pomodoroIsBreak;

    public List<TimeSpan> StopwatchLaps { get; } = [];
    public List<AlarmEntry> Alarms { get; } = [];

    public TimerStateSnapshot Current { get; private set; } =
        new(TimerModeKind.Timer, false, false, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, "05:00", "Timer pronto", false);

    public event Action<TimerStateSnapshot>? StateChanged;
    public event Action<string>? TimerFinished;

    public TimerService(MascotSoundSynthesizer sound, ISettingsService settings)
    {
        _sound = sound;
        _settings = settings;
    }

    public void AttachDispatcher(DispatcherQueue dispatcher)
    {
        if (_tickTimer != null) return;
        _tickTimer = dispatcher.CreateTimer();
        _tickTimer.Interval = TimeSpan.FromMilliseconds(100);
        _tickTimer.Tick += (_, _) => OnTick();
        _tickTimer.Start();
    }

    public void StartCountdown(TimeSpan duration, TimerModeKind mode = TimerModeKind.Timer, string? customLabel = null)
    {
        if (duration <= TimeSpan.Zero) duration = TimeSpan.FromMinutes(1);
        _mode = mode;
        _totalDuration = duration;
        _remaining = duration;
        _isRunning = true;
        _isPaused = false;
        _lastTickUtc = DateTime.UtcNow;
        Publish(customLabel);
    }

    public void StartStopwatch()
    {
        _mode = TimerModeKind.Stopwatch;
        if (!_isRunning && !_isPaused)
        {
            _elapsed = TimeSpan.Zero;
            StopwatchLaps.Clear();
        }
        _isRunning = true;
        _isPaused = false;
        _lastTickUtc = DateTime.UtcNow;
        Publish();
    }

    public void StartPomodoro(int minutes, bool isBreak)
    {
        _pomodoroIsBreak = isBreak;
        string label = isBreak ? $"Pausa ({minutes}m)" : $"Pomodoro #{_pomodoroCycle}";
        StartCountdown(TimeSpan.FromMinutes(minutes), TimerModeKind.Pomodoro, label);
    }

    public void RecordLap()
    {
        if (_mode != TimerModeKind.Stopwatch || (!_isRunning && !_isPaused)) return;
        StopwatchLaps.Insert(0, _elapsed);
        Publish();
    }

    public void TogglePause()
    {
        if (!_isRunning && !_isPaused) return;
        if (_isRunning)
        {
            _isRunning = false;
            _isPaused = true;
        }
        else
        {
            _isRunning = true;
            _isPaused = false;
            _lastTickUtc = DateTime.UtcNow;
        }
        Publish();
    }

    public void StopAndReset()
    {
        _isRunning = false;
        _isPaused = false;
        _elapsed = TimeSpan.Zero;
        _remaining = _totalDuration;
        StopwatchLaps.Clear();
        Publish();
    }

    public void AddAlarm(int hour, int minute, string label)
    {
        Alarms.Add(new AlarmEntry
        {
            Hour = Math.Clamp(hour, 0, 23),
            Minute = Math.Clamp(minute, 0, 59),
            Label = string.IsNullOrWhiteSpace(label) ? "Alarme" : label.Trim(),
            IsEnabled = true
        });
        Publish();
    }

    public void RemoveAlarm(string id)
    {
        Alarms.RemoveAll(a => a.Id == id);
        Publish();
    }

    private void OnTick()
    {
        // Verifica alarmes agendados
        var now = DateTime.Now;
        foreach (var alarm in Alarms)
        {
            if (alarm.IsEnabled &&
                alarm.Hour == now.Hour &&
                alarm.Minute == now.Minute &&
                alarm.LastTriggeredDate.Date != now.Date)
            {
                alarm.LastTriggeredDate = now;
                _sound.Play(MascotSoundKind.Celebrate, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
                TimerFinished?.Invoke($"⏰ Alarme: {alarm.Label} ({alarm.FormattedTime})");
            }
        }

        if (!_isRunning) return;

        var utcNow = DateTime.UtcNow;
        var dt = utcNow - _lastTickUtc;
        _lastTickUtc = utcNow;
        if (dt.TotalSeconds <= 0 || dt.TotalSeconds > 5) return;

        if (_mode == TimerModeKind.Stopwatch)
        {
            _elapsed += dt;
            Publish();
            return;
        }

        _remaining -= dt;
        if (_remaining <= TimeSpan.Zero)
        {
            _remaining = TimeSpan.Zero;
            _isRunning = false;
            _isPaused = false;

            string doneMsg = _mode == TimerModeKind.Pomodoro
                ? (_pomodoroIsBreak ? "Pausa finalizada! Hora de focar." : $"Pomodoro #{_pomodoroCycle++} concluído!")
                : "Timer finalizado!";

            _sound.Play(MascotSoundKind.Celebrate, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
            Publish(doneMsg);
            TimerFinished?.Invoke(doneMsg);
            return;
        }

        Publish();
    }

    private void Publish(string? overrideStatus = null)
    {
        TimeSpan display = _mode == TimerModeKind.Stopwatch ? _elapsed : _remaining;
        double progress = _mode == TimerModeKind.Stopwatch
            ? (_elapsed.TotalSeconds % 60.0) / 60.0
            : (_totalDuration.TotalSeconds > 0 ? 1.0 - (_remaining.TotalSeconds / _totalDuration.TotalSeconds) : 0);

        string formatted = _mode == TimerModeKind.Stopwatch
            ? (display.TotalHours >= 1
                ? $"{(int)display.TotalHours:D2}:{display.Minutes:D2}:{display.Seconds:D2}"
                : $"{display.Minutes:D2}:{display.Seconds:D2}.{display.Milliseconds / 10:D2}")
            : (display.TotalHours >= 1
                ? $"{(int)display.TotalHours:D2}:{display.Minutes:D2}:{display.Seconds:D2}"
                : $"{display.Minutes:D2}:{display.Seconds:D2}");

        bool isFinal = _mode != TimerModeKind.Stopwatch && _isRunning && _remaining.TotalSeconds <= 10.5 && _remaining.TotalSeconds > 0;
        string status = overrideStatus ?? (_isRunning
            ? (_mode == TimerModeKind.Stopwatch ? "Cronômetro ativo" : (_mode == TimerModeKind.Pomodoro ? (_pomodoroIsBreak ? "Em pausa" : $"Foco #{_pomodoroCycle}") : "Contagem regressiva"))
            : (_isPaused ? "Pausado" : "Pronto"));

        Current = new TimerStateSnapshot(
            _mode,
            _isRunning,
            _isPaused,
            display,
            _totalDuration,
            Math.Clamp(progress, 0, 1),
            formatted,
            status,
            isFinal);

        StateChanged?.Invoke(Current);
    }
}
