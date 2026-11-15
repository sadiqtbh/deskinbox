using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace DeskInbox.Core;

public sealed class InboxRepository : IDisposable
{
    private readonly string _connectionString;
    private readonly SqliteConnection? _keepAliveConn;

    public string DbPath { get; }

    public InboxRepository(string dbPath)
    {
        DbPath = dbPath;
        if (dbPath == ":memory:")
        {
            _connectionString = "Data Source=DeskInboxMem;Mode=Memory;Cache=Shared";
            _keepAliveConn = new SqliteConnection(_connectionString);
            _keepAliveConn.Open();
        }
        else
        {
            var dir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();
        }
        InitializeSchema();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    public void InitializeSchema()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS items (
                id TEXT PRIMARY KEY,
                type TEXT NOT NULL,
                title TEXT NOT NULL,
                content TEXT NOT NULL DEFAULT '',
                url TEXT NOT NULL DEFAULT '',
                tags TEXT NOT NULL DEFAULT '[]',
                starred INTEGER NOT NULL DEFAULT 0,
                archived INTEGER NOT NULL DEFAULT 0,
                trashed INTEGER NOT NULL DEFAULT 0,
                completed INTEGER NOT NULL DEFAULT 0,
                reminder TEXT,
                reminder_at TEXT,
                notified_at TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                metadata TEXT NOT NULL DEFAULT '{}'
            );
            CREATE VIRTUAL TABLE IF NOT EXISTS items_fts USING fts5(
                id UNINDEXED,
                title,
                content,
                url,
                tags
            );
            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
        ";
        cmd.ExecuteNonQuery();
    }

