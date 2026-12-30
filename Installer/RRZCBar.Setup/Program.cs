using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace RRZCBar.Setup;

internal static class Program
{
    public const string AppDisplayName = "RRZC BAR";
    public const string AppVersion = "1.0.0";
    public const string AppPublisher = "RRZC";
    public const string AppExeName = "AuraBar.WinUI.exe";
    public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RRZC_BAR";
    public const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool isUninstall = args.Any(a =>
            a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));

        if (isUninstall)
        {
            RunUninstaller();
            return;
        }

        Application.Run(new SetupWizardForm());
    }

    private static void RunUninstaller()
    {
        var confirm = MessageBox.Show(
            "Deseja desinstalar o RRZC BAR e remover seus atalhos?",
            "Desinstalar RRZC BAR",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes) return;

        try
        {
            StopRunningApp();

            string? installDir = null;
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallRegKey))
                installDir = key?.GetValue("InstallLocation") as string;

            if (string.IsNullOrWhiteSpace(installDir))
                installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RRZC BAR");

            // Remove atalhos
            TryDeleteFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RRZC BAR.lnk"));
            string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "RRZC BAR");
            TryDeleteDirectory(startDir);

            // Remove inicialização automática e registro de Apps Instalados
            using (var runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, writable: true))
            {
                runKey?.DeleteValue("RRZC BAR", throwOnMissingValue: false);
                runKey?.DeleteValue("AuraBar", throwOnMissingValue: false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, throwOnMissingSubKey: false);

            // Agenda remoção limpa da própria pasta após encerrar o Uninstall.exe
            if (Directory.Exists(installDir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/C timeout /t 2 /nobreak >nul & rmdir /s /q \"{installDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }

            MessageBox.Show(
                "RRZC BAR foi desinstalado com sucesso.",
                "Desinstalação Concluída",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao desinstalar: {ex.Message}", "RRZC BAR", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public static void StopRunningApp()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("AuraBar.WinUI"))
            {
                try
                {
                    proc.CloseMainWindow();
                    if (!proc.WaitForExit(1500))
                        proc.Kill(entireProcessTree: true);
                }
                catch { }
            }
        }
        catch { }
    }

    public static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string description, string? iconPath = null)
    {
        string? dir = Path.GetDirectoryName(lnkPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic? shell = Activator.CreateInstance(shellType);
        if (shell == null) return;

        dynamic shortcut = shell.CreateShortcut(lnkPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description = description;
        shortcut.IconLocation = !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)
            ? iconPath
            : $"{targetPath},0";
        shortcut.Save();
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}

internal sealed class SetupWizardForm : Form
{
    private readonly TextBox _pathBox;
    private readonly CheckBox _desktopChk;
    private readonly CheckBox _startMenuChk;
    private readonly CheckBox _autoStartChk;
    private readonly CheckBox _launchAfterChk;
    private readonly ProgressBar _progress;
    private readonly Label _statusLabel;
    private readonly Button _installBtn;
    private readonly Button _browseBtn;
    private readonly Button _cancelBtn;

    private bool _installing;
    private bool _completed;

    public SetupWizardForm()
    {
        Text = $"{Program.AppDisplayName} {Program.AppVersion} — Instalador";
        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
                Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { }
        Size = new Size(560, 445);
        MinimumSize = Size;
        MaximumSize = Size;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(20, 14, 34);
        ForeColor = Color.FromArgb(248, 250, 252);
        Font = new Font("Segoe UI", 9.5f);

        // Cabeçalho estilo Velvet Pill
        var headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 88,
            BackColor = Color.FromArgb(34, 22, 60),
            Padding = new Padding(22, 16, 22, 12)
        };

        var titleLbl = new Label
        {
            Text = "✨ RRZC BAR — Instalador",
            Font = new Font("Segoe UI Semibold", 17f),
            ForeColor = Color.FromArgb(248, 250, 252),
            AutoSize = true,
            Location = new Point(22, 14)
        };

        var subLbl = new Label
        {
            Text = $"Versão {Program.AppVersion} • Barra Inteligente, Pesquisa Categorizada, Mídia & Robô Vivo",
            Font = new Font("Segoe UI", 9.2f),
            ForeColor = Color.FromArgb(196, 181, 253),
            AutoSize = true,
            Location = new Point(24, 50)
        };
        headerPanel.Controls.Add(titleLbl);
        headerPanel.Controls.Add(subLbl);
        Controls.Add(headerPanel);

        // Pasta de instalação
        var dirLbl = new Label
        {
            Text = "Pasta de instalação:",
            Location = new Point(24, 108),
            AutoSize = true,
            ForeColor = Color.FromArgb(226, 232, 240)
        };
        Controls.Add(dirLbl);

        string defaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RRZC BAR");

        _pathBox = new TextBox
        {
            Text = defaultDir,
            Location = new Point(24, 130),
            Width = 400,
            BackColor = Color.FromArgb(32, 24, 54),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(_pathBox);

        _browseBtn = new Button
        {
            Text = "Procurar...",
            Location = new Point(432, 128),
            Width = 90,
            Height = 27,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(52, 38, 84),
            ForeColor = Color.White
        };
        _browseBtn.FlatAppearance.BorderColor = Color.FromArgb(157, 123, 255);
        _browseBtn.Click += BrowseBtn_Click;
        Controls.Add(_browseBtn);

        // Opções
        _desktopChk = CreateCheck("Criar atalho na Área de Trabalho", 174, true);
        _startMenuChk = CreateCheck("Criar atalho no Menu Iniciar", 202, true);
        _autoStartChk = CreateCheck("Iniciar RRZC BAR automaticamente com o Windows", 230, false);
        _launchAfterChk = CreateCheck("Abrir RRZC BAR ao concluir a instalação", 258, true);

        Controls.Add(_desktopChk);
        Controls.Add(_startMenuChk);
        Controls.Add(_autoStartChk);
        Controls.Add(_launchAfterChk);

        // Progresso
        _statusLabel = new Label
        {
            Text = "Pronto para instalar o RRZC BAR.",
            Location = new Point(24, 300),
            Width = 498,
            ForeColor = Color.FromArgb(196, 181, 253)
        };
        Controls.Add(_statusLabel);

        _progress = new ProgressBar
        {
            Location = new Point(24, 324),
            Width = 498,
            Height = 18,
            Minimum = 0,
            Maximum = 100
        };
        Controls.Add(_progress);

        // Botões inferiores
        _cancelBtn = new Button
        {
            Text = "Cancelar",
            Location = new Point(316, 358),
            Width = 96,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(40, 30, 66),
            ForeColor = Color.White
        };
        _cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(95, 76, 145);
        _cancelBtn.Click += (_, _) => Close();
        Controls.Add(_cancelBtn);

        _installBtn = new Button
        {
            Text = "Instalar",
            Location = new Point(422, 358),
            Width = 100,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(139, 92, 246),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _installBtn.FlatAppearance.BorderSize = 0;
        _installBtn.Click += InstallBtn_Click;
        Controls.Add(_installBtn);
    }

    private CheckBox CreateCheck(string text, int top, bool isChecked) => new()
    {
        Text = text,
        Location = new Point(26, top),
        AutoSize = true,
        Checked = isChecked,
        ForeColor = Color.FromArgb(241, 245, 249)
    };

    private void BrowseBtn_Click(object? sender, EventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Escolha a pasta para instalar o RRZC BAR",
            SelectedPath = _pathBox.Text
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _pathBox.Text = Path.Combine(dlg.SelectedPath, "RRZC BAR");
    }

    private async void InstallBtn_Click(object? sender, EventArgs e)
    {
        if (_completed)
        {
            Close();
            return;
        }
        if (_installing) return;

        string targetDir = _pathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            MessageBox.Show("Informe uma pasta de instalação válida.", "RRZC BAR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _installing = true;
        _installBtn.Enabled = false;
        _browseBtn.Enabled = false;
        _pathBox.Enabled = false;
        _desktopChk.Enabled = false;
        _startMenuChk.Enabled = false;
        _autoStartChk.Enabled = false;
        _cancelBtn.Enabled = false;

        try
        {
            await Task.Run(() => PerformInstallation(
                targetDir,
                _desktopChk.Checked,
                _startMenuChk.Checked,
                _autoStartChk.Checked));

            _completed = true;
            _progress.Value = 100;
            _statusLabel.Text = "✅ Instalação concluída com sucesso!";
            _installBtn.Text = "Concluir";
            _installBtn.Enabled = true;

            if (_launchAfterChk.Checked)
            {
                string exePath = Path.Combine(targetDir, Program.AppExeName);
                if (File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = targetDir,
                        UseShellExecute = true
                    });
                }
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "Erro na instalação.";
            MessageBox.Show($"Falha ao instalar o RRZC BAR:\n{ex.Message}", "Erro de Instalação", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _installBtn.Enabled = true;
            _browseBtn.Enabled = true;
            _pathBox.Enabled = true;
            _cancelBtn.Enabled = true;
        }
        finally
        {
            _installing = false;
        }
    }

    private void ReportProgress(int percent, string message)
    {
        if (InvokeRequired)
        {
            Invoke(() => ReportProgress(percent, message));
            return;
        }
        _progress.Value = Math.Clamp(percent, 0, 100);
        _statusLabel.Text = message;
    }

    private void PerformInstallation(string targetDir, bool desktopShortcut, bool startMenuShortcut, bool autoStart)
    {
        ReportProgress(10, "Encerrando instâncias em execução...");
        Program.StopRunningApp();

        Directory.CreateDirectory(targetDir);

        ReportProgress(20, "Extraindo arquivos do RRZC BAR...");
        var asm = Assembly.GetExecutingAssembly();
        using Stream? payloadStream = asm.GetManifestResourceStream("RRZCBar.Setup.payload.zip");
        if (payloadStream == null)
            throw new InvalidOperationException("Pacote interno (payload.zip) não encontrado no instalador.");

        using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read))
        {
            int total = Math.Max(1, archive.Entries.Count);
            int done = 0;
            foreach (var entry in archive.Entries)
            {
                string destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
                if (!destPath.StartsWith(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(destPath);
                }
                else
                {
                    string? parent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                    entry.ExtractToFile(destPath, overwrite: true);
                }

                done++;
                if (done % 3 == 0 || done == total)
                {
                    int pct = 20 + (int)(done * 58.0 / total);
                    ReportProgress(pct, $"Extraindo ({done}/{total}): {entry.Name}");
                }
            }
        }

        string appExePath = Path.Combine(targetDir, Program.AppExeName);

        // Copia o próprio instalador como Uninstall.exe na pasta de destino
        ReportProgress(82, "Registrando desinstalador...");
        string uninstallExePath = Path.Combine(targetDir, "Uninstall.exe");
        string? selfExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfExe) && File.Exists(selfExe) &&
            !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExePath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(selfExe, uninstallExePath, overwrite: true);
        }

        string appIconPath = Path.Combine(targetDir, "Assets", "rrzc-bar.ico");
        string resolvedIcon = File.Exists(appIconPath) ? appIconPath : appExePath;

        // Atalhos
        ReportProgress(88, "Criando atalhos...");
        if (desktopShortcut)
        {
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RRZC BAR.lnk");
            Program.CreateShortcut(desktopLnk, appExePath, targetDir, "RRZC BAR — Barra Inteligente & Robô Vivo", resolvedIcon);
        }

        if (startMenuShortcut)
        {
            string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "RRZC BAR");
            Directory.CreateDirectory(startDir);
            Program.CreateShortcut(Path.Combine(startDir, "RRZC BAR.lnk"), appExePath, targetDir, "RRZC BAR", resolvedIcon);
        }

        // Inicialização com o Windows
        ReportProgress(93, "Configurando registro do Windows...");
        using (var runKey = Registry.CurrentUser.OpenSubKey(Program.RunRegKey, writable: true))
        {
            if (autoStart)
                runKey?.SetValue("RRZC BAR", $"\"{appExePath}\"");
            else
                runKey?.DeleteValue("RRZC BAR", throwOnMissingValue: false);
        }

        // Registro em Aplicativos Instalados (Windows Settings -> Apps)
        using (var uninstKey = Registry.CurrentUser.CreateSubKey(Program.UninstallRegKey))
        {
            uninstKey.SetValue("DisplayName", Program.AppDisplayName);
            uninstKey.SetValue("DisplayVersion", Program.AppVersion);
            uninstKey.SetValue("Publisher", Program.AppPublisher);
            uninstKey.SetValue("InstallLocation", targetDir);
            uninstKey.SetValue("DisplayIcon", resolvedIcon);
            uninstKey.SetValue("UninstallString", $"\"{uninstallExePath}\" --uninstall");
            uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
            uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        ReportProgress(100, "Instalação finalizada!");
    }
}

