using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Cliente HTTP assíncrono e desacoplado para chamar qualquer API REST de IA:
/// OpenAI-compatible (OpenAI, Groq, OpenRouter, Ollama, Custom), Gemini Native e Anthropic Claude.
/// </summary>
public sealed class AiClientService : IAiClientService
{
    private readonly HttpClient _http;
    private readonly ISettingsService _settings;

    public AiClientService(ISettingsService settings)
    {
        _settings = settings;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    public async Task<AiResponse> SendChatAsync(IReadOnlyList<ChatMessageItem> history, CancellationToken ct = default)
    {
        var cfg = _settings.Current;
        string apiKey = _settings.GetApiKey();
        bool isOllama = string.Equals(cfg.AiProviderPresetId, "ollama", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(apiKey) && !isOllama)
        {
            return new AiResponse
            {
                Success = false,
                ErrorMessage = "Nenhuma API Key configurada. Abra Configurações → IA & Busca e informe sua chave (ou configure a variável de ambiente do provedor)."
            };
        }

        if (string.IsNullOrWhiteSpace(cfg.AiBaseUrl))
        {
            return new AiResponse
            {
                Success = false,
                ErrorMessage = "A URL base da API de IA não está definida."
            };
        }

        try
        {
            return cfg.AiProviderKind switch
            {
                AiProviderKind.Anthropic => await SendAnthropicAsync(cfg, apiKey, history, ct),
                AiProviderKind.GeminiNative => await SendGeminiAsync(cfg, apiKey, history, ct),
                _ => await SendOpenAiCompatibleAsync(cfg, apiKey, history, ct)
            };
        }
        catch (TaskCanceledException) when (ct.IsCancellationRequested)
        {
            return new AiResponse { Success = false, ErrorMessage = "Solicitação cancelada pelo usuário." };
        }
        catch (TaskCanceledException)
        {
            return new AiResponse { Success = false, ErrorMessage = "Tempo esgotado ao aguardar resposta da API." };
        }
        catch (Exception ex)
        {
            return new AiResponse { Success = false, ErrorMessage = $"Erro na comunicação com a API: {ex.Message}" };
        }
    }

    private async Task<AiResponse> SendOpenAiCompatibleAsync(
        AppSettings cfg, string apiKey, IReadOnlyList<ChatMessageItem> history, CancellationToken ct)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(cfg.AiSystemPrompt))
            messages.Add(new { role = "system", content = cfg.AiSystemPrompt });

