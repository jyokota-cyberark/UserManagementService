using Microsoft.Extensions.Logging.Configuration;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Globalization;

namespace UserManagementService.Logging;

/// <summary>
/// Custom file logging provider that writes logs to files with daily rotation
/// </summary>
public class FileLoggerProvider : ILoggerProvider
{
    private readonly IDisposable? _onChangeToken;
    private FileLoggerOptions _options;
    private readonly string _logDirectory;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();

    public FileLoggerProvider(IOptionsMonitor<FileLoggerOptions> options)
    {
        _options = options.CurrentValue;
        _onChangeToken = options.OnChange(UpdateOptions);
        
        _logDirectory = Path.Combine(AppContext.BaseDirectory, _options.Path ?? "logs");
        Directory.CreateDirectory(_logDirectory);
    }

    private void UpdateOptions(FileLoggerOptions options)
    {
        _options = options;
    }

    public ILogger CreateLogger(string categoryName)
    {
        return _loggers.GetOrAdd(categoryName, name => 
            new FileLogger(name, _logDirectory, _options));
    }

    public void Dispose()
    {
        _loggers.Clear();
        _onChangeToken?.Dispose();
    }
}

public class FileLoggerOptions
{
    public string Path { get; set; } = "logs";
    public string Filename { get; set; } = "app-{Date}.log";
    public int RetentionDays { get; set; } = 30;
    public long MaxFileSizeBytes { get; set; } = 10485760; // 10MB
}

public class FileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly string _logDirectory;
    private readonly FileLoggerOptions _options;

    public FileLogger(string categoryName, string logDirectory, FileLoggerOptions options)
    {
        _categoryName = categoryName;
        _logDirectory = logDirectory;
        _options = options;
    }

    public IDisposable BeginScope<TState>(TState state) where TState : notnull
    {
        return NullScope.Instance;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel != LogLevel.None;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        try
        {
            var message = formatter(state, exception);
            var timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var logEntry = $"[{timestamp}] [{logLevel}] [{_categoryName}] {message}";

            if (exception != null)
            {
                logEntry += Environment.NewLine + exception;
            }

            WriteToFile(logEntry);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error writing to log file: {ex.Message}");
        }
    }

    private void WriteToFile(string logEntry)
    {
        var dateStr = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var filename = _options.Filename.Replace("{Date}", dateStr);
        var filePath = Path.Combine(_logDirectory, filename);

        lock (typeof(FileLogger))
        {
            try
            {
                // Check file size and rotate if needed
                if (File.Exists(filePath) && new FileInfo(filePath).Length > _options.MaxFileSizeBytes)
                {
                    var backupPath = Path.Combine(_logDirectory, 
                        $"{Path.GetFileNameWithoutExtension(filename)}-{DateTime.UtcNow:HHmmss}{Path.GetExtension(filename)}");
                    File.Move(filePath, backupPath, true);
                }

                File.AppendAllText(filePath, logEntry + Environment.NewLine);
                
                // Clean up old files
                CleanupOldFiles();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write log: {ex.Message}");
            }
        }
    }

    private void CleanupOldFiles()
    {
        try
        {
            var cutoffDate = DateTime.UtcNow.AddDays(-_options.RetentionDays);
            var files = Directory.GetFiles(_logDirectory, "*-*.log");

            foreach (var file in files)
            {
                if (File.GetCreationTimeUtc(file) < cutoffDate)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error cleaning up old logs: {ex.Message}");
        }
    }

    private class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose() { }
    }
}
