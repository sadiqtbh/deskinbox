using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace DeskInbox.Core;

public static class PlatformServices
{
    public const string AppAumid = "YeasinArafatSadiq.DeskInbox";
    public const string UpdaterEndpoint = "https://www.deskinbox.online/updates/latest.json";
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "DeskInbox";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public static bool IsRunningAsMsixPackage()
    {
        if (Environment.GetEnvironmentVariable("DESKINBOX_STORE_BUILD") == "1")
            return true;

        int length = 0;
        int rc = GetCurrentPackageFullName(ref length, null);
        // APPMODEL_ERROR_NO_PACKAGE = 15700
        return rc != 15700 && length > 0;
    }

    public static void ApplyMicaOrAcrylic(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            // DWMWA_USE_IMMERSIVE_DARK_MODE = 20
            int darkVal = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));

            // DWMWA_WINDOW_CORNER_PREFERENCE = 33 (DWMWCP_ROUND = 2)
            int cornerPref = 2;
            DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int));

            // DWMWA_SYSTEMBACKDROP_TYPE = 38 (2 = Mica, 3 = Acrylic)
            int backdropType = Environment.OSVersion.Version.Build >= 22000 ? 2 : 3;
            DwmSetWindowAttribute(hwnd, 38, ref backdropType, sizeof(int));

            // Extend frame 1px into client area for native drop shadow without non-client borders
            var margins = new MARGINS { cxLeftWidth = 0, cxRightWidth = 0, cyTopHeight = 1, cyBottomHeight = 0 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);
        }
        catch
        {
            // Graceful fallback on older Windows 10 builds
        }
    }

    public static async Task<bool> SetStartWithWindowsAsync(bool enable, string exePath)
    {
        if (IsRunningAsMsixPackage())
        {
            try
            {
                var startupTask = await Windows.ApplicationModel.StartupTask.GetAsync("DeskInboxStartup");
                if (enable)
                {
                    var state = await startupTask.RequestEnableAsync();
                    return state == Windows.ApplicationModel.StartupTaskState.Enabled ||
                           state == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
                }
                else
                {
                    startupTask.Disable();
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key == null) return false;
            if (enable)
            {
                key.SetValue(RunValueName, $"\"{exePath}\" --minimized");
                return true;
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
                return false;
            }
        }
        catch
        {
            return false;
        }
    }

    public static void EnsureAumidRegistered(string exePath, string iconPath)
    {
        if (IsRunningAsMsixPackage()) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppAumid}");
            key?.SetValue("DisplayName", "DeskInbox");
            if (File.Exists(iconPath))
            {
                key?.SetValue("IconUri", iconPath);
            }
        }
        catch
        {
            // Non-fatal
        }
    }

    public static void ShowNativeReminderToast(string itemId, string title, string subtitle, Action<string, string>? onActivated = null)
    {
        try
        {
            string safeTitle = SecurityElement.Escape(title) ?? "DeskInbox Reminder";
            string safeSub = SecurityElement.Escape(string.IsNullOrWhiteSpace(subtitle) ? "Scheduled item due now" : subtitle) ?? "";
            string safeId = SecurityElement.Escape(itemId) ?? "";

            string toastXmlString = $@"
<toast launch=""action=open&amp;itemId={safeId}"">
  <visual>
    <binding template=""ToastGeneric"">
      <text>{safeTitle}</text>
      <text>{safeSub}</text>
    </binding>
  </visual>
  <actions>
    <action content=""Open"" arguments=""action=open&amp;itemId={safeId}"" activationType=""foreground""/>
    <action content=""Snooze 1h"" arguments=""action=snooze&amp;itemId={safeId}"" activationType=""foreground""/>
  </actions>
</toast>";

            var xmlDoc = new XmlDocument();
            xmlDoc.LoadXml(toastXmlString);

            var toast = new ToastNotification(xmlDoc);
            if (onActivated != null)
            {
                toast.Activated += (s, e) =>
                {
                    if (e is ToastActivatedEventArgs args)
                    {
                        onActivated(args.Arguments, itemId);
                    }
                };
            }

            var notifier = IsRunningAsMsixPackage()
                ? ToastNotificationManager.CreateToastNotifier()
                : ToastNotificationManager.CreateToastNotifier(AppAumid);
            notifier.Show(toast);
        }
        catch
        {
            // Fallback handled by caller
        }
    }

    public static (uint Modifiers, uint VirtualKey) ParseHotkey(string hotkey)
    {
        // Default: Ctrl (0x0002) + Shift (0x0004) + Space (0x20)
        uint mods = 0;
        uint vk = 0x20;
        if (string.IsNullOrWhiteSpace(hotkey))
            return (0x0002 | 0x0004, 0x20);

        var parts = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in parts)
        {
            if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase))
                mods |= 0x0002;
            else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                mods |= 0x0001;
            else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                mods |= 0x0004;
            else if (p.Equals("Space", StringComparison.OrdinalIgnoreCase))
                vk = 0x20;
            else if (p.Length == 1 && char.IsLetterOrDigit(p[0]))
                vk = (uint)char.ToUpperInvariant(p[0]);
        }
        if (mods == 0) mods = 0x0002 | 0x0004;
        return (mods, vk);
    }

    public static void OpenHttpUrl(string rawUrl)
    {
        var validated = InboxRepository.ValidateHttpUrl(rawUrl);
        Process.Start(new ProcessStartInfo
        {
            FileName = validated,
            UseShellExecute = true
        });
    }

    public static void OpenLocalPath(string rawPath)
    {
        var validated = InboxRepository.ValidateExistingPath(rawPath);
        Process.Start(new ProcessStartInfo
        {
            FileName = validated,
            UseShellExecute = true
        });
    }

    public static async Task<string?> CheckForUpdatesAsync()
    {
        // Store handles updates automatically; never run updater in MSIX / Store builds
        if (IsRunningAsMsixPackage())
            return null;

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DeskInbox/1.0.0 (+https://www.deskinbox.online)");
            var response = await client.GetAsync(UpdaterEndpoint);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }
}
