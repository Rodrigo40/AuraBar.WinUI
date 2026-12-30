using System.Collections.ObjectModel;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Windows.ApplicationModel.DataTransfer;

namespace AuraBar.WinUI.ViewModels;

public sealed partial class AiFlyoutViewModel : ObservableObject
{
    private readonly IAiClientService _aiClient;
    private readonly ISettingsService _settings;
    private CancellationTokenSource? _cts;

    public ObservableCollection<ChatMessageItem> Messages { get; } = [];

    [ObservableProperty] private string _inputPrompt = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _modelBadge = string.Empty;
    [ObservableProperty] private string _statusMessage = "Pronto para conversar";

    public AiFlyoutViewModel(IAiClientService aiClient, ISettingsService settings)
    {
        _aiClient = aiClient;
        _settings = settings;
        RefreshModelBadge();
        _settings.SettingsChanged += _ => RefreshModelBadge();

        Messages.Add(new ChatMessageItem
        {
            IsUser = false,
            Content = "Olá! Sou o assistente integrado da RRZC BAR. Pergunte qualquer coisa ou use um dos atalhos rápidos abaixo."
        });
    }

    public void RefreshModelBadge()
    {
        var cfg = _settings.Current;
        var preset = AiProviderPreset.GetById(cfg.AiProviderPresetId);
        ModelBadge = $"{preset.DisplayName} • {cfg.AiModel}";
    }

    [RelayCommand]
    public async Task SendAsync(string? overridePrompt = null)
    {
        string prompt = (overridePrompt ?? InputPrompt)?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(prompt) || IsBusy) return;

        InputPrompt = string.Empty;
        Messages.Add(new ChatMessageItem { IsUser = true, Content = prompt });

        IsBusy = true;
        StatusMessage = "Consultando API de IA...";
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        try
        {
            var resp = await _aiClient.SendChatAsync(Messages.ToList(), _cts.Token);
            if (resp.Success)
            {
                Messages.Add(new ChatMessageItem { IsUser = false, Content = resp.Content });
                StatusMessage = $"Respondido por {resp.ModelUsed}";
            }
            else
            {
                Messages.Add(new ChatMessageItem { IsUser = false, IsError = true, Content = resp.ErrorMessage });
                StatusMessage = "Falha na consulta";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void CancelRequest()
    {
        _cts?.Cancel();
        StatusMessage = "Cancelado";
    }

    [RelayCommand]
    public void ClearHistory()
    {
        _cts?.Cancel();
        Messages.Clear();
        Messages.Add(new ChatMessageItem
        {
            IsUser = false,
            Content = "Histórico limpo. Como posso ajudar agora?"
        });
        StatusMessage = "Pronto";
    }

    [RelayCommand]
    public void CopyMessage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            StatusMessage = "Copiado para a área de transferência!";
        }
        catch { }
    }
}

