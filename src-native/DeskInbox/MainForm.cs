using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using DeskInbox.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeskInbox;

public sealed class MainForm : Form
{
    private const int HotkeyId = 0x4449; // 'DI'
    private const int WM_HOTKEY = 0x0312;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 0x0002;

    private readonly InboxRepository _repo;
    private readonly string _appDataDir;
    private readonly string _screenshotsDir;
    private readonly string _filesDir;
    private readonly string _wwwDir;
    private readonly string _iconPath;

    private readonly WebView2 _webView;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _reminderTimer;
    private Form? _quickCaptureForm;
    private WebView2? _quickCaptureWebView;
    private bool _allowExit;
    private bool _webViewReady;

    public MainForm(InboxRepository repo, string appDataDir, bool startMinimized = false)
    {
        _repo = repo;
        _appDataDir = appDataDir;
        _screenshotsDir = Path.Combine(_appDataDir, "screenshots");
        _filesDir = Path.Combine(_appDataDir, "files");
        Directory.CreateDirectory(_screenshotsDir);
        Directory.CreateDirectory(_filesDir);

        var baseDir = AppContext.BaseDirectory;
        _wwwDir = Path.Combine(baseDir, "www");
        _iconPath = Path.Combine(baseDir, "icon.ico");

        Text = "DeskInbox — a universal “save it for later”";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        var isDarkTheme = (_repo.GetSetting("theme") ?? "dark") != "normal";
        var initialBg = isDarkTheme ? Color.FromArgb(23, 22, 42) : Color.FromArgb(244, 243, 251);
        BackColor = initialBg;
        AllowDrop = true;

        if (File.Exists(_iconPath))
        {
            Icon = new Icon(_iconPath);
        }

        ApplyDefaultWorkingAreaBounds();
        RestoreWindowBounds();

        // System Tray Icon & Context Menu
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Open DeskInbox", null, (_, _) => ShowAndActivateMainWindow());
        trayMenu.Items.Add("Quick capture\tCtrl+Shift+Space", null, (_, _) => ShowQuickCaptureWindow());
        trayMenu.Items.Add("Paste clipboard to Inbox", null, (_, _) => PasteFromClipboardNative(notifyMainWindow: true));
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Settings", null, (_, _) =>
        {
            ShowAndActivateMainWindow();
            EmitToWebView("nav:settings", new { });
        });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Quit DeskInbox", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Text = "DeskInbox — Save it for later",
            Icon = Icon ?? SystemIcons.Application,
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowAndActivateMainWindow();