        foreach (var msg in history.Where(m => !m.IsError).TakeLast(16))
            messages.Add(new { role = msg.IsUser ? "user" : "assistant", content = msg.Content });

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "gpt-4o-mini" : cfg.AiModel,
            messages,
            temperature = Math.Clamp(cfg.AiTemperature, 0, 2),
            max_tokens = Math.Clamp(cfg.AiMaxTokens, 64, 8192)
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, cfg.AiBaseUrl.Trim())
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var resp = await _http.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            var msgObj = choices[0].GetProperty("message");
            string content = msgObj.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
            return new AiResponse { Success = true, Content = content.Trim(), ModelUsed = cfg.AiModel };
        }

        return new AiResponse { Success = false, ErrorMessage = "Formato inesperado na resposta OpenAI-compatible." };
    }

    private async Task<AiResponse> SendAnthropicAsync(
        AppSettings cfg, string apiKey, IReadOnlyList<ChatMessageItem> history, CancellationToken ct)
    {
        var messages = history
            .Where(m => !m.IsError)
            .TakeLast(16)
            .Select(m => new { role = m.IsUser ? "user" : "assistant", content = m.Content })
            .ToList();

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "claude-3-5-sonnet-latest" : cfg.AiModel,
            max_tokens = Math.Clamp(cfg.AiMaxTokens, 64, 4096),
            system = cfg.AiSystemPrompt,
            temperature = Math.Clamp(cfg.AiTemperature, 0, 1),
            messages
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, cfg.AiBaseUrl.Trim())
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-api-key", apiKey);
        req.Headers.Add("anthropic-version", "2023-06-01");

        using var resp = await _http.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("content", out var arr) && arr.GetArrayLength() > 0)
        {
            var sb = new StringBuilder();
            foreach (var part in arr.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var txt))
                    sb.Append(txt.GetString());
            }
            return new AiResponse { Success = true, Content = sb.ToString().Trim(), ModelUsed = cfg.AiModel };
        }

        return new AiResponse { Success = false, ErrorMessage = "Formato inesperado na resposta Anthropic." };
    }

    private async Task<AiResponse> SendGeminiAsync(
        AppSettings cfg, string apiKey, IReadOnlyList<ChatMessageItem> history, CancellationToken ct)
    {
        string model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "gemini-2.5-flash" : cfg.AiModel.Trim();
        string baseUrl = cfg.AiBaseUrl.Trim().TrimEnd('/');
        string endpoint = $"{baseUrl}/{model}:generateContent?key={Uri.EscapeDataString(apiKey)}";

        var contents = history
            .Where(m => !m.IsError)
            .TakeLast(16)
            .Select(m => new
            {
                role = m.IsUser ? "user" : "model",
                parts = new[] { new { text = m.Content } }
            })
            .ToList();

        var payload = new
        {
            systemInstruction = new { parts = new[] { new { text = cfg.AiSystemPrompt } } },
            contents,
            generationConfig = new
            {
                temperature = Math.Clamp(cfg.AiTemperature, 0, 2),
                maxOutputTokens = Math.Clamp(cfg.AiMaxTokens, 64, 8192)
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var resp = await _http.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
        {
            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            var sb = new StringBuilder();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var txt))
                    sb.Append(txt.GetString());
            }
            return new AiResponse { Success = true, Content = sb.ToString().Trim(), ModelUsed = model };
        }

        return new AiResponse { Success = false, ErrorMessage = "Formato inesperado na resposta Gemini." };
    }

    public async Task<AiResponse> SendVisionPromptAsync(byte[] pngBytes, string prompt, CancellationToken ct = default)
    {
        var cfg = _settings.Current;
        string apiKey = _settings.GetApiKey();
        bool isOllama = string.Equals(cfg.AiProviderPresetId, "ollama", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(apiKey) && !isOllama)
            return new AiResponse { Success = false, ErrorMessage = "Configure sua API Key em Configurações → IA & Pesquisa para usar Adivinhar com IA." };

        string b64 = Convert.ToBase64String(pngBytes);
        try
        {
            if (cfg.AiProviderKind == AiProviderKind.GeminiNative)
            {
                string model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "gemini-2.5-flash" : cfg.AiModel.Trim();
                string baseUrl = cfg.AiBaseUrl.Trim().TrimEnd('/');
                string endpoint = $"{baseUrl}/{model}:generateContent?key={Uri.EscapeDataString(apiKey)}";

                var payload = new
                {
                    systemInstruction = new { parts = new[] { new { text = cfg.AiSystemPrompt } } },
                    contents = new[]
                    {
                        new
                        {
                            role = "user",
                            parts = new object[]
                            {
                                new { text = prompt },
                                new { inline_data = new { mime_type = "image/png", data = b64 } }
                            }
                        }
                    },
                    generationConfig = new
                    {
                        temperature = Math.Clamp(cfg.AiTemperature, 0, 2),
                        maxOutputTokens = Math.Clamp(cfg.AiMaxTokens, 64, 4096)
                    }
                };

                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                using var resp = await _http.SendAsync(req, ct);
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                    return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };

                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                {
                    var parts = candidates[0].GetProperty("content").GetProperty("parts");
                    var sb = new StringBuilder();
                    foreach (var part in parts.EnumerateArray())
                        if (part.TryGetProperty("text", out var txt)) sb.Append(txt.GetString());
                    return new AiResponse { Success = true, Content = sb.ToString().Trim(), ModelUsed = model };
                }
            }
            else if (cfg.AiProviderKind == AiProviderKind.Anthropic)
            {
                var payload = new
                {
                    model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "claude-3-5-sonnet-latest" : cfg.AiModel,
                    max_tokens = Math.Clamp(cfg.AiMaxTokens, 64, 4096),
                    system = cfg.AiSystemPrompt,
                    messages = new[]
                    {
                        new
                        {
                            role = "user",
                            content = new object[]
                            {
                                new { type = "image", source = new { type = "base64", media_type = "image/png", data = b64 } },
                                new { type = "text", text = prompt }
                            }
                        }
                    }
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, cfg.AiBaseUrl.Trim())
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                req.Headers.Add("x-api-key", apiKey);
                req.Headers.Add("anthropic-version", "2023-06-01");
                using var resp = await _http.SendAsync(req, ct);
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                    return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("content", out var arr) && arr.GetArrayLength() > 0)
                {
                    var sb = new StringBuilder();
                    foreach (var part in arr.EnumerateArray())
                        if (part.TryGetProperty("text", out var txt)) sb.Append(txt.GetString());
                    return new AiResponse { Success = true, Content = sb.ToString().Trim(), ModelUsed = cfg.AiModel };
                }
            }
            else
            {
                var payload = new
                {
                    model = string.IsNullOrWhiteSpace(cfg.AiModel) ? "gpt-4o-mini" : cfg.AiModel,
                    messages = new object[]
                    {
                        new { role = "system", content = cfg.AiSystemPrompt },
                        new
                        {
                            role = "user",
                            content = new object[]
                            {
                                new { type = "text", text = prompt },
                                new { type = "image_url", image_url = new { url = $"data:image/png;base64,{b64}" } }
                            }
                        }
                    },
                    max_tokens = Math.Clamp(cfg.AiMaxTokens, 64, 4096)
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, cfg.AiBaseUrl.Trim())
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                if (!string.IsNullOrWhiteSpace(apiKey))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                using var resp = await _http.SendAsync(req, ct);
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                    return new AiResponse { Success = false, ErrorMessage = FormatHttpError((int)resp.StatusCode, body) };
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    string content = choices[0].GetProperty("message").TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
                    return new AiResponse { Success = true, Content = content.Trim(), ModelUsed = cfg.AiModel };
                }
            }

            return new AiResponse { Success = false, ErrorMessage = "Não foi possível interpretar a resposta da IA visual." };
        }
        catch (Exception ex)
        {
            return new AiResponse { Success = false, ErrorMessage = $"Erro na análise visual por IA: {ex.Message}" };
        }
    }

    private static string FormatHttpError(int statusCode, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg))
                    return $"Erro HTTP {statusCode}: {msg.GetString()}";
                if (err.ValueKind == JsonValueKind.String)
                    return $"Erro HTTP {statusCode}: {err.GetString()}";
            }
        }
        catch { }

        string snippet = body.Length > 200 ? body[..200] + "..." : body;
        return $"Erro HTTP {statusCode}: {snippet}";
    }
}

