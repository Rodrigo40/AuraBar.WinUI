using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class VoiceAssistantWindow : Window
{
    private readonly VoiceCommandService _voiceCommands;
    private readonly NaturalVoiceService _voice;
    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly List<ChatMessageItem> _chatHistory = [];

    private bool _isListening;
    private bool _isHidden = true;
    private CancellationTokenSource? _cts;

    public bool IsPopupVisible => !_isHidden;
    public bool AllowRealClose { get; set; }
    public event Action? ReadFullScreenRequested;
    public event Action<ScreenSelectionAction?>? SelectScreenRequested;
    public event Action? PopupHidden;

    public VoiceAssistantWindow(
        VoiceCommandService voiceCommands,
        NaturalVoiceService voice,
        ISettingsService settings,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        _voiceCommands = voiceCommands;
        _voice = voice;
        _settings = settings;
        _theme = theme;
        InitializeComponent();

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 560, 560);
        windowManager.ApplyBackdrop(this, settings.Current.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = theme.ParseColor(settings.Current.BorderPrimaryHex, Color.FromArgb(255, 139, 116, 184));
        PopupNeon.SecondaryColor = theme.ParseColor(settings.Current.BorderSecondaryHex, Color.FromArgb(255, 111, 90, 158));
        PopupNeon.TertiaryColor = theme.ParseColor(settings.Current.BorderTertiaryHex, Color.FromArgb(255, 157, 132, 204));
        PopupNeon.BorderStyle = settings.Current.BarBorderStyle;
        PopupNeon.GlowSpread = settings.Current.BorderGlowSpread;
        PopupNeon.InnerRimOpacity = settings.Current.BorderInnerRimOpacity;
        PopupNeon.AnimationMode = settings.Current.NeonMode == NeonAnimationMode.None
            ? NeonAnimationMode.StaticGlow
            : settings.Current.NeonMode;

        _voice.SpeakingStateChanged += OnSpeakingStateChanged;
        Closed += (_, _) =>
        {
            _voice.SpeakingStateChanged -= OnSpeakingStateChanged;
            _cts?.Cancel();
        };

        AppendCard("🤖 RRZC BAR Voz & Ecrã", "Clique em 'Ouvir Voz' para falar comigo, abrir/fechar programas ou use os botões acima para ler/adivinhar qualquer conteúdo do ecrã.", isUser: false, showSpeakBtn: false);
    }

    public void ShowPopup()
    {
        _isHidden = false;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_SHOW);
        Activate();
        MenuAnimationHelper.PlayPopupEntrance(SurfaceBorder, _settings.Current);
    }

    public void HidePopup()
    {
        if (AllowRealClose)
        {
            Close();
            return;
        }
        _isHidden = true;
        _cts?.Cancel();
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_HIDE);
        PopupHidden?.Invoke();
    }

    private void OnSpeakingStateChanged(bool speaking, string text)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            VoiceStatusText.Text = speaking
                ? "🔊 Falando com voz natural..."
                : "Pronto • Fale um comando ou converse com a IA";
        });
    }

    public void AppendExternalResult(string title, string body, bool autoSpeak = false)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            AppendCard(title, body, isUser: false, showSpeakBtn: true);
            if (autoSpeak && !string.IsNullOrWhiteSpace(body))
                _ = _voice.SpeakAsync(body);
        });
    }

    public async Task StartListeningNowAsync()
    {
        if (_isListening) return;
        _isListening = true;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        ListenBtnText.Text = "Ouvindo...";
        ListenIcon.Glyph = "\uE7C8";
        VoiceStatusText.Text = "🎙️ Pode falar agora...";
        _voice.Stop();

        var (ok, text, err) = await _voiceCommands.ListenOnceAsync(_cts.Token);
        _isListening = false;
        ListenBtnText.Text = "Ouvir Voz";
        ListenIcon.Glyph = "\uE720";

        if (!ok)
        {
            VoiceStatusText.Text = err ?? "Não foi possível ouvir.";
            AppendCard("⚠️ Reconhecimento de Voz", err ?? "Tente novamente.", isUser: false, showSpeakBtn: false);
            return;
        }

        await ExecuteInputAsync(text);
    }

    private async Task ExecuteInputAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        AppendCard("🗣️ Você", text, isUser: true, showSpeakBtn: false);
        VoiceStatusText.Text = "⏳ Processando comando / IA...";

        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        var result = await _voiceCommands.ProcessCommandOrChatAsync(text, _chatHistory, _cts.Token);
        AppendCard(result.Title, result.Message, isUser: false, showSpeakBtn: true);
        VoiceStatusText.Text = "Pronto • Fale novamente ou digite outro comando";
    }

    private void AppendCard(string title, string body, bool isUser, bool showSpeakBtn)
    {
        var accent = _theme.ParseColor(_settings.Current.BorderPrimaryHex, Color.FromArgb(255, 196, 181, 253));
        var card = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 9, 12, 9),
            Background = new SolidColorBrush(isUser
                ? Color.FromArgb(52, accent.R, accent.G, accent.B)
                : Color.FromArgb(26, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(isUser
                ? Color.FromArgb(115, accent.R, accent.G, accent.B)
                : Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            MaxWidth = isUser ? 420 : 520
        };

        var stack = new StackPanel { Spacing = 5 };
        var header = new Grid();
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (showSpeakBtn && !string.IsNullOrWhiteSpace(body))
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
            var speakBtn = new Button
            {
                Content = "🔊",
                Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(7),
                FontSize = 11,
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };
            ToolTipService.SetToolTip(speakBtn, "Ler em voz natural");
            speakBtn.Click += (_, _) => _ = _voice.SpeakAsync(body);
            actions.Children.Add(speakBtn);

            var copyBtn = new Button
            {
                Content = "📋",
                Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(7),
                FontSize = 11,
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };
            ToolTipService.SetToolTip(copyBtn, "Copiar texto");
            copyBtn.Click += (_, _) =>
            {
                var dp = new DataPackage();
                dp.SetText(body);
                Clipboard.SetContent(dp);
            };
            actions.Children.Add(copyBtn);
            header.Children.Add(actions);
        }

        stack.Children.Add(header);
        stack.Children.Add(new TextBlock
        {
            Text = body,
            FontSize = 12.8,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        });

        card.Child = stack;
        FeedPanel.Children.Add(card);
        DispatcherQueue.TryEnqueue(() => FeedScroll.ChangeView(null, FeedScroll.ScrollableHeight, null));
    }

    private async void ListenBtn_Click(object sender, RoutedEventArgs e) => await StartListeningNowAsync();

    private async void SendCommandBtn_Click(object sender, RoutedEventArgs e)
    {
        string txt = CommandInputBox.Text.Trim();
        if (string.IsNullOrEmpty(txt)) return;
        CommandInputBox.Text = string.Empty;
        await ExecuteInputAsync(txt);
    }

    private async void CommandInputBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            string txt = CommandInputBox.Text.Trim();
            if (string.IsNullOrEmpty(txt)) return;
            CommandInputBox.Text = string.Empty;
            await ExecuteInputAsync(txt);
        }
    }

    private void ReadScreenBtn_Click(object sender, RoutedEventArgs e) => ReadFullScreenRequested?.Invoke();
    private void SelectScreenBtn_Click(object sender, RoutedEventArgs e) => SelectScreenRequested?.Invoke(null);
    private void SelectGuessBtn_Click(object sender, RoutedEventArgs e) => SelectScreenRequested?.Invoke(ScreenSelectionAction.Guess);
    private void PauseVoiceBtn_Click(object sender, RoutedEventArgs e) => _voice.PauseOrResume();
    private void StopVoiceBtn_Click(object sender, RoutedEventArgs e) => _voice.Stop();
    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HidePopup();
}

