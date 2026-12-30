using System.Diagnostics;
using System.Text.RegularExpressions;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using Windows.Globalization;
using Windows.Media.SpeechRecognition;

namespace AuraBar.WinUI.Services;

public sealed record VoiceActionFeedback(bool HandledByCommand, string Title, string Message, bool SpokenByService = false);

/// <summary>
/// Motor de Comandos de Voz (WinRT SpeechRecognizer) + Roteador Inteligente em Português:
/// - Abrir programas (apps fixados, apps instalados do Windows e aliases comuns)
/// - Fechar programas em execução com segurança
/// - Ler ecrã / Selecionar no ecrã (ler, pesquisar, adivinhar) / Timer / Pesquisar
/// - Conversar com a IA e ouvir a resposta em voz natural
/// </summary>
public sealed class VoiceCommandService
{
    private readonly ISettingsService _settings;
    private readonly ISearchService _search;
    private readonly ISystemControlService _systemControl;
    private readonly IAiClientService _aiClient;
    private readonly NaturalVoiceService _voice;
    private readonly TimerService _timer;

    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "AuraBar.WinUI", "explorer", "svchost", "csrss", "wininit", "lsass", "services", "smss", "System", "dwm", "winlogon"
    };

    private static readonly Dictionary<string, (string Target, string[] ProcessNames)> AppAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["calculadora"] = ("calc.exe", ["CalculatorApp", "calc"]),
        ["bloco de notas"] = ("notepad.exe", ["Notepad"]),
        ["notepad"] = ("notepad.exe", ["Notepad"]),
        ["explorador"] = ("explorer.exe", []),
        ["arquivos"] = ("explorer.exe", []),
        ["edge"] = ("msedge.exe", ["msedge"]),
        ["navegador"] = ("msedge.exe", ["msedge", "chrome", "firefox", "brave", "opera"]),
        ["chrome"] = ("chrome.exe", ["chrome"]),
        ["google chrome"] = ("chrome.exe", ["chrome"]),
        ["firefox"] = ("firefox.exe", ["firefox"]),
        ["brave"] = ("brave.exe", ["brave"]),
        ["terminal"] = ("wt.exe", ["WindowsTerminal", "cmd", "powershell"]),
        ["prompt"] = ("cmd.exe", ["cmd"]),
        ["powershell"] = ("powershell.exe", ["powershell", "pwsh"]),
        ["paint"] = ("mspaint.exe", ["mspaint"]),
        ["configuracoes"] = ("ms-settings:", ["SystemSettings"]),
        ["gerenciador de tarefas"] = ("taskmgr.exe", ["Taskmgr"]),
        ["spotify"] = ("spotify:", ["Spotify"]),
        ["whatsapp"] = ("whatsapp:", ["WhatsApp"]),
        ["vscode"] = ("code", ["Code"]),
        ["visual studio code"] = ("code", ["Code"]),
        ["word"] = ("winword.exe", ["WINWORD"]),
        ["excel"] = ("excel.exe", ["EXCEL"]),
        ["youtube"] = ("https://www.youtube.com", [])
    };

    public event Action? ReadFullScreenRequested;
    public event Action<string>? SelectScreenModeRequested; // "read", "search", "guess"
    public event Action<string>? WebSearchRequested;
    public event Action? OpenAppDrawerRequested;

    public VoiceCommandService(
        ISettingsService settings,
        ISearchService search,
        ISystemControlService systemControl,
        IAiClientService aiClient,
        NaturalVoiceService voice,
        TimerService timer)
    {
        _settings = settings;
        _search = search;
        _systemControl = systemControl;
        _aiClient = aiClient;
        _voice = voice;
        _timer = timer;
    }

    public async Task<(bool Success, string Text, string? Error)> ListenOnceAsync(CancellationToken ct = default)
    {
        try
        {
            SpeechRecognizer? recognizer = null;
            try
            {
                recognizer = new SpeechRecognizer(new Language("pt-BR"));
            }
            catch
            {
                try { recognizer = new SpeechRecognizer(); } catch { }
            }

            if (recognizer == null)
                return (false, string.Empty, "Nenhum idioma de reconhecimento de voz instalado no Windows.");

            using (recognizer)
            {
                recognizer.Timeouts.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
                recognizer.Timeouts.EndSilenceTimeout = TimeSpan.FromSeconds(1.4);
                recognizer.Timeouts.BabbleTimeout = TimeSpan.FromSeconds(12);

                var compile = await recognizer.CompileConstraintsAsync();
                if (compile.Status != SpeechRecognitionResultStatus.Success)
                    return (false, string.Empty, $"Falha ao iniciar reconhecimento de voz ({compile.Status}).");

                var result = await recognizer.RecognizeAsync();
                if (ct.IsCancellationRequested)
                    return (false, string.Empty, "Cancelado.");

                if (result.Status == SpeechRecognitionResultStatus.Success && !string.IsNullOrWhiteSpace(result.Text))
                    return (true, result.Text.Trim(), null);

                return (false, string.Empty, "Não entendi o que foi dito. Tente falar mais perto do microfone ou digite o comando.");
            }
        }
        catch (Exception ex) when ((uint)ex.HResult == 0x80045509)
        {
            return (false, string.Empty, "Ative o 'Reconhecimento de fala online' em Configurações do Windows → Privacidade e segurança → Fala.");
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"Erro no microfone/reconhecimento de voz: {ex.Message}");
        }
    }

    public async Task<VoiceActionFeedback> ProcessCommandOrChatAsync(string spokenText, List<ChatMessageItem> aiHistory, CancellationToken ct = default)
    {
        string raw = spokenText.Trim();
        string norm = SearchService.NormalizeText(raw);
        bool speakReplies = _settings.Current.VoiceSpeakReplies;

        // 1. Parar fala
        if (norm is "parar" or "silencio" or "calar" or "parar fala" or "pare de falar" or "stop")
        {
            _voice.Stop();
            return new VoiceActionFeedback(true, "Voz pausada", "Leitura interrompida.", true);
        }

        // 2. Ler ecrã inteiro
        if (norm.Contains("ler tela") || norm.Contains("ler ecra") || norm.Contains("leia a tela") || norm.Contains("leia o ecra"))
        {
            ReadFullScreenRequested?.Invoke();
            return new VoiceActionFeedback(true, "Leitura de Ecrã", "Capturando e lendo o conteúdo do ecrã com voz natural...", true);
        }

        // 3. Selecionar no ecrã (ler / pesquisar / adivinhar)
        if (norm.Contains("selecionar para adivinhar") || norm.Contains("adivinhar na tela") || norm.Contains("adivinhar ecra") || norm.Contains("adivinhe"))
        {
            SelectScreenModeRequested?.Invoke("guess");
            return new VoiceActionFeedback(true, "Selecionar para Adivinhar", "Arraste na tela para a IA analisar e adivinhar.", true);
        }
        if (norm.Contains("selecionar para pesquisar") || norm.Contains("pesquisar na tela"))
        {
            SelectScreenModeRequested?.Invoke("search");
            return new VoiceActionFeedback(true, "Selecionar para Pesquisar", "Arraste na tela sobre o texto que deseja pesquisar.", true);
        }
        if (norm.Contains("selecionar para ler") || norm.Contains("selecionar texto") || norm.Contains("selecionar ecra") || norm.Contains("selecionar tela"))
        {
            SelectScreenModeRequested?.Invoke("read");
            return new VoiceActionFeedback(true, "Selecionar para Ler", "Arraste na tela sobre o trecho que deseja ouvir.", true);
        }

        // 4. Timer por voz (ex: "timer 5 minutos", "cronometro 30 segundos")
        var timerMatch = Regex.Match(norm, @"(?:timer|temporizador|contagem|cronometro)\s+(?:de\s+)?(\d+)\s*(hora|horas|minuto|minutos|min|segundo|segundos|seg)?");
        if (timerMatch.Success && int.TryParse(timerMatch.Groups[1].Value, out int qty) && qty > 0)
        {
            string unit = timerMatch.Groups[2].Value;
            TimeSpan dur = unit.StartsWith("hor") ? TimeSpan.FromHours(qty)
                : unit.StartsWith("seg") ? TimeSpan.FromSeconds(qty)
                : TimeSpan.FromMinutes(qty);
            _timer.StartCountdown(dur);
            string msg = $"Timer iniciado para {qty} {(string.IsNullOrEmpty(unit) ? "minutos" : unit)}.";
            if (speakReplies) _ = _voice.SpeakAsync(msg);
            return new VoiceActionFeedback(true, "Timer Iniciado", msg, speakReplies);
        }

        // 5. Abrir programa (ex: "abrir calculadora", "abra o spotify", "iniciar terminal")
        var openMatch = Regex.Match(norm, @"^(?:abrir|abra|abre|iniciar|inicia|executar|executa|rodar|lancar)\s+(?:o\s+|a\s+|os\s+|as\s+)?(.+)$");
        if (openMatch.Success)
        {
            string appQuery = openMatch.Groups[1].Value.Trim();
            if (TryOpenProgram(appQuery, out string openedName))
            {
                string msg = $"Abrindo {openedName}.";
                if (speakReplies) _ = _voice.SpeakAsync(msg);
                return new VoiceActionFeedback(true, "Programa Aberto", msg, speakReplies);
            }
            string notFound = $"Não encontrei o programa \"{appQuery}\" instalado.";
            if (speakReplies) _ = _voice.SpeakAsync(notFound);
            return new VoiceActionFeedback(true, "Programa não encontrado", notFound, speakReplies);
        }

        // 6. Fechar programa (ex: "fechar bloco de notas", "feche o edge", "encerrar calculadora")
        var closeMatch = Regex.Match(norm, @"^(?:fechar|feche|fecha|encerrar|encerra|matar|finalizar)\s+(?:o\s+|a\s+|os\s+|as\s+)?(.+)$");
        if (closeMatch.Success)
        {
            string appQuery = closeMatch.Groups[1].Value.Trim();
            if (TryCloseProgram(appQuery, out string closedName, out int count))
            {
                string msg = count > 1 ? $"Fechei {count} janelas de {closedName}." : $"Fechando {closedName}.";
                if (speakReplies) _ = _voice.SpeakAsync(msg);
                return new VoiceActionFeedback(true, "Programa Fechado", msg, speakReplies);
            }
            string notRunning = $"Não encontrei nenhum programa aberto correspondente a \"{appQuery}\".";
            if (speakReplies) _ = _voice.SpeakAsync(notRunning);
            return new VoiceActionFeedback(true, "Não está em execução", notRunning, speakReplies);
        }

        // 7. Pesquisar na web (ex: "pesquisar previsão do tempo")
        var searchMatch = Regex.Match(norm, @"^(?:pesquisar|pesquise|buscar|busque|procurar)\s+(?:por\s+)?(.+)$");
        if (searchMatch.Success)
        {
            string q = raw.Substring(raw.Length - searchMatch.Groups[1].Value.Length).Trim();
            WebSearchRequested?.Invoke(q);
            string msg = $"Pesquisando por {q}.";
            if (speakReplies) _ = _voice.SpeakAsync(msg);
            return new VoiceActionFeedback(true, "Pesquisa", msg, speakReplies);
        }

        // 8. Gaveta de apps
        if (norm.Contains("gaveta de apps") || norm.Contains("meus aplicativos"))
        {
            OpenAppDrawerRequested?.Invoke();
            return new VoiceActionFeedback(true, "Gaveta de Apps", "Abrindo a gaveta de aplicativos.", false);
        }

        // 9. Conversar com a IA (qualquer pergunta ou conversa natural!)
        aiHistory.Add(new ChatMessageItem { IsUser = true, Content = raw });
        var aiResp = await _aiClient.SendChatAsync(aiHistory, ct);
        if (aiResp.Success)
        {
            aiHistory.Add(new ChatMessageItem { IsUser = false, Content = aiResp.Content });
            if (speakReplies)
                _ = _voice.SpeakAsync(aiResp.Content);
            return new VoiceActionFeedback(false, $"IA ({aiResp.ModelUsed})", aiResp.Content, speakReplies);
        }

        return new VoiceActionFeedback(false, "Erro na IA", aiResp.ErrorMessage, false);
    }

    public bool TryOpenProgram(string appQuery, out string matchedName)
    {
        matchedName = appQuery;
        string q = SearchService.NormalizeText(appQuery);
        if (string.IsNullOrWhiteSpace(q)) return false;

        // 1. Aliases diretos
        foreach (var kv in AppAliases)
        {
            if (q == kv.Key || q.Contains(kv.Key, StringComparison.Ordinal))
            {
                matchedName = kv.Key;
                return _systemControl.LaunchTarget(kv.Value.Target);
            }
        }

        // 2. Apps fixados pelo usuário
        var pinned = _settings.Current.PinnedApps.FirstOrDefault(a =>
            SearchService.NormalizeText(a.Name).Contains(q, StringComparison.Ordinal));
        if (pinned != null)
        {
            matchedName = pinned.Name;
            return _systemControl.LaunchTarget(pinned.TargetPath, pinned.Arguments, pinned.WorkingDirectory);
        }

        // 3. Apps instalados descobertos no Windows
        var installed = _search.GetDiscoveredApps().FirstOrDefault(a =>
            SearchService.NormalizeText(a.Name).Contains(q, StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(installed.Path))
        {
            matchedName = installed.Name;
            return _systemControl.LaunchTarget(installed.Path);
        }

        return false;
    }

    public bool TryCloseProgram(string appQuery, out string matchedName, out int closedCount)
    {
        matchedName = appQuery;
        closedCount = 0;
        string q = SearchService.NormalizeText(appQuery);
        if (string.IsNullOrWhiteSpace(q)) return false;

        var targetProcNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in AppAliases)
        {
            if (q == kv.Key || q.Contains(kv.Key, StringComparison.Ordinal))
            {
                matchedName = kv.Key;
                foreach (var pn in kv.Value.ProcessNames) targetProcNames.Add(pn);
            }
        }

        var pinned = _settings.Current.PinnedApps.FirstOrDefault(a =>
            SearchService.NormalizeText(a.Name).Contains(q, StringComparison.Ordinal));
        if (pinned != null)
        {
            matchedName = pinned.Name;
            if (!string.IsNullOrWhiteSpace(pinned.ProcessName)) targetProcNames.Add(pinned.ProcessName);
            string fileStem = Path.GetFileNameWithoutExtension(pinned.TargetPath);
            if (!string.IsNullOrWhiteSpace(fileStem)) targetProcNames.Add(fileStem);
        }

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (ProtectedProcesses.Contains(proc.ProcessName)) continue;

                string pNameNorm = SearchService.NormalizeText(proc.ProcessName);
                string titleNorm = SearchService.NormalizeText(proc.MainWindowTitle ?? "");

                bool match = targetProcNames.Contains(proc.ProcessName)
                    || pNameNorm.Contains(q, StringComparison.Ordinal)
                    || (!string.IsNullOrWhiteSpace(titleNorm) && titleNorm.Contains(q, StringComparison.Ordinal));

                if (!match) continue;

                if (proc.MainWindowHandle != IntPtr.Zero)
                {
                    if (!proc.CloseMainWindow())
                        proc.Kill(entireProcessTree: false);
                    closedCount++;
                }
                else if (targetProcNames.Contains(proc.ProcessName))
                {
                    proc.Kill(entireProcessTree: false);
                    closedCount++;
                }
            }
            catch { }
            finally { proc.Dispose(); }
        }

        return closedCount > 0;
    }
}