    public static string ValidateHttpUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            throw new ArgumentException("URL cannot be empty.");
        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 2048)
            throw new ArgumentException("URL exceeds maximum allowed length (2048).");
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            throw new ArgumentException("Invalid URL format.");
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only http:// and https:// URLs are permitted.");
        }
        return uri.ToString();
    }

    public static string ValidateExistingPath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            throw new ArgumentException("File path cannot be empty.");
        var trimmed = rawPath.Trim();
        if (trimmed.Length > 1024)
            throw new ArgumentException("File path exceeds maximum length (1024).");
        var full = Path.GetFullPath(trimmed);
        if (!File.Exists(full) && !Directory.Exists(full))
            throw new FileNotFoundException("Target file or folder does not exist on disk.", full);
        return full;
    }

    public static string? NormalizeTag(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = Regex.Replace(raw.Trim(), @"\s+", "-");
        clean = Regex.Replace(clean, @"[^\w#-]", "");
        if (clean.Length > 40) clean = clean[..40];
        if (string.IsNullOrEmpty(clean) || clean == "#") return null;
        return clean.StartsWith('#') ? clean.ToLowerInvariant() : "#" + clean.ToLowerInvariant();
    }

    public static (string ReminderAtIso, string Label)? ComputeReminder(string? preset, DateTimeOffset nowLocal)
    {
        if (string.IsNullOrWhiteSpace(preset)) return null;
        switch (preset.Trim().ToLowerInvariant())
        {
            case "later":
            {
                var target = nowLocal.AddHours(3);
                return (target.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), "Later Today");
            }
            case "tomorrow":
            {
                var nextDay = nowLocal.Date.AddDays(1).AddHours(9);
                var target = new DateTimeOffset(nextDay, nowLocal.Offset);
                return (target.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), "Tomorrow 9:00 AM");
            }
            case "monday":
            {
                var dayOfWeek = (int)nowLocal.DayOfWeek; // 0 = Sun, 1 = Mon ... 6 = Sat
                var daysUntilMonday = dayOfWeek == 0 ? 1 : 8 - dayOfWeek;
                var nextMon = nowLocal.Date.AddDays(daysUntilMonday).AddHours(9);
                var target = new DateTimeOffset(nextMon, nowLocal.Offset);
                return (target.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), "Mon 9:00 AM");
            }
            default:
                return null;
        }
    }

    public void EnsureSeededOnFirstRun()
    {
        if (GetSetting("seeded") == "1") return;

        var seeds = GetDefaultSeedItems();
        foreach (var item in seeds)
        {
            UpsertItem(item);
        }
        SetSetting("seeded", "1");
    }

    public static List<InboxItemDto> GetDefaultSeedItems()
    {
        const string seedJson = @"[
            { ""id"": ""win-1"", ""type"": ""link"", ""title"": ""WinUI 3 & Windows App SDK Guidelines"", ""content"": ""Official Microsoft desktop engineering specifications for building native Windows 11 apps using Fluent Design."", ""url"": ""https://learn.microsoft.com/windows/apps/design/"", ""tags"": [""#windows-app"", ""#design-system""], ""starred"": true, ""createdAt"": ""2026-11-10T22:30:00Z"", ""updatedAt"": ""2026-11-10T22:30:00Z"", ""reminder"": ""Tomorrow 9:00 AM"", ""reminderAt"": ""2026-11-12T09:00:00Z"", ""metadata"": { ""domain"": ""learn.microsoft.com"" } },
            { ""id"": ""win-2"", ""type"": ""note"", ""title"": ""Windows Clipboard Hook Script"", ""content"": ""// Native Windows Shell Clipboard Listener\nAddClipboardFormatListener(hwnd);"", ""tags"": [""#dev-tools"", ""#windows-app""], ""starred"": true, ""createdAt"": ""2026-11-10T21:45:00Z"", ""updatedAt"": ""2026-11-10T21:45:00Z"", ""metadata"": { ""wordCount"": 8 } },
            { ""id"": ""win-3"", ""type"": ""file"", ""title"": ""DeskInbox-v1.2.0-Setup-x64.msix"", ""content"": ""Windows MSIX signed installer bundle for desktop release."", ""url"": ""C:\\Users\\Yeasin\\Downloads\\DeskInbox-v1.2.0-Setup-x64.msix"", ""tags"": [""#windows-app"", ""#release""], ""createdAt"": ""2026-11-10T20:10:00Z"", ""updatedAt"": ""2026-11-10T20:10:00Z"", ""metadata"": { ""fileSize"": ""64.8 MB"", ""extension"": ""MSIX"" } },
            { ""id"": ""win-4"", ""type"": ""task"", ""title"": ""Verify MSIX Store Packaging with Yeasin"", ""content"": ""Confirm Square44x44 and Square150x150 assets are verified in AppxManifest."", ""tags"": [""#work"", ""#release""], ""createdAt"": ""2026-11-10T19:00:00Z"", ""updatedAt"": ""2026-11-10T19:00:00Z"", ""reminder"": ""Friday 5:00 PM"", ""reminderAt"": ""2026-11-13T17:00:00Z"", ""metadata"": { ""priority"": ""High"" } },
            { ""id"": ""win-5"", ""type"": ""screenshot"", ""title"": ""Dark Mode Contrast Test"", ""content"": ""Screenshot testing contrast ratio on OLED monitors with dark Mica backdrop."", ""tags"": [""#design-system"", ""#research""], ""createdAt"": ""2026-11-10T18:15:00Z"", ""updatedAt"": ""2026-11-10T18:15:00Z"", ""metadata"": { ""dimensions"": ""1920 × 1080"" } },
            { ""id"": ""win-6"", ""type"": ""link"", ""title"": ""Universal Inboxes for PC Productivity"", ""content"": ""Capturing tabs and snippets in one inbox eliminates context switching across desktop workflows."", ""url"": ""https://techcrunch.com/2026/11/10/universal-pc-inbox-productivity/"", ""tags"": [""#reading"", ""#research""], ""createdAt"": ""2026-11-10T16:20:00Z"", ""updatedAt"": ""2026-11-10T16:20:00Z"", ""reminder"": ""Later Today"", ""reminderAt"": ""2026-11-11T18:00:00Z"", ""metadata"": { ""domain"": ""techcrunch.com"" } },
            { ""id"": ""win-7"", ""type"": ""note"", ""title"": ""Local SQLite Storage Architecture"", ""content"": ""Local database stored in AppData\\Local\\DeskInbox for offline search."", ""tags"": [""#dev-tools""], ""createdAt"": ""2026-11-10T14:40:00Z"", ""updatedAt"": ""2026-11-10T14:40:00Z"", ""metadata"": { ""wordCount"": 9 } },
            { ""id"": ""win-8"", ""type"": ""task"", ""title"": ""Validate DNS and SSL for www.deskinbox.online"", ""content"": ""Check Cloudflare edge rules and support@deskinbox.online routing."", ""url"": ""https://www.deskinbox.online"", ""tags"": [""#dev-tools"", ""#work""], ""completed"": true, ""createdAt"": ""2026-11-10T12:00:00Z"", ""updatedAt"": ""2026-11-10T12:00:00Z"", ""metadata"": { ""priority"": ""Normal"" } },
            { ""id"": ""win-9"", ""type"": ""link"", ""title"": ""Yeasin Arafat Sadiq — Portfolio"", ""content"": ""Creator and developer behind DeskInbox. Systems and desktop tools."", ""url"": ""https://sadiqtbh.dev"", ""tags"": [""#dev-tools""], ""createdAt"": ""2026-11-10T10:00:00Z"", ""updatedAt"": ""2026-11-10T10:00:00Z"", ""metadata"": { ""domain"": ""sadiqtbh.dev"" } },
            { ""id"": ""win-10"", ""type"": ""file"", ""title"": ""DeskInbox-Brand-StyleGuide.pdf"", ""content"": ""Color definitions and original icon assets for DeskInbox."", ""url"": ""C:\\Users\\Yeasin\\Documents\\DeskInbox-Brand-StyleGuide.pdf"", ""tags"": [""#design-system""], ""createdAt"": ""2026-11-10T09:30:00Z"", ""updatedAt"": ""2026-11-10T09:30:00Z"", ""metadata"": { ""fileSize"": ""3.4 MB"", ""extension"": ""PDF"" } }
        ]";
        return JsonSerializer.Deserialize<List<InboxItemDto>>(seedJson) ?? new List<InboxItemDto>();
    }

    public void UpsertItem(InboxItemDto item)
    {
        if (string.IsNullOrWhiteSpace(item.Id))
            throw new ArgumentException("Item ID is required.");

        var validTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "note", "link", "screenshot", "file", "task" };
        var safeType = validTypes.Contains(item.Type) ? item.Type.ToLowerInvariant() : "note";
        var safeTitle = (item.Title ?? "Untitled").Trim();
        if (string.IsNullOrEmpty(safeTitle)) safeTitle = "Untitled";
        if (safeTitle.Length > 300) safeTitle = safeTitle[..300];

        var safeContent = (item.Content ?? string.Empty);
        if (safeContent.Length > 20000) safeContent = safeContent[..20000];

        var safeUrl = (item.Url ?? string.Empty).Trim();
        if (safeUrl.Length > 2048) safeUrl = safeUrl[..2048];

        var normalizedTags = (item.Tags ?? new List<string>())
            .Select(NormalizeTag)
            .Where(t => t != null)
            .Select(t => t!)
            .Distinct()
            .ToList();

        var nowIso = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var createdAt = string.IsNullOrWhiteSpace(item.CreatedAt) ? nowIso : item.CreatedAt;
        var updatedAt = string.IsNullOrWhiteSpace(item.UpdatedAt) ? nowIso : item.UpdatedAt;

        var tagsJson = JsonSerializer.Serialize(normalizedTags);
        var metaJson = JsonSerializer.Serialize(item.Metadata ?? new Dictionary<string, JsonElement>());

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO items (id, type, title, content, url, tags, starred, archived, trashed, completed, reminder, reminder_at, created_at, updated_at, metadata)
                VALUES ($id, $type, $title, $content, $url, $tags, $starred, $archived, $trashed, $completed, $reminder, $reminderAt, $createdAt, $updatedAt, $metadata)
                ON CONFLICT(id) DO UPDATE SET
                    type = excluded.type,
                    title = excluded.title,
                    content = excluded.content,
                    url = excluded.url,
                    tags = excluded.tags,
                    starred = excluded.starred,
                    archived = excluded.archived,
                    trashed = excluded.trashed,
                    completed = excluded.completed,
                    reminder = excluded.reminder,
                    reminder_at = excluded.reminder_at,
                    updated_at = excluded.updated_at,
                    metadata = excluded.metadata;
            ";
            cmd.Parameters.AddWithValue("$id", item.Id);
            cmd.Parameters.AddWithValue("$type", safeType);
            cmd.Parameters.AddWithValue("$title", safeTitle);
            cmd.Parameters.AddWithValue("$content", safeContent);
            cmd.Parameters.AddWithValue("$url", safeUrl);
            cmd.Parameters.AddWithValue("$tags", tagsJson);
            cmd.Parameters.AddWithValue("$starred", item.Starred ? 1 : 0);
            cmd.Parameters.AddWithValue("$archived", item.Archived ? 1 : 0);
            cmd.Parameters.AddWithValue("$trashed", item.Trashed ? 1 : 0);
            cmd.Parameters.AddWithValue("$completed", item.Completed ? 1 : 0);
            cmd.Parameters.AddWithValue("$reminder", (object?)item.Reminder ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$reminderAt", (object?)item.ReminderAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$createdAt", createdAt);
            cmd.Parameters.AddWithValue("$updatedAt", updatedAt);
            cmd.Parameters.AddWithValue("$metadata", metaJson);
            cmd.ExecuteNonQuery();
        }

        using (var delFts = conn.CreateCommand())
        {
            delFts.Transaction = tx;
            delFts.CommandText = "DELETE FROM items_fts WHERE id = $id;";
            delFts.Parameters.AddWithValue("$id", item.Id);
            delFts.ExecuteNonQuery();
        }

        using (var insFts = conn.CreateCommand())
        {
            insFts.Transaction = tx;
            insFts.CommandText = "INSERT INTO items_fts (id, title, content, url, tags) VALUES ($id, $title, $content, $url, $tags);";
            insFts.Parameters.AddWithValue("$id", item.Id);
            insFts.Parameters.AddWithValue("$title", safeTitle);
            insFts.Parameters.AddWithValue("$content", safeContent);
            insFts.Parameters.AddWithValue("$url", safeUrl);
            insFts.Parameters.AddWithValue("$tags", string.Join(" ", normalizedTags));
            insFts.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public List<InboxItemDto> ListAllItems()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, type, title, content, url, tags, starred, archived, trashed, completed, reminder, reminder_at, created_at, updated_at, metadata FROM items ORDER BY created_at DESC;";
        return ReadItems(cmd);
    }

    public InboxItemDto? GetItemById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, type, title, content, url, tags, starred, archived, trashed, completed, reminder, reminder_at, created_at, updated_at, metadata FROM items WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return ReadItems(cmd).FirstOrDefault();
    }

    public List<InboxItemDto> SearchFts(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return ListAllItems();

        var sanitized = Regex.Replace(query.Trim(), @"[^\w\s#-]", " ").Trim();
        if (string.IsNullOrWhiteSpace(sanitized))
            return ListAllItems();

        var ftsTerms = string.Join(" AND ", sanitized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => $"\"{t.Replace("\"", "")}\"*"));

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT i.id, i.type, i.title, i.content, i.url, i.tags, i.starred, i.archived, i.trashed, i.completed, i.reminder, i.reminder_at, i.created_at, i.updated_at, i.metadata
            FROM items i
            INNER JOIN items_fts f ON i.id = f.id
            WHERE items_fts MATCH $match
            ORDER BY i.created_at DESC;
        ";
        cmd.Parameters.AddWithValue("$match", ftsTerms);
        return ReadItems(cmd);
    }

    public void DeleteItem(string id)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        using (var cmd1 = conn.CreateCommand())
        {
            cmd1.Transaction = tx;
            cmd1.CommandText = "DELETE FROM items WHERE id = $id;";
            cmd1.Parameters.AddWithValue("$id", id);
            cmd1.ExecuteNonQuery();
        }
        using (var cmd2 = conn.CreateCommand())
        {
            cmd2.Transaction = tx;
            cmd2.CommandText = "DELETE FROM items_fts WHERE id = $id;";
            cmd2.Parameters.AddWithValue("$id", id);
            cmd2.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public int EmptyTrash()
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        using var cmdFts = conn.CreateCommand();
        cmdFts.Transaction = tx;
        cmdFts.CommandText = "DELETE FROM items_fts WHERE id IN (SELECT id FROM items WHERE trashed = 1);";
        cmdFts.ExecuteNonQuery();

        using var cmdDel = conn.CreateCommand();
        cmdDel.Transaction = tx;
        cmdDel.CommandText = "DELETE FROM items WHERE trashed = 1;";
        var removed = cmdDel.ExecuteNonQuery();
        tx.Commit();
        return removed;
    }

    public List<InboxItemDto> GetDueReminders(DateTimeOffset nowUtc)
    {
        var all = ListAllItems();
        var due = new List<InboxItemDto>();
        using var conn = OpenConnection();

        foreach (var item in all)
        {
            if (item.Trashed || item.Completed || string.IsNullOrWhiteSpace(item.ReminderAt))
                continue;

            if (!DateTimeOffset.TryParse(item.ReminderAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var remTime))
                continue;

            if (remTime <= nowUtc)
            {
                using var chk = conn.CreateCommand();
                chk.CommandText = "SELECT notified_at FROM items WHERE id = $id;";
                chk.Parameters.AddWithValue("$id", item.Id);
                var notifiedObj = chk.ExecuteScalar();
                var notifiedStr = notifiedObj as string;
                if (string.IsNullOrEmpty(notifiedStr) ||
                    (DateTimeOffset.TryParse(notifiedStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var notifiedTime) && notifiedTime < remTime))
                {
                    due.Add(item);
                }
            }
        }
        return due;
    }

    public void MarkReminderNotified(string id, DateTimeOffset nowUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE items SET notified_at = $now WHERE id = $id;";
        cmd.Parameters.AddWithValue("$now", nowUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void SnoozeReminder(string id, TimeSpan duration, DateTimeOffset nowUtc)
    {
        var nextTime = nowUtc.Add(duration).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE items SET reminder_at = $next, reminder = 'Snoozed 1h', notified_at = NULL, updated_at = $now WHERE id = $id;";
        cmd.Parameters.AddWithValue("$next", nextTime);
        cmd.Parameters.AddWithValue("$now", nowUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public string ExportJson()
    {
        var payload = new
        {
            version = 2,
            exportedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            items = ListAllItems()
        };
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    public int ImportJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement itemsElement;
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            itemsElement = doc.RootElement;
        }
        else if (doc.RootElement.TryGetProperty("items", out var prop) && prop.ValueKind == JsonValueKind.Array)
        {
            itemsElement = prop;
        }
        else
        {
            throw new ArgumentException("Backup JSON must contain an 'items' array.");
        }

        var list = JsonSerializer.Deserialize<List<InboxItemDto>>(itemsElement.GetRawText()) ?? new List<InboxItemDto>();
        foreach (var item in list)
        {
            UpsertItem(item);
        }
        return list.Count;
    }

    public string? GetSetting(string key)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_settings WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string value)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO app_settings (key, value) VALUES ($key, $val)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
        ";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$val", value ?? string.Empty);
        cmd.ExecuteNonQuery();
    }

    private static List<InboxItemDto> ReadItems(SqliteCommand cmd)
    {
        var list = new List<InboxItemDto>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var tagsJson = reader.IsDBNull(5) ? "[]" : reader.GetString(5);
            var metaJson = reader.IsDBNull(14) ? "{}" : reader.GetString(14);
            list.Add(new InboxItemDto
            {
                Id = reader.GetString(0),
                Type = reader.GetString(1),
                Title = reader.GetString(2),
                Content = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                Url = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                Tags = JsonSerializer.Deserialize<List<string>>(tagsJson) ?? new List<string>(),
                Starred = reader.GetInt32(6) != 0,
                Archived = reader.GetInt32(7) != 0,
                Trashed = reader.GetInt32(8) != 0,
                Completed = reader.GetInt32(9) != 0,
                Reminder = reader.IsDBNull(10) ? null : reader.GetString(10),
                ReminderAt = reader.IsDBNull(11) ? null : reader.GetString(11),
                CreatedAt = reader.GetString(12),
                UpdatedAt = reader.GetString(13),
                Metadata = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metaJson) ?? new Dictionary<string, JsonElement>()
            });
        }
        return list;
    }

    public void Dispose()
    {
        _keepAliveConn?.Dispose();
    }
}
