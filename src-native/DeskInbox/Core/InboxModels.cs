using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskInbox.Core;

public sealed class InboxItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "note";

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = new();

    [JsonPropertyName("starred")]
    public bool Starred { get; set; }

    [JsonPropertyName("archived")]
    public bool Archived { get; set; }

    [JsonPropertyName("trashed")]
    public bool Trashed { get; set; }

    [JsonPropertyName("completed")]
    public bool Completed { get; set; }

    [JsonPropertyName("reminder")]
    public string? Reminder { get; set; }

    [JsonPropertyName("reminderAt")]
    public string? ReminderAt { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonPropertyName("metadata")]
    public Dictionary<string, JsonElement> Metadata { get; set; } = new();
}

public sealed class AppSettingsDto
{
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "system";

    [JsonPropertyName("closeToTray")]
    public bool CloseToTray { get; set; } = true;

    [JsonPropertyName("startWithWindows")]
    public bool StartWithWindows { get; set; }

    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = "Ctrl+Shift+Space";

    [JsonPropertyName("keepFileCopy")]
    public bool KeepFileCopy { get; set; }

    [JsonPropertyName("autoSaveOnPaste")]
    public bool AutoSaveOnPaste { get; set; } = true;

    [JsonPropertyName("dataFolder")]
    public string DataFolder { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("reducedMotion")]
    public bool ReducedMotion { get; set; }
}
