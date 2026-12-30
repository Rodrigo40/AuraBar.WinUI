using System.Text.Json;
using System.Text.Json.Serialization;
using AuraBar.WinUI.Core.Constants;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Persiste configurações em %LocalAppData%\AuraBar.WinUI\settings.json usando System.Text.Json.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _sync = new();

    public AppSettings Current { get; private set; } = new();
    public string SettingsFilePath { get; }
    public event Action<AppSettings>? SettingsChanged;

    public SettingsService()
    {
        string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppConstants.SettingsFolderName);
        Directory.CreateDirectory(folder);
        SettingsFilePath = Path.Combine(folder, AppConstants.SettingsFileName);
        Load();
    }

    public void Load()
    {
        lock (_sync)
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (loaded != null)
                    {
                        Current = loaded;
                        if (Current.PinnedApps == null || Current.PinnedApps.Count == 0)
                            Current.PinnedApps = AppSettings.CreateDefaultPinnedApps();

                        // Migra textos antigos de marca para RRZC BAR e aplica perfil visual v4 (sem listas/ícones duplicados)
                        bool migrated = false;
                        if (Current.VisualProfileVersion < AppSettings.CurrentVisualProfileVersion)
                        {
                            var v4 = new AppSettings();
                            Current.VisualProfileVersion = AppSettings.CurrentVisualProfileVersion;
                            Current.BarThickness = v4.BarThickness;
                            Current.BarLengthRatio = v4.BarLengthRatio;
                            Current.EdgeMargin = v4.EdgeMargin;
                            Current.ThemeId = v4.ThemeId;
                            Current.Backdrop = v4.Backdrop;
                            Current.CornerRadius = v4.CornerRadius;
                            Current.SurfaceOpacity = v4.SurfaceOpacity;
                            Current.ShowSpecularSheen = v4.ShowSpecularSheen;
                            Current.BarBorderStyle = v4.BarBorderStyle;
                            Current.BorderPrimaryHex = v4.BorderPrimaryHex;
                            Current.BorderSecondaryHex = v4.BorderSecondaryHex;
                            Current.BorderTertiaryHex = v4.BorderTertiaryHex;
                            Current.BorderThickness = v4.BorderThickness;
                            Current.BorderOpacity = v4.BorderOpacity;
                            Current.NeonMode = v4.NeonMode;
                            Current.NeonIntensity = v4.NeonIntensity;
                            Current.CollapseAppsToDrawer = v4.CollapseAppsToDrawer;
                            Current.IconContainerStyle = v4.IconContainerStyle;
                            Current.IconVisualType = v4.IconVisualType;
                            Current.IconColorTheme = v4.IconColorTheme;
                            Current.CustomIconColorHex = v4.CustomIconColorHex;
                            Current.IconSpacing = v4.IconSpacing;
                            Current.BarSectionSpacing = v4.BarSectionSpacing;
                            Current.IconBorderThickness = v4.IconBorderThickness;
                            Current.IconBackgroundOpacity = v4.IconBackgroundOpacity;
                            Current.BarModuleOrder = v4.BarModuleOrder;
                            Current.LeftQuickActionIds = v4.LeftQuickActionIds;
                            Current.QuickActionIds = v4.QuickActionIds;
                            Current.ShowLeftQuickActions = v4.ShowLeftQuickActions;
                            Current.ShowPowerButton = v4.ShowPowerButton;
                            Current.CompactRightChevronOnly = v4.CompactRightChevronOnly;
                            Current.ShowDragHandle = v4.ShowDragHandle;
                            Current.ShowBrandButton = v4.ShowBrandButton;
                            Current.ShowAppDrawerButton = v4.ShowAppDrawerButton;
                            Current.ShowDock = v4.ShowDock;
                            Current.ShowMarquee = v4.ShowMarquee;
                            Current.ShowQuickToggles = v4.ShowQuickToggles;
                            Current.ShowSearchButton = v4.ShowSearchButton;
                            Current.ShowAiButton = v4.ShowAiButton;
                            Current.ShowSystemStats = v4.ShowSystemStats;
                            Current.ShowClock = v4.ShowClock;
                            Current.ShowDateInClock = v4.ShowDateInClock;
                            Current.ShowSeconds = v4.ShowSeconds;
                            Current.ShowBarControls = v4.ShowBarControls;
                            Current.ShowMediaModuleOnBar = true;
                            Current.ShowMediaOnlyWhenPlaying = true;
                            Current.MascotShowTimerCountdown = true;
                            migrated = true;
                        }
                        if (Current.MarqueeMessages != null)
                        {
                            for (int i = 0; i < Current.MarqueeMessages.Count; i++)
                            {
                                if (Current.MarqueeMessages[i].Contains("AuraBar", StringComparison.OrdinalIgnoreCase))
                                {
                                    Current.MarqueeMessages[i] = Current.MarqueeMessages[i]
                                        .Replace("AuraBar WinUI 3", "RRZC BAR", StringComparison.OrdinalIgnoreCase)
                                        .Replace("AuraBar", "RRZC BAR", StringComparison.OrdinalIgnoreCase);
                                    migrated = true;
                                }
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(Current.AiSystemPrompt) &&
                            Current.AiSystemPrompt.Contains("AuraBar", StringComparison.OrdinalIgnoreCase))
                        {
                            Current.AiSystemPrompt = Current.AiSystemPrompt.Replace("AuraBar", "RRZC BAR", StringComparison.OrdinalIgnoreCase);
                            migrated = true;
                        }
                        if (migrated)
                            Save(notify: false);
                        return;
                    }
                }
            }
            catch
            {
                // Mantém defaults seguros caso JSON esteja corrompido
            }

            Current = new AppSettings { VisualProfileVersion = AppSettings.CurrentVisualProfileVersion };
            Save(notify: false);
        }
    }

    public void Save(bool notify = true)
    {
        lock (_sync)
        {
            try
            {
                string? dir = Path.GetDirectoryName(SettingsFilePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string json = JsonSerializer.Serialize(Current, JsonOptions);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch
            {
                // Ignora falhas transitórias de I/O
            }
        }

        if (notify)
            SettingsChanged?.Invoke(Current);
    }

    public void Update(Action<AppSettings> mutate, bool notify = true)
    {
        lock (_sync)
        {
            mutate(Current);
        }
        Save(notify);
    }

    public void SetApiKey(string plainKey)
    {
        Update(cfg =>
        {
            cfg.AiEncryptedApiKey = string.IsNullOrWhiteSpace(plainKey)
                ? string.Empty
                : SecretProtection.Protect(plainKey.Trim());
        });
    }

    public string GetApiKey()
    {
        string protectedKey = Current.AiEncryptedApiKey;
        if (!string.IsNullOrWhiteSpace(protectedKey))
        {
            string plain = SecretProtection.Unprotect(protectedKey);
            if (!string.IsNullOrWhiteSpace(plain))
                return plain;
        }

        // Fallback automático para variável de ambiente do provedor selecionado
        var preset = AiProviderPreset.GetById(Current.AiProviderPresetId);
        return Environment.GetEnvironmentVariable(preset.EnvVarName) ?? string.Empty;
    }
}

