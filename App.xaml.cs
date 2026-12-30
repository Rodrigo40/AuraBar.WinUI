using AuraBar.WinUI.Core.Constants;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.ViewModels;
using AuraBar.WinUI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace AuraBar.WinUI;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private MainBarWindow? _mainBarWindow;

    public static IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        Services = ConfigureServices();
    }

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // Core & Platform Services
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IWindowManagerService, WindowManagerService>();
        services.AddSingleton<ISystemControlService, SystemControlService>();
        services.AddSingleton<IAiClientService, AiClientService>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<IIconService, IconService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<MascotSoundSynthesizer>();
        services.AddSingleton<MediaControlService>();
        services.AddSingleton<GlobalHotkeyService>();
        services.AddSingleton<TimerService>();
        services.AddSingleton<ClipboardHistoryService>();
        services.AddSingleton<NaturalVoiceService>();
        services.AddSingleton<ScreenReaderOcrService>();
        services.AddSingleton<VoiceCommandService>();
        services.AddSingleton<UsbDeviceMonitorService>();

        // ViewModels
        services.AddSingleton<MarqueeViewModel>();
        services.AddSingleton<MainBarViewModel>();
        services.AddSingleton<AiFlyoutViewModel>();
        services.AddTransient<SearchFlyoutViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Windows / Views
        services.AddSingleton<MainBarWindow>();
        services.AddTransient<SettingsWindow>();
        services.AddTransient<ControlCenterWindow>();
        services.AddTransient<SearchFlyoutWindow>();
        services.AddTransient<AiFlyoutWindow>();
        services.AddTransient<InstalledAppsPickerWindow>();
        services.AddTransient<TimerFlyoutWindow>();
        services.AddTransient<ClipboardFlyoutWindow>();
        services.AddTransient<VoiceAssistantWindow>();
        services.AddTransient<AppDrawerWindow>();
        services.AddSingleton<UsbNotificationWindow>();
        services.AddSingleton<MascotBubbleWindow>();

        return services.BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstanceMutex = new Mutex(true, AppConstants.SingleInstanceMutexName, out bool isNew);
        if (!isNew)
        {
            Exit();
            return;
        }

        _mainBarWindow = Services.GetRequiredService<MainBarWindow>();
        _mainBarWindow.Activate();
    }
}