        // Main WebView2
        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = initialBg
        };
        Controls.Add(_webView);

        // Background Reminder Scheduler (checks every 15s + on startup)
        _reminderTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _reminderTimer.Tick += (_, _) => CheckDueReminders();

        DragEnter += OnFormDragEnter;
        DragDrop += OnFormDragDrop;
        Resize += OnFormResize;

        Load += async (_, _) =>
        {
            ClampToScreenWorkingArea();
            var isDark = (_repo.GetSetting("theme") ?? "dark") != "normal";
            PlatformServices.ApplyMicaOrAcrylic(Handle, isDark);
            PlatformServices.EnsureAumidRegistered(Environment.ProcessPath ?? "", _iconPath);
            RegisterConfiguredHotkey();
            await InitializeMainWebViewAsync();
            _reminderTimer.Start();
            // Fire any missed reminders immediately on launch
            CheckDueReminders();

            if (startMinimized)
            {
                Hide();
            }
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_THICKFRAME = 0x00040000;
            const int WS_MINIMIZEBOX = 0x00020000;
            const int WS_MAXIMIZEBOX = 0x00010000;
            var cp = base.CreateParams;
            cp.Style |= WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
            return cp;
        }
    }

    private async Task InitializeMainWebViewAsync()
    {
        var webViewDataDir = Path.Combine(_appDataDir, "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, webViewDataDir);
        await _webView.EnsureCoreWebView2Async(env);

        var core = _webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = true;

        core.SetVirtualHostNameToFolderMapping(
            "app.deskinbox.local",
            _wwwDir,
            CoreWebView2HostResourceAccessKind.Allow);

        core.SetVirtualHostNameToFolderMapping(
            "screenshots.deskinbox.local",
            _screenshotsDir,
            CoreWebView2HostResourceAccessKind.Allow);

        core.PermissionRequested += (_, args) =>
        {
            if (args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
            {
                args.State = CoreWebView2PermissionState.Allow;
            }
        };

        core.WebMessageReceived += async (_, e) =>
        {
            await HandleWebMessageAsync(_webView, e.TryGetWebMessageAsString());
        };

        _webViewReady = true;
        core.Navigate("https://app.deskinbox.local/index.html");
    }

    private async Task HandleWebMessageAsync(WebView2 sender, string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return;
        string? rpcId = null;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            rpcId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var cmd = root.TryGetProperty("cmd", out var cmdProp) ? cmdProp.GetString() : "";
            var payload = root.TryGetProperty("payload", out var payProp) ? payProp : default;

            object? result = await DispatchCommandAsync(cmd ?? "", payload);
            SendRpcResponse(sender, rpcId, result, null);
        }
        catch (Exception ex)
        {
            SendRpcResponse(sender, rpcId, null, ex.Message);
        }
    }

    private void SendRpcResponse(WebView2 target, string? id, object? result, string? error)
    {
        if (string.IsNullOrEmpty(id) || target.CoreWebView2 == null) return;
        var json = JsonSerializer.Serialize(new { id, result, error });
        target.CoreWebView2.ExecuteScriptAsync($"window.__deskinboxRpcReply && window.__deskinboxRpcReply({json});");
    }

    public void EmitToWebView(string eventName, object payload)
    {
        if (!_webViewReady || _webView.CoreWebView2 == null) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => EmitToWebView(eventName, payload));
            return;
        }
        var evJson = JsonSerializer.Serialize(eventName);
        var payJson = JsonSerializer.Serialize(payload);
        _webView.CoreWebView2.ExecuteScriptAsync($"window.__deskinboxOnEvent && window.__deskinboxOnEvent({evJson}, {payJson});");
    }

    private async Task<object?> DispatchCommandAsync(string cmd, JsonElement payload)
    {
        switch (cmd)
        {
            case "app_bootstrap":
            {
                return new
                {
                    items = _repo.ListAllItems(),
                    settings = GetCurrentSettingsDto()
                };
            }
            case "items_upsert":
            {
                if (payload.TryGetProperty("item", out var itemEl))
                {
                    var dto = JsonSerializer.Deserialize<InboxItemDto>(itemEl.GetRawText());
                    if (dto != null)
                    {
                        _repo.UpsertItem(dto);
                        EmitToWebView("items:changed", new { });
                        return dto;
                    }
                }
                return null;
            }
            case "items_delete":
            {
                var id = payload.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    _repo.DeleteItem(id);
                    EmitToWebView("items:changed", new { });
                }
                return new { deleted = id };
            }
            case "items_empty_trash":
            {
                var count = _repo.EmptyTrash();
                EmitToWebView("items:changed", new { });
                return new { removed = count };
            }
            case "items_search":
            {
                var q = payload.TryGetProperty("query", out var qEl) ? qEl.GetString() : "";
                return _repo.SearchFts(q ?? "");
            }
            case "paste_from_clipboard":
            {
                return PasteFromClipboardNative(notifyMainWindow: false);
            }
            case "paste_screenshot_from_clipboard":
            {
                var title = payload.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                var content = payload.TryGetProperty("content", out var cEl) ? cEl.GetString() : null;
                var tags = payload.TryGetProperty("tags", out var gEl) && gEl.ValueKind == JsonValueKind.Array
                    ? gEl.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                    : null;
                return PasteScreenshotOnlyFromClipboardNative(title, content, tags);
            }
            case "stage_clipboard_screenshot":
            {
                return StageClipboardScreenshotNative();
            }
            case "save_data_url_screenshot":
            {
                var dataUrl = payload.TryGetProperty("dataUrl", out var dEl) ? dEl.GetString() ?? "" : "";
                var stageOnly = payload.TryGetProperty("stageOnly", out var sEl) && sEl.ValueKind == JsonValueKind.True;
                var title = payload.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                return SaveDataUrlScreenshotNative(dataUrl, stageOnly, title);
            }
            case "capture_screen_now":
            {
                var stageOnly = payload.TryGetProperty("stageOnly", out var sEl) && sEl.ValueKind == JsonValueKind.True;
                var title = payload.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                return await CaptureScreenNowNativeAsync(stageOnly, title);
            }
            case "clipboard_copy_image":
            {
                var path = payload.TryGetProperty("path", out var pEl) ? pEl.GetString() ?? "" : "";
                var dataUrl = payload.TryGetProperty("dataUrl", out var dEl) ? dEl.GetString() ?? "" : "";
                return CopyImageToClipboardNative(path, dataUrl);
            }
            case "capture_file_item":
            {
                var path = payload.TryGetProperty("path", out var pEl) ? pEl.GetString() : "";
                var title = payload.TryGetProperty("title", out var tEl) ? tEl.GetString() : "";
                var content = payload.TryGetProperty("content", out var cEl) ? cEl.GetString() : "";
                var reminderPreset = payload.TryGetProperty("reminderPreset", out var rEl) && rEl.ValueKind == JsonValueKind.String ? rEl.GetString() : null;
                var keepCopy = payload.TryGetProperty("keepCopy", out var kEl) && kEl.ValueKind == JsonValueKind.True;
                var tags = new List<string>();
                if (payload.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var t in tagsEl.EnumerateArray())
                    {
                        if (t.GetString() is string s) tags.Add(s);
                    }
                }
                var created = CreateFileOrScreenshotItemFromPath(path ?? "", title, content, tags, reminderPreset, keepCopy);
                EmitToWebView("items:changed", new { });
                return created;
            }
            case "dialog_pick_file":
            {
                var type = payload.TryGetProperty("type", out var tEl) ? tEl.GetString() : "file";
                using var ofd = new OpenFileDialog
                {
                    Title = type == "screenshot" ? "Select Screenshot or Image" : "Select File to Pin in DeskInbox",
                    Filter = type == "screenshot"
                        ? "Images (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All files (*.*)|*.*"
                        : "All files (*.*)|*.*"
                };
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    return new { path = ofd.FileName, name = Path.GetFileName(ofd.FileName) };
                }
                return null;
            }
            case "open_url":
            {
                var url = payload.TryGetProperty("url", out var uEl) ? uEl.GetString() : "";
                PlatformServices.OpenHttpUrl(url ?? "");
                return new { opened = true };
            }
            case "open_file":
            {
                var path = payload.TryGetProperty("path", out var pEl) ? pEl.GetString() : "";
                PlatformServices.OpenLocalPath(path ?? "");
                return new { opened = true };
            }
            case "open_data_folder":
            {
                PlatformServices.OpenLocalPath(_appDataDir);
                return new { opened = true };
            }
            case "clipboard_write_text":
            {
                var text = payload.TryGetProperty("text", out var tEl) ? tEl.GetString() : "";
                if (!string.IsNullOrEmpty(text))
                {
                    Clipboard.SetText(text);
                }
                return new { ok = true };
            }
            case "settings_update":
            {
                var key = payload.TryGetProperty("key", out var kEl) ? kEl.GetString() : "";
                var valEl = payload.TryGetProperty("value", out var vEl) ? vEl : default;
                var valStr = valEl.ValueKind switch
                {
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.String => valEl.GetString() ?? "",
                    _ => valEl.GetRawText()
                };

                if (!string.IsNullOrEmpty(key))
                {
                    _repo.SetSetting(key, valStr);
                    if (key == "theme")
                    {
                        var dark = valStr != "normal";
                        PlatformServices.ApplyMicaOrAcrylic(Handle, dark);
                        var bg = dark ? Color.FromArgb(23, 22, 42) : Color.FromArgb(244, 243, 251);
                        BackColor = bg;
                        _webView.DefaultBackgroundColor = bg;
                    }
                    else if (key == "hotkey")
                    {
                        RegisterConfiguredHotkey();
                    }
                    else if (key == "startWithWindows")
                    {
                        await PlatformServices.SetStartWithWindowsAsync(valStr == "true", Environment.ProcessPath ?? "");
                    }
                }
                return GetCurrentSettingsDto();
            }
            case "backup_export_json":
            {
                using var sfd = new SaveFileDialog
                {
                    Title = "Export DeskInbox Backup",
                    Filter = "JSON Backup (*.json)|*.json",
                    FileName = $"deskinbox-backup-{DateTime.Now:yyyy-MM-dd}.json"
                };
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    var json = _repo.ExportJson();
                    await File.WriteAllTextAsync(sfd.FileName, json);
                    return new { path = sfd.FileName };
                }
                return null;
            }
            case "backup_import_json":
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Import DeskInbox Backup",
                    Filter = "JSON Backup (*.json)|*.json"
                };
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    var json = await File.ReadAllTextAsync(ofd.FileName);
                    var count = _repo.ImportJson(json);
                    EmitToWebView("items:changed", new { });
                    return new { imported = count };
                }
                return null;
            }
            case "trigger_test_toast":
            {
                var id = payload.TryGetProperty("itemId", out var idEl) ? idEl.GetString() ?? "" : "";
                var title = payload.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "DeskInbox Reminder" : "DeskInbox Reminder";
                PlatformServices.ShowNativeReminderToast(id, "DeskInbox Reminder", title, HandleToastActivation);
                return new { sent = true };
            }
            case "window_minimize":
            {
                WindowState = FormWindowState.Minimized;
                return null;
            }
            case "window_toggle_maximize":
            {
                var screen = Screen.FromControl(this) ?? Screen.PrimaryScreen;
                if (screen != null)
                {
                    MaximizedBounds = new Rectangle(0, 0, screen.WorkingArea.Width, screen.WorkingArea.Height);
                }
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                EmitToWebView("window:maximized", new { maximized = WindowState == FormWindowState.Maximized });
                return null;
            }
            case "window_close":
            {
                Close();
                return null;
            }
            case "window_start_dragging":
            {
                PlatformServices.ReleaseCapture();
                PlatformServices.SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                return null;
            }
            case "window_close_quick_capture":
            {
                _quickCaptureForm?.Hide();
                return null;
            }
            default:
                return null;
        }
    }

    private AppSettingsDto GetCurrentSettingsDto()
    {
        return new AppSettingsDto
        {
            Theme = _repo.GetSetting("theme") ?? "system",
            CloseToTray = (_repo.GetSetting("closeToTray") ?? "true") != "false",
            StartWithWindows = (_repo.GetSetting("startWithWindows") ?? "false") == "true",
            Hotkey = _repo.GetSetting("hotkey") ?? "Ctrl+Shift+Space",
            KeepFileCopy = (_repo.GetSetting("keepFileCopy") ?? "false") == "true",
            AutoSaveOnPaste = (_repo.GetSetting("autoSaveOnPaste") ?? "true") != "false",
            DataFolder = _appDataDir,
            Version = "1.0.0",
            ReducedMotion = !SystemInformation.UIEffectsEnabled
        };
    }

    private static Image? GetClipboardImageRobust()
    {
        for (int i = 0; i < 8; i++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null)
                {
                    Thread.Sleep(30);
                    continue;
                }

                // 1. Direct PNG stream / bytes (gives 32-bit ARGB with transparency from browsers & Snipping Tool)
                if (data.GetDataPresent("PNG", false))
                {
                    if (data.GetData("PNG") is MemoryStream ms)
                    {
                        try { return Image.FromStream(ms); } catch { }
                    }
                    else if (data.GetData("PNG") is byte[] bytes)
                    {
                        try { return Image.FromStream(new MemoryStream(bytes)); } catch { }
                    }
                }

                if (data.GetDataPresent("image/png", false))
                {
                    if (data.GetData("image/png") is MemoryStream ms)
                    {
                        try { return Image.FromStream(ms); } catch { }
                    }
                }

                // 2. Standard Bitmap
                if (data.GetDataPresent(DataFormats.Bitmap, true))
                {
                    if (Clipboard.GetImage() is Image img)
                    {
                        return img;
                    }
                }

                // 3. Device Independent Bitmap
                if (data.GetDataPresent("DeviceIndependentBitmap", false))
                {
                    if (Clipboard.GetImage() is Image img)
                    {
                        return img;
                    }
                }

                break;
            }
            catch (ExternalException)
            {
                Thread.Sleep(35);
            }
            catch
            {
                break;
            }
        }
        return null;
    }

    private static string? GetClipboardImageFilePathRobust()
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList();
                    if (files.Count > 0 && files[0] is string path && File.Exists(path))
                    {
                        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
                        if (new[] { "PNG", "JPG", "JPEG", "WEBP", "BMP", "GIF" }.Contains(ext))
                        {
                            return path;
                        }
                    }
                }
                break;
            }
            catch (ExternalException)
            {
                Thread.Sleep(30);
            }
            catch
            {
                break;
            }
        }
        return null;
    }

    private InboxItemDto? PasteScreenshotOnlyFromClipboardNative(string? customTitle = null, string? customContent = null, List<string>? customTags = null)
    {
        var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        using var img = GetClipboardImageRobust();
        if (img != null)
        {
            var fileName = $"shot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.png";
            var fullPath = Path.Combine(_screenshotsDir, fileName);
            img.Save(fullPath, ImageFormat.Png);

            var thumbUrl = $"https://screenshots.deskinbox.local/{fileName}";
            var dims = $"{img.Width} × {img.Height}";
            var metaJson = JsonSerializer.SerializeToElement(new
            {
                dimensions = dims,
                filePath = fullPath,
                thumbnailUrl = thumbUrl,
                source = "Clipboard Screenshot"
            });
            var metaDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson.GetRawText()) ?? new();

            var title = string.IsNullOrWhiteSpace(customTitle)
                ? $"Screenshot {DateTime.Now:h:mm tt} ({dims})"
                : customTitle.Trim();
            var content = string.IsNullOrWhiteSpace(customContent)
                ? $"Captured screenshot ({dims})"
                : customContent.Trim();
            var tags = (customTags != null && customTags.Count > 0)
                ? customTags
                : new List<string> { "#screenshot", "#inbox" };

            var item = new InboxItemDto
            {
                Id = $"shot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                Type = "screenshot",
                Title = title,
                Content = content,
                Url = fullPath,
                Tags = tags,
                CreatedAt = nowIso,
                UpdatedAt = nowIso,
                Metadata = metaDict
            };
            _repo.UpsertItem(item);
            EmitToWebView("items:changed", new { });
            return item;
        }

        var imageFilePath = GetClipboardImageFilePathRobust();
        if (!string.IsNullOrEmpty(imageFilePath) && File.Exists(imageFilePath))
        {
            var keepCopy = (_repo.GetSetting("keepFileCopy") ?? "false") == "true";
            var item = CreateFileOrScreenshotItemFromPath(imageFilePath, customTitle, customContent, customTags ?? new List<string> { "#screenshot", "#inbox" }, null, keepCopy);
            EmitToWebView("items:changed", new { });
            return item;
        }

        return null;
    }

    private InboxItemDto? PasteFromClipboardNative(bool notifyMainWindow)
    {
        var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        // 1. If an image is on clipboard, treat as screenshot
        var shot = PasteScreenshotOnlyFromClipboardNative();
        if (shot != null)
        {
            if (notifyMainWindow)
            {
                EmitToWebView("items:changed", new { });
                EmitToWebView("toast:show", new { title = "Screenshot saved", message = shot.Title });
            }
            return shot;
        }

        // 2. Image or regular files from FileDropList
        if (Clipboard.ContainsFileDropList())
        {
            var files = Clipboard.GetFileDropList();
            if (files.Count > 0 && files[0] is string firstFile && File.Exists(firstFile))
            {
                var keepCopy = (_repo.GetSetting("keepFileCopy") ?? "false") == "true";
                var created = CreateFileOrScreenshotItemFromPath(firstFile, null, null, new List<string> { "#inbox" }, null, keepCopy);
                if (notifyMainWindow)
                {
                    EmitToWebView("items:changed", new { });
                    EmitToWebView("toast:show", new { title = "File pasted to Inbox", message = created.Title });
                }
                return created;
            }
        }

        // 3. Text or Link
        if (Clipboard.ContainsText())
        {
            var text = Clipboard.GetText().Trim();
            if (!string.IsNullOrEmpty(text))
            {
                bool isUrl = Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
                             (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
                var domain = isUrl && uri != null ? uri.Host.Replace("www.", "") : "";
                var wordCount = text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                var metaJson = JsonSerializer.SerializeToElement(isUrl ? (object)new { domain } : new { wordCount });
                var metaDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson.GetRawText()) ?? new();

                var item = new InboxItemDto
                {
                    Id = $"paste-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                    Type = isUrl ? "link" : "note",
                    Title = isUrl ? (string.IsNullOrEmpty(domain) ? text : domain) : text.Split('\n')[0].Trim(),
                    Content = text,
                    Url = isUrl ? text : "",
                    Tags = new List<string> { "#inbox" },
                    CreatedAt = nowIso,
                    UpdatedAt = nowIso,
                    Metadata = metaDict
                };
                _repo.UpsertItem(item);
                if (notifyMainWindow)
                {
                    EmitToWebView("items:changed", new { });
                    EmitToWebView("toast:show", new { title = "Pasted to Inbox", message = item.Title });
                }
                return item;
            }
        }

        return null;
    }

    private object StageClipboardScreenshotNative()
    {
        using var img = GetClipboardImageRobust();
        if (img != null)
        {
            var fileName = $"shot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.png";
            var fullPath = Path.Combine(_screenshotsDir, fileName);
            img.Save(fullPath, ImageFormat.Png);
            var dims = $"{img.Width} × {img.Height}";
            return new
            {
                hasImage = true,
                path = fullPath,
                thumbnailUrl = $"https://screenshots.deskinbox.local/{fileName}",
                dimensions = dims,
                title = $"Screenshot ({dims})"
            };
        }

        var imageFilePath = GetClipboardImageFilePathRobust();
        if (!string.IsNullOrEmpty(imageFilePath) && File.Exists(imageFilePath))
        {
            var fileName = $"shot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Path.GetFileName(imageFilePath)}";
            var fullPath = Path.Combine(_screenshotsDir, fileName);
            File.Copy(imageFilePath, fullPath, overwrite: true);
            string dims = "Image";
            try
            {
                using var fileImg = Image.FromFile(fullPath);
                dims = $"{fileImg.Width} × {fileImg.Height}";
            }
            catch { }
            return new
            {
                hasImage = true,
                path = fullPath,
                thumbnailUrl = $"https://screenshots.deskinbox.local/{fileName}",
                dimensions = dims,
                title = Path.GetFileNameWithoutExtension(imageFilePath)
            };
        }

        return new { hasImage = false };
    }

    private object? SaveDataUrlScreenshotNative(string dataUrl, bool stageOnly, string? customTitle)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var commaIdx = dataUrl.IndexOf(',');
        var base64 = commaIdx >= 0 ? dataUrl[(commaIdx + 1)..] : dataUrl;
        var bytes = Convert.FromBase64String(base64);
        using var ms = new MemoryStream(bytes);
        using var img = Image.FromStream(ms);

        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var fileName = $"shot-{ts}.png";
        var fullPath = Path.Combine(_screenshotsDir, fileName);
        img.Save(fullPath, ImageFormat.Png);

        var dims = $"{img.Width} × {img.Height}";
        var thumbUrl = $"https://screenshots.deskinbox.local/{fileName}";
        var resolvedTitle = string.IsNullOrWhiteSpace(customTitle) ? $"Clipboard Screenshot ({dims})" : customTitle.Trim();

        if (stageOnly)
        {
            return new
            {
                hasImage = true,
                path = fullPath,
                thumbnailUrl = thumbUrl,
                dimensions = dims,
                title = resolvedTitle
            };
        }

        var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var metaJson = JsonSerializer.SerializeToElement(new
        {
            dimensions = dims,
            filePath = fullPath,
            thumbnailUrl = thumbUrl
        });
        var metaDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson.GetRawText()) ?? new();

        var item = new InboxItemDto
        {
            Id = $"shot-{ts}",
            Type = "screenshot",
            Title = resolvedTitle,
            Content = $"Saved PNG screenshot ({dims}) to {fullPath}",
            Url = fullPath,
            Tags = new List<string> { "#screenshot", "#inbox" },
            CreatedAt = nowIso,
            UpdatedAt = nowIso,
            Metadata = metaDict
        };
        _repo.UpsertItem(item);
        EmitToWebView("items:changed", new { });
        return item;
    }

    private async Task<object> CaptureScreenNowNativeAsync(bool stageOnly, string? customTitle = null)
    {
        var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        double prevMainOpacity = Opacity;
        bool qcWasVisible = _quickCaptureForm != null && !_quickCaptureForm.IsDisposed && _quickCaptureForm.Visible;

        try
        {
            if (qcWasVisible && _quickCaptureForm != null) _quickCaptureForm.Opacity = 0;
            Opacity = 0;
            await Task.Delay(110);

            using var bmp = new Bitmap(bounds.Width, bounds.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var fileName = $"shot-{ts}.png";
            var fullPath = Path.Combine(_screenshotsDir, fileName);
            bmp.Save(fullPath, ImageFormat.Png);

            var dims = $"{bounds.Width} × {bounds.Height}";
            var thumbUrl = $"https://screenshots.deskinbox.local/{fileName}";
            var title = string.IsNullOrWhiteSpace(customTitle) ? $"Screen Capture ({dims})" : customTitle.Trim();

            if (stageOnly)
            {
                return new
                {
                    hasImage = true,
                    path = fullPath,
                    thumbnailUrl = thumbUrl,
                    dimensions = dims,
                    title
                };
            }

            var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            var metaJson = JsonSerializer.SerializeToElement(new
            {
                dimensions = dims,
                filePath = fullPath,
                thumbnailUrl = thumbUrl
            });
            var metaDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson.GetRawText()) ?? new();

            var item = new InboxItemDto
            {
                Id = $"shot-{ts}",
                Type = "screenshot",
                Title = title,
                Content = $"Captured desktop screen ({dims})",
                Url = fullPath,
                Tags = new List<string> { "#screenshot", "#inbox" },
                CreatedAt = nowIso,
                UpdatedAt = nowIso,
                Metadata = metaDict
            };
            _repo.UpsertItem(item);
            EmitToWebView("items:changed", new { });
            return item;
        }
        finally
        {
            Opacity = prevMainOpacity;
            if (qcWasVisible && _quickCaptureForm != null && !_quickCaptureForm.IsDisposed)
            {
                _quickCaptureForm.Opacity = 1;
                _quickCaptureForm.Activate();
            }
        }
    }

    private static object CopyImageToClipboardNative(string path, string dataUrl)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            using var img = Image.FromFile(path);
            using var copy = new Bitmap(img);
            Clipboard.SetImage(copy);
            return new { copied = true };
        }
        if (!string.IsNullOrWhiteSpace(dataUrl))
        {
            var commaIdx = dataUrl.IndexOf(',');
            var base64 = commaIdx >= 0 ? dataUrl[(commaIdx + 1)..] : dataUrl;
            var bytes = Convert.FromBase64String(base64);
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            using var copy = new Bitmap(img);
            Clipboard.SetImage(copy);
            return new { copied = true };
        }
        return new { copied = false };
    }

    private InboxItemDto CreateFileOrScreenshotItemFromPath(
        string rawPath,
        string? customTitle,
        string? customContent,
        List<string>? tags,
        string? reminderPreset,
        bool keepCopy)
    {
        var fullPath = InboxRepository.ValidateExistingPath(rawPath);
        var info = new FileInfo(fullPath);
        var ext = info.Extension.TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrEmpty(ext)) ext = "FILE";

        bool isImage = new[] { "PNG", "JPG", "JPEG", "WEBP", "BMP", "GIF" }.Contains(ext);
        var storedPath = fullPath;
        string? thumbnailUrl = null;
        string? dimensions = null;

        if (isImage)
        {
            var destName = $"shot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{info.Name}";
            var destPath = Path.Combine(_screenshotsDir, destName);
            File.Copy(fullPath, destPath, overwrite: true);
            try
            {
                using var img = Image.FromFile(destPath);
                dimensions = $"{img.Width} × {img.Height}";
            }
            catch
            {
                dimensions = "Image";
            }
            thumbnailUrl = $"https://screenshots.deskinbox.local/{destName}";
            if (keepCopy) storedPath = destPath;
        }
        else if (keepCopy)
        {
            var destPath = Path.Combine(_filesDir, $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{info.Name}");
            File.Copy(fullPath, destPath, overwrite: true);
            storedPath = destPath;
        }

        var sizeFormatted = FormatBytes(info.Length);
        var rem = InboxRepository.ComputeReminder(reminderPreset, DateTimeOffset.Now);
        var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        var metaObj = new Dictionary<string, object?>
        {
            ["fileSize"] = sizeFormatted,
            ["extension"] = ext,
            ["filePath"] = storedPath,
            ["keptCopy"] = keepCopy
        };
        if (dimensions != null) metaObj["dimensions"] = dimensions;
        if (thumbnailUrl != null) metaObj["thumbnailUrl"] = thumbnailUrl;

        var metaJson = JsonSerializer.SerializeToElement(metaObj);
        var metaDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson.GetRawText()) ?? new();

        var dto = new InboxItemDto
        {
            Id = $"file-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid().ToString("N")[..4]}",
            Type = isImage ? "screenshot" : "file",
            Title = string.IsNullOrWhiteSpace(customTitle) ? info.Name : customTitle.Trim(),
            Content = string.IsNullOrWhiteSpace(customContent) ? $"{ext} file ({sizeFormatted})" : customContent.Trim(),
            Url = storedPath,
            Tags = (tags != null && tags.Count > 0) ? tags : new List<string> { isImage ? "#screenshot" : "#files" },
            Reminder = rem?.Label,
            ReminderAt = rem?.ReminderAtIso,
            CreatedAt = nowIso,
            UpdatedAt = nowIso,
            Metadata = metaDict
        };
        _repo.UpsertItem(dto);
        return dto;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }

    private void OnFormDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void OnFormDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            var keepCopy = (_repo.GetSetting("keepFileCopy") ?? "false") == "true";
            InboxItemDto? lastCreated = null;
            foreach (var file in files)
            {
                if (File.Exists(file))
                {
                    lastCreated = CreateFileOrScreenshotItemFromPath(file, null, null, new List<string> { "#files" }, null, keepCopy);
                }
            }
            if (lastCreated != null)
            {
                EmitToWebView("items:changed", new { });
                EmitToWebView("toast:show", new { title = "Saved to DeskInbox", message = lastCreated.Title });
            }
        }
    }

    private void CheckDueReminders()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var dueList = _repo.GetDueReminders(nowUtc);
        foreach (var item in dueList)
        {
            _repo.MarkReminderNotified(item.Id, nowUtc);
            PlatformServices.ShowNativeReminderToast(item.Id, item.Title, item.Content, HandleToastActivation);
            EmitToWebView("toast:show", new { title = "Reminder Due", message = item.Title });
        }
    }

    public void HandleToastActivation(string arguments, string fallbackItemId)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => HandleToastActivation(arguments, fallbackItemId));
            return;
        }

        var itemId = fallbackItemId;
        foreach (var part in arguments.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("itemId=", StringComparison.OrdinalIgnoreCase))
                itemId = Uri.UnescapeDataString(part["itemId=".Length..]);
        }

        if (arguments.Contains("action=snooze", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(itemId))
        {
            _repo.SnoozeReminder(itemId, TimeSpan.FromHours(1), DateTimeOffset.UtcNow);
            EmitToWebView("items:changed", new { });
            EmitToWebView("toast:show", new { title = "Snoozed 1 hour", message = "Reminder rescheduled for +1h" });
        }
        else
        {
            ShowAndActivateMainWindow();
            if (!string.IsNullOrEmpty(itemId))
            {
                EmitToWebView("nav:select-item", new { id = itemId });
            }
        }
    }

    private void RegisterConfiguredHotkey()
    {
        PlatformServices.UnregisterHotKey(Handle, HotkeyId);
        var hk = _repo.GetSetting("hotkey") ?? "Ctrl+Shift+Space";
        var (mods, vk) = PlatformServices.ParseHotkey(hk);
        PlatformServices.RegisterHotKey(Handle, HotkeyId, mods, vk);
    }

    public async void ShowQuickCaptureWindow()
    {
        if (_quickCaptureForm == null || _quickCaptureForm.IsDisposed)
        {
            _quickCaptureForm = new Form
            {
                Text = "DeskInbox Quick Capture",
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen,
                Size = new Size(560, 340),
                TopMost = true,
                ShowInTaskbar = false,
                BackColor = Color.FromArgb(35, 36, 58),
                Icon = Icon
            };

            _quickCaptureWebView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.Transparent
            };
            _quickCaptureForm.Controls.Add(_quickCaptureWebView);
            _quickCaptureForm.Deactivate += (_, _) => _quickCaptureForm.Hide();

            var isDark = (_repo.GetSetting("theme") ?? "dark") != "normal";
            PlatformServices.ApplyMicaOrAcrylic(_quickCaptureForm.Handle, isDark);

            var webViewDataDir = Path.Combine(_appDataDir, "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, webViewDataDir);
            await _quickCaptureWebView.EnsureCoreWebView2Async(env);
            _quickCaptureWebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "app.deskinbox.local",
                _wwwDir,
                CoreWebView2HostResourceAccessKind.Allow);
            _quickCaptureWebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "screenshots.deskinbox.local",
                _screenshotsDir,
                CoreWebView2HostResourceAccessKind.Allow);
            _quickCaptureWebView.CoreWebView2.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
                {
                    args.State = CoreWebView2PermissionState.Allow;
                }
            };
            _quickCaptureWebView.CoreWebView2.WebMessageReceived += async (_, e) =>
            {
                await HandleWebMessageAsync(_quickCaptureWebView, e.TryGetWebMessageAsString());
            };
            _quickCaptureWebView.CoreWebView2.Navigate("https://app.deskinbox.local/index.html?mode=quick-capture");
        }

        _quickCaptureForm.Show();
        _quickCaptureForm.Activate();
        _quickCaptureWebView?.Focus();
        _quickCaptureWebView?.CoreWebView2?.ExecuteScriptAsync("document.getElementById('quickBarTitleInput')?.focus();");
    }

    public void ShowAndActivateMainWindow()
    {
        if (InvokeRequired)
        {
            BeginInvoke(ShowAndActivateMainWindow);
            return;
        }
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        Activate();
        BringToFront();
    }

    public void ExitApplication()
    {
        _allowExit = true;
        SaveWindowBounds();
        PlatformServices.UnregisterHotKey(Handle, HotkeyId);
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveWindowBounds();
        bool closeToTray = (_repo.GetSetting("closeToTray") ?? "true") != "false";
        if (!_allowExit && e.CloseReason == CloseReason.UserClosing && closeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        PlatformServices.UnregisterHotKey(Handle, HotkeyId);
        _trayIcon.Visible = false;
        base.OnFormClosing(e);
    }

    private void OnFormResize(object? sender, EventArgs e)
    {
        EmitToWebView("window:maximized", new { maximized = WindowState == FormWindowState.Maximized });
    }

    private Rectangle ComputeIdealWindowBounds(Rectangle workArea)
    {
        double dpiScale = Math.Max(1.0, DeviceDpi / 96.0);
        int maxW = Math.Max(820, workArea.Width - 96);
        int maxH = Math.Max(520, workArea.Height - 80);

        int desiredH = (int)Math.Round(Math.Min(workArea.Height * 0.82, 780 * dpiScale));
        int h = Math.Clamp(desiredH, Math.Min(560, maxH), maxH);

        int desiredW = (int)Math.Round(Math.Max(h * 1.6, Math.Min(workArea.Width * 0.82, 1240 * dpiScale)));
        int w = Math.Clamp(desiredW, Math.Min(900, maxW), maxW);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        return new Rectangle(x, y, w, h);
    }

    private void ApplyDefaultWorkingAreaBounds()
    {
        var screen = Screen.FromPoint(Cursor.Position) ?? Screen.PrimaryScreen;
        var workArea = screen?.WorkingArea ?? new Rectangle(0, 0, 1440, 860);
        MaximizedBounds = new Rectangle(0, 0, workArea.Width, workArea.Height);
        MinimumSize = new Size(Math.Min(860, Math.Max(720, workArea.Width - 64)), Math.Min(540, Math.Max(460, workArea.Height - 64)));
        StartPosition = FormStartPosition.Manual;
        Bounds = ComputeIdealWindowBounds(workArea);
    }

    private void ClampToScreenWorkingArea()
    {
        try
        {
            var screen = Screen.FromControl(this) ?? Screen.PrimaryScreen;
            if (screen == null) return;
            var work = screen.WorkingArea;
            MaximizedBounds = new Rectangle(0, 0, work.Width, work.Height);

            if (WindowState == FormWindowState.Normal)
            {
                int maxW = Math.Max(760, work.Width - 40);
                int maxH = Math.Max(500, work.Height - 40);
                int w = Math.Min(Width, maxW);
                int h = Math.Min(Height, maxH);
                if (Width >= work.Width - 24 || Height >= work.Height - 24)
                {
                    var ideal = ComputeIdealWindowBounds(work);
                    w = ideal.Width;
                    h = ideal.Height;
                }
                int x = Math.Clamp(Left, work.Left + 8, Math.Max(work.Left + 8, work.Right - w - 8));
                int y = Math.Clamp(Top, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
                Bounds = new Rectangle(x, y, w, h);
            }
        }
        catch { /* ignore */ }
    }

    private void SaveWindowBounds()
    {
        try
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var stateObj = new
            {
                x = bounds.X,
                y = bounds.Y,
                w = Math.Max(860, bounds.Width),
                h = Math.Max(540, bounds.Height),
                max = WindowState == FormWindowState.Maximized
            };
            _repo.SetSetting("window_bounds_v2", JsonSerializer.Serialize(stateObj));
        }
        catch { /* ignore */ }
    }

    private void RestoreWindowBounds()
    {
        try
        {
            var raw = _repo.GetSetting("window_bounds_v2");
            if (string.IsNullOrWhiteSpace(raw)) return;
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            int w = Math.Max(860, root.GetProperty("w").GetInt32());
            int h = Math.Max(540, root.GetProperty("h").GetInt32());
            int x = root.GetProperty("x").GetInt32();
            int y = root.GetProperty("y").GetInt32();
            bool max = root.TryGetProperty("max", out var mProp) && mProp.GetBoolean();

            var candidate = new Rectangle(x, y, w, h);
            var targetScreen = Screen.AllScreens.FirstOrDefault(s => s.WorkingArea.IntersectsWith(candidate)) ?? Screen.PrimaryScreen;
            if (targetScreen != null)
            {
                var work = targetScreen.WorkingArea;
                MaximizedBounds = new Rectangle(0, 0, work.Width, work.Height);
                if (w >= work.Width - 32 || h >= work.Height - 32)
                {
                    Bounds = ComputeIdealWindowBounds(work);
                }
                else
                {
                    int clampedW = Math.Min(w, work.Width - 40);
                    int clampedH = Math.Min(h, work.Height - 40);
                    int clampedX = Math.Clamp(x, work.Left + 8, Math.Max(work.Left + 8, work.Right - clampedW - 8));
                    int clampedY = Math.Clamp(y, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - clampedH - 8));
                    StartPosition = FormStartPosition.Manual;
                    Bounds = new Rectangle(clampedX, clampedY, clampedW, clampedH);
                }
            }
            if (max) WindowState = FormWindowState.Maximized;
        }
        catch { /* ignore */ }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            ShowQuickCaptureWindow();
            return;
        }

        // Eliminate standard non-client area borders/frames (removes black outline frame)
        const int WM_NCCALCSIZE = 0x0083;
        if (m.Msg == WM_NCCALCSIZE)
        {
            m.Result = IntPtr.Zero;
            return;
        }

        const int WM_NCPAINT = 0x0085;
        if (m.Msg == WM_NCPAINT)
        {
            m.Result = IntPtr.Zero;
            return;
        }

        const int WM_NCACTIVATE = 0x0086;
        if (m.Msg == WM_NCACTIVATE)
        {
            m.Result = (IntPtr)1;
            return;
        }

        // Constrain borderless maximized window strictly to the monitor WorkingArea (keeps Windows Taskbar/Dock visible)
        const int WM_GETMINMAXINFO = 0x0024;
        if (m.Msg == WM_GETMINMAXINFO)
        {
            base.WndProc(ref m);
            WmGetMinMaxInfo(m.LParam);
            return;
        }

        // Borderless window resize hit testing (6px border grip)
        const int WM_NCHITTEST = 0x0084;
        if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            if ((int)m.Result == 1) // HTCLIENT
            {
                var pt = PointToClient(new Point(m.LParam.ToInt32()));
                const int grip = 6;
                if (pt.X < grip && pt.Y < grip) { m.Result = (IntPtr)13; return; } // HTTOPLEFT
                if (pt.X > Width - grip && pt.Y < grip) { m.Result = (IntPtr)14; return; } // HTTOPRIGHT
                if (pt.X < grip && pt.Y > Height - grip) { m.Result = (IntPtr)16; return; } // HTBOTTOMLEFT
                if (pt.X > Width - grip && pt.Y > Height - grip) { m.Result = (IntPtr)17; return; } // HTBOTTOMRIGHT
                if (pt.X < grip) { m.Result = (IntPtr)10; return; } // HTLEFT
                if (pt.X > Width - grip) { m.Result = (IntPtr)11; return; } // HTRIGHT
                if (pt.Y < grip) { m.Result = (IntPtr)12; return; } // HTTOP
                if (pt.Y > Height - grip) { m.Result = (IntPtr)15; return; } // HTBOTTOM
            }
            return;
        }

        base.WndProc(ref m);
    }

    private void WmGetMinMaxInfo(IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
        IntPtr monitor = MonitorFromWindow(Handle, MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref monitorInfo))
            {
                var rcWork = monitorInfo.rcWork;
                var rcMonitor = monitorInfo.rcMonitor;
                mmi.ptMaxPosition.X = Math.Abs(rcWork.Left - rcMonitor.Left);
                mmi.ptMaxPosition.Y = Math.Abs(rcWork.Top - rcMonitor.Top);
                mmi.ptMaxSize.X = Math.Abs(rcWork.Right - rcWork.Left);
                mmi.ptMaxSize.Y = Math.Abs(rcWork.Bottom - rcWork.Top);
                mmi.ptMinTrackSize.X = MinimumSize.Width;
                mmi.ptMinTrackSize.Y = MinimumSize.Height;
            }
        }
        Marshal.StructureToPtr(mmi, lParam, true);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}
