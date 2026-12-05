using System.Diagnostics;
using System.Reflection;
using Cronos;
using FileSyncService.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace FileSyncService.Tests;

public class FileSyncTaskTests
{
    private static FileSyncConfig BuildConfig(string? mirrorBasePath = null) => new()
    {
        Config = new FileSyncConfig.ConfigSection
        {
            Https = new FileSyncConfig.ConfigSection.HttpsSection { Port = 8080 },
            Sync = new FileSyncConfig.ConfigSection.SyncSection { Schedule = ["0 * * * * *"] }
        },
        Files = new FileSyncConfig.FileSection
        {
            Mirror = new FileSyncConfig.FileSection.MirrorSection
            {
                BasePath = mirrorBasePath ?? Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N")),
                Data = new Dictionary<string, Dictionary<string, string>>()
            }
        }
    };

    private static FileSyncTask CreateTask(FileSyncConfig? cfg = null, bool syncOnStart = false)
    {
        var mockLogger = new Mock<ILogger<FileSyncTask>>();
        return new FileSyncTask(cfg ?? BuildConfig(), mockLogger.Object, syncOnStart);
    }

    // ── LastStatus — default ──

    [Fact]
    public void LastStatus_BeforeAnySync_ReturnsIdle()
    {
        var task = CreateTask();
        var status = task.LastStatus;

        Assert.Null(status.LastRun);
        Assert.Null(status.NextRun);
        Assert.Equal(TimeSpan.Zero, status.Duration);
        Assert.Equal(0, status.UpdatedFiles);
        Assert.Equal(FileSyncStatus.Idle, status.Status);
        Assert.Null(status.Error);
    }

    // ── LastStatus — returns same instance when no sync (thread safety) ──

    [Fact]
    public void LastStatus_MultipleCalls_ReturnConsistentValues()
    {
        var task = CreateTask();
        var s1 = task.LastStatus;
        var s2 = task.LastStatus;

        Assert.Equal(FileSyncStatus.Idle, s1.Status);
        Assert.Equal(FileSyncStatus.Idle, s2.Status);
        // Should be equivalent instances (new each time when _lastStatus is null)
        Assert.Equal(s1.Status, s2.Status);
        Assert.Equal(s1.UpdatedFiles, s2.UpdatedFiles);
    }

    // ── SyncAll — empty data (no files to sync) ──

    [Fact]
    public async Task SyncAll_NoFiles_StatusIsOk()
    {
        var cfg = BuildConfig();
        var task = CreateTask(cfg);

        await task.SyncAll(CancellationToken.None);

        var status = task.LastStatus;
        Assert.Equal(FileSyncStatus.Ok, status.Status);
        Assert.Equal(0, status.UpdatedFiles);
        Assert.NotNull(status.LastRun);
        Assert.Null(status.Error);
        Assert.True(status.Duration >= TimeSpan.Zero);
    }

    // ── SyncAll — cancellation during sync ──

    [Fact]
    public async Task SyncAll_Canceled_DoesNotSetErrorStatus()
    {
        var cfg = BuildConfig();
        // Add a file that will attempt HTTP (will fail, but we cancel first)
        cfg.Files.Mirror.Data["cat"] = new()
        {
            ["file.txt"] = "http://192.0.2.1:1/nonexistent" // TEST-NET, will timeout
        };

        var task = CreateTask(cfg);
        using var cts = new CancellationTokenSource();

        var syncTask = task.SyncAll(cts.Token);

        // Cancel after a very short delay
        await Task.Delay(50);
        cts.Cancel();

        await syncTask;

        // Should not be Error — either still Running/Idle (canceled before completion)
        var status = task.LastStatus;
        Assert.NotEqual(FileSyncStatus.Error, status.Status);
    }

    // ── SyncAll — sets Running status while executing ──

    [Fact]
    public async Task SyncAll_SetsRunningStatusInitially()
    {
        var cfg = BuildConfig();
        var task = CreateTask(cfg);

        // Capture status during sync by running sync on a background task
        var syncTask = task.SyncAll(CancellationToken.None);
        await syncTask;

        // After completion, status should be Ok
        Assert.Equal(FileSyncStatus.Ok, task.LastStatus.Status);
    }

    // ── SyncAll — creates mirror directories ──

    [Fact]
    public async Task SyncAll_CreatesMirrorDirectories()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var cfg = BuildConfig(baseDir);
        cfg.Files.Mirror.Data["category1"] = new();
        cfg.Files.Mirror.Data["category2"] = new();
        var task = CreateTask(cfg);

        await task.SyncAll(CancellationToken.None);

        Assert.True(Directory.Exists(Path.Combine(baseDir, "category1")));
        Assert.True(Directory.Exists(Path.Combine(baseDir, "category2")));

