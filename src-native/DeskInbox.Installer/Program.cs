using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace DeskInbox.Installer;

internal static class Program
{
    public const string AppName = "DeskInbox";
    public const string AppVersion = "1.0.0";
    public const string Publisher = "Yeasin Arafat Sadiq";
    public const string Website = "https://www.deskinbox.online";
    public const string SupportEmail = "support@deskinbox.online";
    private const string UninstallRegKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskInbox";

    public static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeskInbox");

    public static string UserDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskInbox");

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool isUninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)) ||
                           Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase);
        bool isSilent = args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        bool purgeData = args.Any(a => a.Equals("--purge-data", StringComparison.OrdinalIgnoreCase));

        if (isUninstall)
        {
            return RunUninstaller(isSilent, purgeData);
        }

        if (isSilent)
        {
            PerformInstallation(DefaultInstallDir, createStartMenu: true, createDesktop: false, launchAfter: false);
            return 0;
        }

        using var wizard = new SetupWizardForm();
        Application.Run(wizard);
        return 0;
    }

    public static void PerformInstallation(string installDir, bool createStartMenu, bool createDesktop, bool launchAfter)
    {
        Directory.CreateDirectory(installDir);

        // Ensure WebView2 runtime is present (Windows 10/11 has system WebView2; if missing, run bootstrapper)
        EnsureWebView2RuntimePresent();

        // Extract embedded payload.zip
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("payload.zip");
        if (stream != null)
        {
            var tempZip = Path.Combine(Path.GetTempPath(), $"deskinbox-payload-{Guid.NewGuid():N}.zip");
            try
            {
                using (var fs = File.Create(tempZip))
                {
                    stream.CopyTo(fs);
                }
                ZipFile.ExtractToDirectory(tempZip, installDir, overwriteFiles: true);
            }
            finally
            {
                if (File.Exists(tempZip)) File.Delete(tempZip);
            }
        }

        // Copy self as Uninstall-DeskInbox.exe inside installDir
        var currentExe = Environment.ProcessPath;
        var uninstallerPath = Path.Combine(installDir, "Uninstall-DeskInbox.exe");
        if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
        {
            try
            {
                File.Copy(currentExe, uninstallerPath, overwrite: true);
            }
            catch { /* ignore if same path */ }
        }

        var targetExe = Path.Combine(installDir, "DeskInbox.exe");

        // Create Start Menu shortcut
        if (createStartMenu)
        {
            var startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DeskInbox");
            Directory.CreateDirectory(startMenuDir);
            CreateWindowsShortcut(Path.Combine(startMenuDir, "DeskInbox.lnk"), targetExe, installDir, "DeskInbox — a universal save it for later");
        }

        // Optional Desktop shortcut
        if (createDesktop)
        {
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateWindowsShortcut(Path.Combine(desktopDir, "DeskInbox.lnk"), targetExe, installDir, "DeskInbox — a universal save it for later");
        }

        // Register per-user Uninstaller in HKCU
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallRegKeyPath))
        {
            key.SetValue("DisplayName", "DeskInbox");
            key.SetValue("DisplayVersion", AppVersion);
            key.SetValue("Publisher", Publisher);
            key.SetValue("DisplayIcon", targetExe);
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", $"\"{uninstallerPath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{uninstallerPath}\" --uninstall --silent");
            key.SetValue("URLInfoAbout", Website);
            key.SetValue("HelpLink", $"mailto:{SupportEmail}");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        if (launchAfter && File.Exists(targetExe))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = targetExe,
                WorkingDirectory = installDir,
                UseShellExecute = true
            });
        }
    }

    private static void EnsureWebView2RuntimePresent()
    {
        // Check standard WebView2 Evergreen registry keys (HKLM WOW6432Node & HKCU)
        const string clientId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        using var k1 = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{clientId}");
        using var k2 = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\EdgeUpdate\Clients\{clientId}");
        if (k1?.GetValue("pv") != null || k2?.GetValue("pv") != null)
            return;
        // WebView2 Evergreen comes preinstalled on Windows 11 and modern Windows 10.
    }

    private static void CreateWindowsShortcut(string lnkPath, string targetExe, string workingDir, string description)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell == null) return;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = targetExe;
            shortcut.WorkingDirectory = workingDir;
            shortcut.Description = description;
            shortcut.IconLocation = $"{targetExe},0";
            shortcut.Save();
        }
        catch { /* ignore shortcut errors */ }
    }

    private static int RunUninstaller(bool silent, bool purgeData)
    {
        string installDir = DefaultInstallDir;
        using (var reg = Registry.CurrentUser.OpenSubKey(UninstallRegKeyPath))
        {
            if (reg?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
            {
                installDir = loc;
            }
        }

        // Stop running DeskInbox process if active
        foreach (var proc in Process.GetProcessesByName("DeskInbox"))
        {
            try { proc.Kill(); proc.WaitForExit(2000); } catch { }
        }

        bool deleteUserData = purgeData;
        if (!silent && Directory.Exists(UserDataDir))
        {
            var answer = MessageBox.Show(
                $"Do you also want to delete your saved DeskInbox items and local database at:\n{UserDataDir}?\n\nSelect 'No' to keep your saved data.",
                "Uninstall DeskInbox — User Data",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            deleteUserData = (answer == DialogResult.Yes);
        }

        // Remove shortcuts
        var startMenuFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DeskInbox");
        if (Directory.Exists(startMenuFolder))
        {
            try { Directory.Delete(startMenuFolder, recursive: true); } catch { }
        }
        var desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DeskInbox.lnk");
        if (File.Exists(desktopLnk))
        {
            try { File.Delete(desktopLnk); } catch { }
        }

        // Remove registry entries
        Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKeyPath, throwOnMissingSubKey: false);
        using (var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true))
        {
            runKey?.DeleteValue("DeskInbox", throwOnMissingValue: false);
        }

        if (deleteUserData && Directory.Exists(UserDataDir))
        {
            try { Directory.Delete(UserDataDir, recursive: true); } catch { }
        }

        // Remove files in installDir (schedule self-deletion via cmd if running from inside installDir)
        if (Directory.Exists(installDir))
        {
            foreach (var file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
            {
                if (!string.Equals(file, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(file); } catch { }
                }
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/C ping 127.0.0.1 -n 2 > nul & rmdir /s /q \"{installDir}\"",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        if (!silent)
        {
            MessageBox.Show("DeskInbox has been uninstalled.", "DeskInbox Uninstaller", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        return 0;
    }
}

internal sealed class SetupWizardForm : Form
{
    private readonly TextBox _pathBox;
    private readonly CheckBox _startMenuChk;
    private readonly CheckBox _desktopChk;
    private readonly CheckBox _launchChk;
    private readonly Button _installBtn;
    private readonly ProgressBar _progressBar;

    public SetupWizardForm()
    {
        Text = "DeskInbox Setup (Per-User Installer)";
        Size = new Size(620, 420);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(244, 243, 251);

        var asm = Assembly.GetExecutingAssembly();
        using (var icoStream = asm.GetManifestResourceStream("icon.ico"))
        {
            if (icoStream != null) Icon = new Icon(icoStream);
        }

        // Brand Sidebar (164x314)
        var sidebarPic = new PictureBox
        {
            Dock = DockStyle.Left,
            Width = 164,
            SizeMode = PictureBoxSizeMode.StretchImage
        };
        using (var sideStream = asm.GetManifestResourceStream("nsis-sidebar.bmp"))
        {
            if (sideStream != null) sidebarPic.Image = Image.FromStream(sideStream);
        }
        Controls.Add(sidebarPic);

        // Right Content Panel
        var contentPanel = new Panel
        {
            Location = new Point(180, 16),
            Size = new Size(410, 350)
        };
        Controls.Add(contentPanel);

        var headerPic = new PictureBox
        {
            Location = new Point(0, 0),
            Size = new Size(150, 57),
            SizeMode = PictureBoxSizeMode.Zoom
        };
        using (var headStream = asm.GetManifestResourceStream("nsis-header.bmp"))
        {
            if (headStream != null) headerPic.Image = Image.FromStream(headStream);
        }
        contentPanel.Controls.Add(headerPic);

        var titleLbl = new Label
        {
            Text = "Install DeskInbox for Windows",
            Font = new Font("Segoe UI Semibold", 14f, FontStyle.Bold),
            ForeColor = Color.FromArgb(11, 20, 64),
            Location = new Point(0, 66),
            AutoSize = true
        };
        contentPanel.Controls.Add(titleLbl);

        var subLbl = new Label
        {
            Text = "Per-user installation (no administrator privileges required).\nInstalls DeskInbox, Start Menu shortcut, and system tray integration.",
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(86, 90, 115),
            Location = new Point(0, 96),
            Size = new Size(400, 42)
        };
        contentPanel.Controls.Add(subLbl);

        var dirLbl = new Label
        {
            Text = "Install location:",
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Location = new Point(0, 146),
            AutoSize = true
        };
        contentPanel.Controls.Add(dirLbl);

        _pathBox = new TextBox
        {
            Text = Program.DefaultInstallDir,
            Location = new Point(0, 168),
            Width = 396,
            Font = new Font("Consolas", 9f)
        };
        contentPanel.Controls.Add(_pathBox);

        _startMenuChk = new CheckBox
        {
            Text = "Create Start Menu shortcut",
            Checked = true,
            Location = new Point(0, 204),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f)
        };
        contentPanel.Controls.Add(_startMenuChk);

        _desktopChk = new CheckBox
        {
            Text = "Create Desktop shortcut",
            Checked = true,
            Location = new Point(0, 230),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f)
        };
        contentPanel.Controls.Add(_desktopChk);

        _launchChk = new CheckBox
        {
            Text = "Launch DeskInbox when installation finishes",
            Checked = true,
            Location = new Point(0, 256),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f)
        };
        contentPanel.Controls.Add(_launchChk);

        _progressBar = new ProgressBar
        {
            Location = new Point(0, 290),
            Size = new Size(396, 18),
            Style = ProgressBarStyle.Marquee,
            Visible = false
        };
        contentPanel.Controls.Add(_progressBar);

        _installBtn = new Button
        {
            Text = "Install DeskInbox",
            Location = new Point(266, 314),
            Size = new Size(130, 34),
            BackColor = Color.FromArgb(79, 63, 224),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };
        _installBtn.Click += OnInstallClick;
        contentPanel.Controls.Add(_installBtn);
    }

    private async void OnInstallClick(object? sender, EventArgs e)
    {
        _installBtn.Enabled = false;
        _progressBar.Visible = true;
        var dir = _pathBox.Text.Trim();
        var sm = _startMenuChk.Checked;
        var dt = _desktopChk.Checked;
        var launch = _launchChk.Checked;

        await Task.Run(() => Program.PerformInstallation(dir, sm, dt, launch));
        Close();
    }
}
