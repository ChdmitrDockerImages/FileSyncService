using FileSyncService.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FileSyncService.Tests;

public class FileLoggerExtensionsTests
{
    [Fact]
    public void AddFile_CreatesLogDirectory_WhenSubDirectoryDoesNotExist()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "deep", "nested", "test.log");

        using var factory = LoggerFactory.Create(b =>
        {
            b.AddFile(logPath);
        });

        Assert.True(Directory.Exists(Path.GetDirectoryName(logPath)));

        factory.Dispose();
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_WritesToFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath);
        });

        var logger = loggerFactory.CreateLogger("TestCategory");
        logger.LogInformation("Hello, {Name}!", "World");

        Assert.True(File.Exists(logPath));
        var content = File.ReadAllText(logPath);
        Assert.Contains("Hello, World!", content);
        Assert.Contains("[Information]", content);

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_WritesExceptionMessage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Error);
            b.AddFile(logPath);
        });

        var logger = loggerFactory.CreateLogger("Test");
        var ex = new InvalidOperationException("Something broke");
        logger.LogError(ex, "An error occurred");

        var content = File.ReadAllText(logPath);
        Assert.Contains("An error occurred", content);
        Assert.Contains("EX: Something broke", content);
        Assert.Contains("[Error]", content);

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_DoesNotWriteBelowInformation()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath);
        });

        var logger = loggerFactory.CreateLogger("Test");
        logger.LogDebug("Debug message");
        logger.LogTrace("Trace message");

        if (File.Exists(logPath))
        {
            var content = File.ReadAllText(logPath);
            Assert.DoesNotContain("Debug message", content);
            Assert.DoesNotContain("Trace message", content);
        }

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_MultipleWrites_AppendsToFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath);
        });

        var logger = loggerFactory.CreateLogger("Test");
        for (int i = 0; i < 5; i++)
            logger.LogInformation("Line {I}", i);

        var lines = File.ReadAllLines(logPath);
        Assert.Equal(5, lines.Length);
        Assert.Contains("Line 0", lines[0]);
        Assert.Contains("Line 4", lines[4]);

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_Rotation_CreatesRotatedFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath, maxSizeMb: 1, maxFiles: 3);
        });

        var logger = loggerFactory.CreateLogger("Test");

        // Pre-fill the file to exactly 1 MB so that the next write triggers rotation
        var oneMb = new string('x', 1024 * 1024);
        File.WriteAllText(logPath, oneMb);
        // Flush to disk
        GC.Collect();
        GC.WaitForPendingFinalizers();

        // Now write — RotateIfNeeded should detect size >= maxBytes and rotate
        logger.LogInformation("After rotation");

        Assert.True(File.Exists(logPath + ".1"), "Rotation should have created test.log.1");
        var newContent = File.ReadAllText(logPath);
        Assert.Contains("After rotation", newContent);

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_Rotation_ShiftsExistingFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath, maxSizeMb: 1, maxFiles: 3);
        });

        var logger = loggerFactory.CreateLogger("Test");

        // Pre-create existing files
        File.WriteAllText(logPath, new string('a', 1024 * 1024));
        File.WriteAllText(logPath + ".1", "content-1");
        File.WriteAllText(logPath + ".2", "content-2");

        // Trigger rotation
        logger.LogInformation("new line");

        // .1 should now contain the old main file
        Assert.Equal(new string('a', 1024 * 1024), File.ReadAllText(logPath + ".1"));
        // .2 should now contain old .1
        Assert.Equal("content-1", File.ReadAllText(logPath + ".2"));

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_Rotation_DeletesOldestFileAtLimit()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFile(logPath, maxSizeMb: 1, maxFiles: 2);
        });

        var logger = loggerFactory.CreateLogger("Test");

        // Pre-create: main + .1 + .2 (at limit)
        File.WriteAllText(logPath, new string('a', 1024 * 1024));
        File.WriteAllText(logPath + ".1", "file-1");
        File.WriteAllText(logPath + ".2", "file-2");

        // Trigger rotation
        logger.LogInformation("new");

        // .2 should now contain old .1 = "file-1" (file-2 was deleted as oldest)
        Assert.Equal("file-1", File.ReadAllText(logPath + ".2"));

        Directory.Delete(dir, true);
    }

    [Fact]
    public void Logger_IsEnabled_ReturnsTrueForInformationAndAbove()
    {
        var dir = Path.Combine(Path.GetTempPath(), "filesync-test-" + Guid.NewGuid().ToString("N"));
        var logPath = Path.Combine(dir, "test.log");

        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.AddFile(logPath);
        });

        var logger = loggerFactory.CreateLogger("Test");
        Assert.True(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Warning));
        Assert.True(logger.IsEnabled(LogLevel.Error));
        Assert.False(logger.IsEnabled(LogLevel.Debug));
        Assert.False(logger.IsEnabled(LogLevel.Trace));

        Directory.Delete(dir, true);
    }
}
