using System.Text;
using System.Text.RegularExpressions;

namespace TcheTranslate.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error
}

/// <summary>
/// Thread-safe daily rolling file logger with retention cleanup and secret redaction.
/// Writes to <c>tchetranslate-YYYY-MM-DD.log</c> inside the configured directory.
/// </summary>
public sealed partial class DailyFileLogger : IDisposable
{
    public const string FilePrefix = "tchetranslate-";
    public const string FileExtension = ".log";

    private readonly string _logDirectory;
    private readonly Func<bool> _isEnabled;
    private readonly Func<int> _getRetentionDays;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Action<Exception>? _onInternalError;
    private readonly Lock _lock = new();

    private DateOnly _lastCleanupDate;
    private bool _disposed;

    public string LogDirectory => _logDirectory;

    public DailyFileLogger(
        string logDirectory,
        Func<bool>? isEnabled = null,
        Func<int>? getRetentionDays = null,
        Func<DateTimeOffset>? clock = null,
        Action<Exception>? onInternalError = null)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            throw new ArgumentException("Log directory cannot be empty.", nameof(logDirectory));
        }

        _logDirectory = logDirectory;
        _isEnabled = isEnabled ?? (() => true);
        _getRetentionDays = getRetentionDays ?? (() => 7);
        _clock = clock ?? (() => DateTimeOffset.Now);
        _onInternalError = onInternalError;
    }

    public string GetCurrentLogFilePath() => GetLogFilePath(DateOnly.FromDateTime(_clock().DateTime));

    public string GetLogFilePath(DateOnly date) =>
        Path.Combine(_logDirectory, $"{FilePrefix}{date:yyyy-MM-dd}{FileExtension}");

    public void Debug(string category, string message) => Write(LogLevel.Debug, category, message);

    public void Info(string category, string message) => Write(LogLevel.Info, category, message);

    public void Warn(string category, string message) => Write(LogLevel.Warn, category, message);

    public void Error(string category, string message, Exception? exception = null)
    {
        var fullMessage = exception is null
            ? message
            : $"{message} | Exception: {exception.GetType().Name}: {exception.Message}";
        Write(LogLevel.Error, category, fullMessage);
    }

    public void Write(LogLevel level, string category, string message)
    {
        if (_disposed || !_isEnabled())
        {
            return;
        }

        var now = _clock();
        var today = DateOnly.FromDateTime(now.DateTime);
        var sanitizedCategory = CollapseNewlines(string.IsNullOrWhiteSpace(category) ? "General" : category);
        var sanitizedMessage = RedactSecrets(CollapseNewlines(message));
        var line = $"[{now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{level.ToString().ToUpperInvariant()}] [{sanitizedCategory}] {sanitizedMessage}{Environment.NewLine}";

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(_logDirectory);

                if (_lastCleanupDate != today)
                {
                    CleanupOldLogsLocked(today);
                    _lastCleanupDate = today;
                }

                var path = GetLogFilePath(today);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                _onInternalError?.Invoke(ex);
            }
        }
    }

    /// <summary>
    /// Removes <c>tchetranslate-YYYY-MM-DD.log</c> files older than the configured retention period.
    /// </summary>
    public int CleanupOldLogs()
    {
        var today = DateOnly.FromDateTime(_clock().DateTime);
        lock (_lock)
        {
            return CleanupOldLogsLocked(today);
        }
    }

    private int CleanupOldLogsLocked(DateOnly today)
    {
        if (!Directory.Exists(_logDirectory))
        {
            return 0;
        }

        var retentionDays = Math.Clamp(_getRetentionDays(), 1, 365);
        var cutoffDate = today.AddDays(-(retentionDays - 1));
        var deleted = 0;

        foreach (var filePath in Directory.EnumerateFiles(_logDirectory, $"{FilePrefix}*{FileExtension}"))
        {
            var fileName = Path.GetFileName(filePath);
            if (!TryParseLogDate(fileName, out var fileDate))
            {
                continue;
            }

            if (fileDate < cutoffDate)
            {
                try
                {
                    File.Delete(filePath);
                    deleted++;
                }
                catch (Exception ex)
                {
                    _onInternalError?.Invoke(ex);
                }
            }
        }

        return deleted;
    }

    public static bool TryParseLogDate(string fileName, out DateOnly date)
    {
        date = default;
        if (!fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase) ||
            !fileName.EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var datePart = fileName.AsSpan(FilePrefix.Length, fileName.Length - FilePrefix.Length - FileExtension.Length);
        return DateOnly.TryParseExact(datePart, "yyyy-MM-dd", out date);
    }

    public static string RedactSecrets(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var redacted = BearerTokenRegex().Replace(input, "Bearer [REDACTED]");
        redacted = ApiKeyPrefixRegex().Replace(redacted, "$1[REDACTED]");
        return redacted;
    }

    private static string CollapseNewlines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        return input.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }
    }

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"\b(sk-(?:proj-)?)[A-Za-z0-9_\-]{12,}", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPrefixRegex();
}
