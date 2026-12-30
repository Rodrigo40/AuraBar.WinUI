using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class AiFlyoutWindow : Window
{
    private readonly AiFlyoutViewModel _vm;

    public AiFlyoutWindow(
        AiFlyoutViewModel vm,
        ISettingsService settings,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        InitializeComponent();
        _vm = vm;

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 480, 560);
        windowManager.ApplyBackdrop(this, settings.Current.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = theme.ParseColor(settings.Current.BorderPrimaryHex, Color.FromArgb(255, 0, 229, 255));
        PopupNeon.SecondaryColor = theme.ParseColor(settings.Current.BorderSecondaryHex, Color.FromArgb(255, 168, 85, 247));
        PopupNeon.TertiaryColor = theme.ParseColor(settings.Current.BorderTertiaryHex, Color.FromArgb(255, 236, 72, 153));
        PopupNeon.AnimationMode = settings.Current.NeonMode == NeonAnimationMode.None
            ? NeonAnimationMode.StaticGlow
            : settings.Current.NeonMode;

        ChatList.ItemsSource = _vm.Messages;
        SyncVmState();

        _vm.PropertyChanged += (_, _) => DispatcherQueue.TryEnqueue(SyncVmState);
        _vm.Messages.CollectionChanged += (_, _) => DispatcherQueue.TryEnqueue(ScrollToBottom);
        Activated += (_, _) => PromptInput.Focus(FocusState.Programmatic);
    }

    public void SendExternalPrompt(string prompt)
    {
        _ = _vm.SendAsync(prompt);
    }

    private void SyncVmState()
    {
        ModelBadgeText.Text = _vm.ModelBadge;
        StatusText.Text = _vm.StatusMessage;
        BusyRing.IsActive = _vm.IsBusy;
        SendIcon.Glyph = _vm.IsBusy ? "\uE71A" : "\uE724";
    }

    private void ScrollToBottom()
    {
        if (_vm.Messages.Count > 0)
            ChatList.ScrollIntoView(_vm.Messages[^1]);
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsBusy)
        {
            _vm.CancelRequest();
            return;
        }
        await SubmitInputAsync();
    }

    private async void PromptInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !_vm.IsBusy)
        {
            e.Handled = true;
            await SubmitInputAsync();
        }
    }

    private async Task SubmitInputAsync()
    {
        string text = PromptInput.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        PromptInput.Text = string.Empty;
        await _vm.SendAsync(text);
    }

    private void QuickChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string prefix)
        {
            PromptInput.Text = prefix + PromptInput.Text;
            PromptInput.Focus(FocusState.Programmatic);
            PromptInput.SelectionStart = PromptInput.Text.Length;
        }
    }

    private void CopyMessageBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string content)
            _vm.CopyMessage(content);
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e) => _vm.ClearHistory();
    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}

