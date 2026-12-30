using Microsoft.UI.Xaml;

namespace AuraBar.WinUI.Core.Models;

public sealed record AiProviderPreset(
    string Id,
    string DisplayName,
    AiProviderKind ProviderKind,
    string DefaultBaseUrl,
    string DefaultModel,
    string EnvVarName,
    bool RequiresApiKey = true)
{
    public static IReadOnlyList<AiProviderPreset> Presets { get; } =
    [
        new("openai", "OpenAI (ChatGPT)", AiProviderKind.OpenAiCompatible, "https://api.openai.com/v1/chat/completions", "gpt-4o-mini", "OPENAI_API_KEY"),
        new("gemini", "Google Gemini (Nativo)", AiProviderKind.GeminiNative, "https://generativelanguage.googleapis.com/v1beta/models", "gemini-2.5-flash", "GEMINI_API_KEY"),
        new("anthropic", "Anthropic Claude", AiProviderKind.Anthropic, "https://api.anthropic.com/v1/messages", "claude-3-5-sonnet-latest", "ANTHROPIC_API_KEY"),
        new("groq", "Groq (Ultra-rápido)", AiProviderKind.OpenAiCompatible, "https://api.groq.com/openai/v1/chat/completions", "llama-3.3-70b-versatile", "GROQ_API_KEY"),
        new("openrouter", "OpenRouter", AiProviderKind.OpenAiCompatible, "https://openrouter.ai/api/v1/chat/completions", "openai/gpt-4o-mini", "OPENROUTER_API_KEY"),
        new("ollama", "Ollama (Local)", AiProviderKind.OpenAiCompatible, "http://localhost:11434/v1/chat/completions", "llama3.2", "OLLAMA_API_KEY", RequiresApiKey: false),
        new("custom", "Endpoint Customizado (OpenAI API)", AiProviderKind.OpenAiCompatible, "https://api.openai.com/v1/chat/completions", "gpt-4o-mini", "AURABAR_AI_KEY")
    ];

    public static AiProviderPreset GetById(string? id)
        => Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
           ?? Presets[0];
}

public sealed class ChatMessageItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public bool IsUser { get; init; }
    public bool IsError { get; init; }
    public string RoleLabel => IsUser ? "Você" : (IsError ? "Aviso" : "RRZC BAR IA");
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public string TimeFormatted => Timestamp.ToString("HH:mm");
}

public sealed class AiResponse
{
    public bool Success { get; init; }
    public string Content { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;
    public string ModelUsed { get; init; } = string.Empty;
}

public enum SearchCategory
{
    All,
    Apps,
    Files,
    Images,
    Music,
    Videos,
    Documents,
    Settings
}

public enum SearchResultKind
{
    Calculator,
    PinnedApp,
    InstalledApp,
    File,
    Image,
    Music,
    Video,
    Document,
    Setting,
    SystemCommand,
    AskAi,
    WebSearch
}

public sealed class SearchResultItem
{
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "\uE721";
    public string AccentHex { get; init; } = "#38BDF8";
    public SearchResultKind Kind { get; init; }
    public SearchCategory Category { get; init; } = SearchCategory.All;
    public string CategoryBadge { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string Arguments { get; init; } = string.Empty;
    public int Score { get; set; }
    public Action? CustomAction { get; init; }

    public bool CanPinToDock { get; init; }
    public bool IsPinnedToDock { get; set; }
    public Visibility PinButtonVisibility => CanPinToDock ? Visibility.Visible : Visibility.Collapsed;
    public string PinGlyph => IsPinnedToDock ? "\uE77A" : "\uE718";
    public string PinTooltip => IsPinnedToDock ? "Remover da barra" : "Adicionar à barra";
    public bool IsFileResult => Kind is SearchResultKind.File or SearchResultKind.Image or SearchResultKind.Music or SearchResultKind.Video or SearchResultKind.Document;
}