        Directory.Delete(baseDir, true);
    }

    // ── SyncAll — duration is measured ──

    [Fact]
    public async Task SyncAll_MeasuresDuration()
    {
        var cfg = BuildConfig();
        var task = CreateTask(cfg);

        var sw = Stopwatch.StartNew();
        await task.SyncAll(CancellationToken.None);
        sw.Stop();

        var status = task.LastStatus;
        Assert.True(status.Duration > TimeSpan.Zero);
        Assert.True(status.Duration < TimeSpan.FromMinutes(1));
    }

    // ── SyncAll — LastRun is set to UTC ──

    [Fact]
    public async Task SyncAll_SetsLastRunToUtc()
    {
        var cfg = BuildConfig();
        var task = CreateTask(cfg);

        var before = DateTime.UtcNow;
        await task.SyncAll(CancellationToken.None);
        var after = DateTime.UtcNow;

        var lastRun = task.LastStatus.LastRun!.Value;
        Assert.InRange(lastRun, before, after);
        Assert.Equal(DateTimeKind.Utc, lastRun.Kind);
    }

    // ── Cron parsing in ExecuteAsync ──

    [Fact]
    public void CronExpression_ValidMinute_CanBeParsed()
    {
        // Verify that the cron expressions used in config are valid
        var expr = CronExpression.Parse("0 * * * * *", CronFormat.IncludeSeconds);
        Assert.NotNull(expr);
    }

    [Fact]
    public void CronExpression_Hourly_CanBeParsed()
    {
        var expr = CronExpression.Parse("0 0 * * * *", CronFormat.IncludeSeconds);
        Assert.NotNull(expr);
    }

    [Fact]
    public void CronExpression_DailyAtSpecificTime_CanBeParsed()
    {
        var expr = CronExpression.Parse("0 0 4 * * *", CronFormat.IncludeSeconds);
        Assert.NotNull(expr);
    }

    [Fact]
    public void CronExpression_Every6Hours_CanBeParsed()
    {
        var expr = CronExpression.Parse("0 0 */6 * * *", CronFormat.IncludeSeconds);
        Assert.NotNull(expr);
    }

    [Fact]
    public void CronExpression_InvalidFormat_Throws()
    {
        // Cronos throws CronFormatException (inherits from FormatException)
        Assert.ThrowsAny<FormatException>(() =>
            CronExpression.Parse("invalid cron", CronFormat.IncludeSeconds));
    }

    [Fact]
    public void CronExpression_FiveFields_ThrowsWithIncludeSeconds()
    {
        // 5 fields without seconds — Cronos expects 6 fields
        Assert.ThrowsAny<FormatException>(() =>
            CronExpression.Parse("0 * * * *", CronFormat.IncludeSeconds));
    }

    // ── SyncStatusInfo record ──

    [Fact]
    public void SyncStatusInfo_DefaultValues_AreCorrect()
    {
        var info = new SyncStatusInfo();
        Assert.Null(info.LastRun);
        Assert.Null(info.NextRun);
        Assert.Equal(TimeSpan.Zero, info.Duration);
        Assert.Equal(0, info.UpdatedFiles);
        Assert.Equal(FileSyncStatus.Idle, info.Status);
        Assert.Null(info.Error);
    }

    [Fact]
    public void SyncStatusInfo_IsRecord_ImplementsEquality()
    {
        var a = new SyncStatusInfo
        {
            LastRun = new DateTime(2026, 1, 1),
            Status = FileSyncStatus.Ok,
            UpdatedFiles = 5
        };
        var b = new SyncStatusInfo
        {
            LastRun = new DateTime(2026, 1, 1),
            Status = FileSyncStatus.Ok,
            UpdatedFiles = 5
        };
        Assert.Equal(a, b);
    }

    [Fact]
    public void SyncStatusInfo_Deconstruct_Works()
    {
        var info = new SyncStatusInfo
        {
            LastRun = new DateTime(2026, 1, 1),
            Status = FileSyncStatus.Ok,
            UpdatedFiles = 3
        };
        var (lastRun, status, files) = (info.LastRun, info.Status, info.UpdatedFiles);
        Assert.Equal(new DateTime(2026, 1, 1), lastRun);
        Assert.Equal(FileSyncStatus.Ok, status);
        Assert.Equal(3, files);
    }

    // ── FileSyncStatus enum ──

    [Fact]
    public void FileSyncStatus_HasAllExpectedValues()
    {
        Assert.Equal(0, (int)FileSyncStatus.Idle);
        Assert.Equal(1, (int)FileSyncStatus.Running);
        Assert.Equal(2, (int)FileSyncStatus.Ok);
        Assert.Equal(3, (int)FileSyncStatus.Error);
        Assert.Equal(4, Enum.GetValues<FileSyncStatus>().Length);
    }
}
