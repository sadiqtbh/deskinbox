using DeskInbox.Core;
using Xunit;

namespace DeskInbox.Tests;

public sealed class RepositoryAndReminderTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;
    private readonly InboxRepository _repo;

    public RepositoryAndReminderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "DeskInboxTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "test.db");
        _repo = new InboxRepository(_dbPath);
    }

    public void Dispose()
    {
        _repo.Dispose();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore file lock during cleanup
        }
    }

    [Fact]
    public void FirstRunSeeding_OnlyRunsOnce_EvenWhenDatabaseCleared()
    {
        _repo.EnsureSeededOnFirstRun();
        var initial = _repo.ListAllItems();
        Assert.Equal(10, initial.Count);

        // Delete all items and verify EnsureSeededOnFirstRun does NOT re-seed
        foreach (var item in initial)
        {
            _repo.DeleteItem(item.Id);
        }
        Assert.Empty(_repo.ListAllItems());

        _repo.EnsureSeededOnFirstRun();
        Assert.Empty(_repo.ListAllItems());
    }

    [Fact]
    public void Upsert_SearchFts5_Delete_And_EmptyTrash_WorkCorrectly()
    {
        using var memRepo = new InboxRepository(":memory:");

        var item = new InboxItemDto
        {
            Id = "test-fts-1",
            Type = "note",
            Title = "Quantum Cryptography Architecture",
            Content = "Lattice-based key exchange notes for Q4",
            Url = "https://www.deskinbox.online",
            Tags = new List<string> { "Security", "#crypto" },
            Starred = true,
            CreatedAt = "2026-05-01T10:00:00Z"
        };

        memRepo.UpsertItem(item);
        var loaded = memRepo.GetItemById("test-fts-1");
        Assert.NotNull(loaded);
        Assert.Contains("#security", loaded!.Tags);
        Assert.Contains("#crypto", loaded.Tags);
        Assert.True(loaded.Starred);

        var ftsResults = memRepo.SearchFts("Lattice");
        Assert.Single(ftsResults);
        Assert.Equal("test-fts-1", ftsResults[0].Id);

        var emptySearch = memRepo.SearchFts("   ");
        Assert.Single(emptySearch);

        // Update item to trashed
        loaded.Title = "Updated Quantum Notes";
        loaded.Trashed = true;
        memRepo.UpsertItem(loaded);

        var updated = memRepo.GetItemById("test-fts-1");
        Assert.Equal("Updated Quantum Notes", updated!.Title);
        Assert.True(updated.Trashed);

        int removedCount = memRepo.EmptyTrash();
        Assert.Equal(1, removedCount);
        Assert.Null(memRepo.GetItemById("test-fts-1"));
    }

    [Fact]
    public void ComputeReminder_DueCheck_And_Snooze_WorkAccurately()
    {
        var wednesdayUtc = new DateTimeOffset(2026, 4, 15, 12, 0, 0, TimeSpan.Zero);

        var later = InboxRepository.ComputeReminder("later", wednesdayUtc);
        Assert.NotNull(later);
        Assert.Equal("Later Today", later.Value.Label);
        Assert.Equal(wednesdayUtc.AddHours(3), DateTimeOffset.Parse(later.Value.ReminderAtIso));

        var tomorrow = InboxRepository.ComputeReminder("tomorrow", wednesdayUtc);
        Assert.NotNull(tomorrow);
        Assert.Equal("Tomorrow 9:00 AM", tomorrow.Value.Label);

        var monday = InboxRepository.ComputeReminder("monday", wednesdayUtc);
        Assert.NotNull(monday);
        Assert.Equal("Mon 9:00 AM", monday.Value.Label);
        Assert.Equal(DayOfWeek.Monday, DateTimeOffset.Parse(monday.Value.ReminderAtIso).DayOfWeek);

        Assert.Null(InboxRepository.ComputeReminder("invalid-preset", wednesdayUtc));
        Assert.Null(InboxRepository.ComputeReminder("", wednesdayUtc));

        // Schedule due item
        var dueTime = wednesdayUtc.AddMinutes(-5).ToString("yyyy-MM-ddTHH:mm:ssZ");
        _repo.UpsertItem(new InboxItemDto
        {
            Id = "due-1",
            Type = "note",
            Title = "Call dentist",
            Reminder = "Later Today",
            ReminderAt = dueTime
        });

        var dueList = _repo.GetDueReminders(wednesdayUtc);
        Assert.Contains(dueList, x => x.Id == "due-1");

        _repo.MarkReminderNotified("due-1", wednesdayUtc);
        Assert.DoesNotContain(_repo.GetDueReminders(wednesdayUtc), x => x.Id == "due-1");

        _repo.SnoozeReminder("due-1", TimeSpan.FromHours(1), wednesdayUtc);
        var snoozed = _repo.GetItemById("due-1");
        Assert.NotNull(snoozed);
        Assert.Equal("Snoozed 1h", snoozed!.Reminder);
        Assert.Contains(_repo.GetDueReminders(wednesdayUtc.AddHours(2)), x => x.Id == "due-1");
    }

    [Fact]
    public void Settings_Export_And_ImportJson_RoundTripCleanly()
    {
        _repo.SetSetting("theme", "light");
        _repo.SetSetting("closeToTray", "0");
        _repo.SetSetting("hotkey", "Ctrl+Alt+S");

        Assert.Equal("light", _repo.GetSetting("theme"));
        Assert.Equal("0", _repo.GetSetting("closeToTray"));
        Assert.Equal("Ctrl+Alt+S", _repo.GetSetting("hotkey"));
        Assert.Null(_repo.GetSetting("nonexistent_key"));

        _repo.EnsureSeededOnFirstRun();
        string json = _repo.ExportJson();
        Assert.False(string.IsNullOrWhiteSpace(json));

        using var targetRepo = new InboxRepository(":memory:");
        int importedCount = targetRepo.ImportJson(json);
        Assert.Equal(10, importedCount);
        Assert.Equal(10, targetRepo.ListAllItems().Count);
    }

    [Fact]
    public void InputValidation_And_HotkeyParsing_EnforceSecurityBoundaries()
    {
        Assert.Equal("https://www.deskinbox.online/privacy", InboxRepository.ValidateHttpUrl("https://www.deskinbox.online/privacy"));
        Assert.Throws<ArgumentException>(() => InboxRepository.ValidateHttpUrl("javascript:alert(1)"));
        Assert.Throws<ArgumentException>(() => InboxRepository.ValidateHttpUrl("file:///C:/Windows/win.ini"));
        Assert.Throws<ArgumentException>(() => InboxRepository.ValidateHttpUrl(""));

        string sampleFile = Path.Combine(_tempDir, "sample.txt");
        File.WriteAllText(sampleFile, "hello world");
        Assert.Equal(Path.GetFullPath(sampleFile), InboxRepository.ValidateExistingPath(sampleFile));
        Assert.Throws<FileNotFoundException>(() => InboxRepository.ValidateExistingPath(Path.Combine(_tempDir, "missing.txt")));
        Assert.Throws<ArgumentException>(() => InboxRepository.ValidateExistingPath(""));

        Assert.Equal("#work-item", InboxRepository.NormalizeTag("  Work Item!! "));
        Assert.Null(InboxRepository.NormalizeTag("   "));
        Assert.Null(InboxRepository.NormalizeTag("#"));

        var (mods, vk) = PlatformServices.ParseHotkey("Ctrl+Shift+Space");
        Assert.Equal(0x0002u | 0x0004u, mods);
        Assert.Equal(0x20u, vk);

        var (mods2, vk2) = PlatformServices.ParseHotkey("Ctrl+Alt+D");
        Assert.Equal(0x0002u | 0x0001u, mods2);
        Assert.Equal((uint)'D', vk2);
    }
}
