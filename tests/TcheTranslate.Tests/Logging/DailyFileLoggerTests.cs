using TcheTranslate.Core.Logging;
using Xunit;

namespace TcheTranslate.Tests.Logging;

public sealed class DailyFileLoggerTests : IDisposable
{
    private readonly string _tempDir;

    public DailyFileLoggerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tchetranslate-log-tests-{Guid.NewGuid():N}");
    }

    [Fact]
    public void Write_CreatesDailyLogFile_WithExpectedFormat()
    {
        var now = new DateTimeOffset(2026, 12, 20, 20, 45, 1, 123, TimeSpan.FromHours(-3));
        using var logger = new DailyFileLogger(_tempDir, clock: () => now);

        logger.Info("Outbound", "Translated Party message in 120ms");

        var expectedPath = Path.Combine(_tempDir, "tchetranslate-2026-12-20.log");
        Assert.True(File.Exists(expectedPath));

        var content = File.ReadAllText(expectedPath);
        Assert.Contains("[2026-12-20 20:45:01.123 -03:00]", content);
        Assert.Contains("[INFO]", content);
        Assert.Contains("[Outbound]", content);
        Assert.Contains("Translated Party message in 120ms", content);
    }

    [Fact]
    public void Write_RotatesToNewFile_WhenDateAdvances()
    {
        var now = new DateTimeOffset(2026, 12, 20, 23, 59, 50, TimeSpan.Zero);
        using var logger = new DailyFileLogger(_tempDir, clock: () => now);

        logger.Info("Plugin", "Day 1 entry");

        now = now.AddMinutes(1);
        logger.Info("Plugin", "Day 2 entry");

        var day1 = Path.Combine(_tempDir, "tchetranslate-2026-12-20.log");
        var day2 = Path.Combine(_tempDir, "tchetranslate-2026-12-21.log");

        Assert.True(File.Exists(day1));
        Assert.True(File.Exists(day2));
        Assert.Contains("Day 1 entry", File.ReadAllText(day1));
        Assert.Contains("Day 2 entry", File.ReadAllText(day2));
    }

    [Fact]
    public void Write_DoesNothing_WhenDisabled()
    {
        using var logger = new DailyFileLogger(_tempDir, isEnabled: () => false);

        logger.Info("Plugin", "Should not be written");

        Assert.False(Directory.Exists(_tempDir));
    }

    [Fact]
    public void CleanupOldLogs_RemovesExpiredLogs_AndPreservesRecentAndUnrelatedFiles()
    {
        Directory.CreateDirectory(_tempDir);

        var oldLog = Path.Combine(_tempDir, "tchetranslate-2026-12-10.log");
        var boundaryLog = Path.Combine(_tempDir, "tchetranslate-2026-12-14.log");
        var todayLog = Path.Combine(_tempDir, "tchetranslate-2026-12-20.log");
        var unrelated = Path.Combine(_tempDir, "notes.log");

        File.WriteAllText(oldLog, "old");
        File.WriteAllText(boundaryLog, "boundary");
        File.WriteAllText(todayLog, "today");
        File.WriteAllText(unrelated, "keep");

        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        using var logger = new DailyFileLogger(_tempDir, getRetentionDays: () => 7, clock: () => now);

        var deleted = logger.CleanupOldLogs();

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(oldLog));
        Assert.True(File.Exists(boundaryLog));
        Assert.True(File.Exists(todayLog));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public void RedactSecrets_MasksBearerTokensAndSkKeys()
    {
        var input = "Auth failed: Bearer eyJhbGciOiJIUzI1NiJ9.abc.def and key sk-proj-1234567890abcdef";
        var redacted = DailyFileLogger.RedactSecrets(input);

        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", redacted);
        Assert.DoesNotContain("1234567890abcdef", redacted);
        Assert.Contains("Bearer [REDACTED]", redacted);
        Assert.Contains("sk-proj-[REDACTED]", redacted);
    }

    [Fact]
    public void Write_CollapsesNewlinesAndFormatsException()
    {
        var now = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        using var logger = new DailyFileLogger(_tempDir, clock: () => now);

        logger.Error("Hook", "Line1\r\nLine2", new InvalidOperationException("Boom"));

        var lines = File.ReadAllLines(logger.GetCurrentLogFilePath());
        Assert.Single(lines);
        Assert.Contains("Line1 Line2 | Exception: InvalidOperationException: Boom", lines[0]);
    }

    [Fact]
    public async Task Write_IsThreadSafe_UnderConcurrentCalls()
    {
        const int totalMessages = 100;
        var now = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        using var logger = new DailyFileLogger(_tempDir, clock: () => now);

        var tasks = Enumerable.Range(0, totalMessages)
            .Select(i => Task.Run(() => logger.Info("Stress", $"msg-{i}")))
            .ToArray();

        await Task.WhenAll(tasks);

        var lines = File.ReadAllLines(logger.GetCurrentLogFilePath());
        Assert.Equal(totalMessages, lines.Length);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
