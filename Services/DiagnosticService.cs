using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Centralized diagnostic logging service.
    /// Thread-safe, with file rotation, structured logging, and export capability.
    /// Does not record credentials, tokens, or sensitive payloads.
    /// </summary>
    public sealed class DiagnosticService : IDisposable
    {
        private readonly string _logDirectory;
        private readonly string _logFilePrefix;
        private readonly long _maxFileSizeBytes;
        private readonly int _maxFileCount;
        private readonly ConcurrentQueue<LogEntry> _pendingEntries = new();
        private readonly System.Threading.Timer _flushTimer;
        private readonly System.Threading.Timer _rotationTimer;
        private readonly object _fileLock = new();
        private StreamWriter? _currentWriter;
        private string _currentLogFile = "";
        private long _currentFileSize;
        private int _currentFileIndex = 0;
        private bool _disposed;
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented = false,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

        // Performance counters
        private long _totalEntriesLogged;
        private long _totalBytesWritten;
        private long _entriesDropped;

        /// <summary>
        /// Event raised when a log entry is written (for UI binding).
        /// </summary>
        public event EventHandler<LogEntry>? EntryLogged;

        /// <summary>
        /// Creates a new diagnostic service.
        /// </summary>
        /// <param name="logDirectory">Directory for log files (defaults to %TEMP%\NetworkSimulator)</param>
        /// <param name="logFilePrefix">Prefix for log files</param>
        /// <param name="maxFileSizeMB">Maximum size per log file in MB</param>
        /// <param name="maxFileCount">Maximum number of rotated log files to keep</param>
        public DiagnosticService(
            string? logDirectory = null,
            string logFilePrefix = "NetworkSimulator",
            int maxFileSizeMB = 10,
            int maxFileCount = 10)
        {
            _logDirectory = logDirectory ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NetworkConditionSimulator", "Logs");

            _logFilePrefix = logFilePrefix;
            _maxFileSizeBytes = maxFileSizeMB * 1024L * 1024L;
            _maxFileCount = Math.Max(1, maxFileCount);

            Directory.CreateDirectory(_logDirectory);

            // Initialize first log file
            RotateLogFile();

            // Flush timer - write pending entries every 500ms
            _flushTimer = new System.Threading.Timer(FlushPendingEntries, null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));

            // Rotation check timer - every 30 seconds
            _rotationTimer = new System.Threading.Timer(CheckRotation, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

            // Log application start
            Log(LogLevel.Critical, "Application", "DiagnosticService initialized", new
            {
                LogDirectory = _logDirectory,
                MaxFileSizeMB = maxFileSizeMB,
                MaxFileCount = maxFileCount,
                OSVersion = Environment.OSVersion.ToString(),
                ProcessId = Process.GetCurrentProcess().Id,
                IsAdmin = IsRunningAsAdmin(),
                FrameworkVersion = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
            });
        }

        /// <summary>
        /// Logs a diagnostic entry.
        /// </summary>
        public void Log(LogLevel level, string source, string message, object? details = null, Exception? exception = null)
        {
            if (_disposed) return;

            var entry = new LogEntry
            {
                Timestamp = DateTime.UtcNow,
                Level = level,
                Source = SanitizeSource(source),
                Message = SanitizeMessage(message),
                Details = SanitizeDetails(details),
                Exception = exception != null ? SanitizeException(exception) : null,
                ThreadId = Thread.CurrentThread.ManagedThreadId,
                ProcessId = Process.GetCurrentProcess().Id
            };

            _pendingEntries.Enqueue(entry);
            Interlocked.Increment(ref _totalEntriesLogged);

            // Raise event for UI (fire and forget)
            try { EntryLogged?.Invoke(this, entry); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"EntryLogged event error: {ex.Message}"); }
        }

        /// <summary>
        /// Logs an informational message.
        /// </summary>
        public void Info(string source, string message, object? details = null) => Log(LogLevel.Info, source, message, details);

        /// <summary>
        /// Logs a warning message.
        /// </summary>
        public void Warning(string source, string message, object? details = null, Exception? exception = null) => Log(LogLevel.Warning, source, message, details, exception);

        /// <summary>
        /// Logs an error message.
        /// </summary>
        public void Error(string source, string message, object? details = null, Exception? exception = null) => Log(LogLevel.Error, source, message, details, exception);

        /// <summary>
        /// Logs a critical message.
        /// </summary>
        public void Critical(string source, string message, object? details = null, Exception? exception = null) => Log(LogLevel.Critical, source, message, details, exception);

        /// <summary>
        /// Exports logs to a file in the specified format.
        /// </summary>
        public async Task<ExportResult> ExportAsync(string exportPath, ExportFormat format = ExportFormat.Json, DateTime? since = null)
        {
            var result = new ExportResult { ExportPath = exportPath, Format = format };

            try
            {
                var entries = await CollectLogEntriesAsync(since);
                result.EntryCount = entries.Count;

                switch (format)
                {
                    case ExportFormat.Json:
                        await ExportJsonAsync(exportPath, entries);
                        break;
                    case ExportFormat.Csv:
                        await ExportCsvAsync(exportPath, entries);
                        break;
                    case ExportFormat.Text:
                        await ExportTextAsync(exportPath, entries);
                        break;
                }

                result.Success = true;
                Log(LogLevel.Info, "DiagnosticService", $"Exported {entries.Count} entries to {exportPath}");
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
                Log(LogLevel.Error, "DiagnosticService", $"Export failed: {ex.Message}", exception: ex);
            }

            return result;
        }

        /// <summary>
        /// Gets current resource usage statistics.
        /// </summary>
        public DiagnosticStats GetStats()
        {
            var process = Process.GetCurrentProcess();
            return new DiagnosticStats
            {
                TotalEntriesLogged = _totalEntriesLogged,
                TotalBytesWritten = _totalBytesWritten,
                EntriesDropped = _entriesDropped,
                PendingEntries = _pendingEntries.Count,
                CurrentLogFile = _currentLogFile,
                CurrentFileSizeBytes = _currentFileSize,
                WorkingSetMB = process.WorkingSet64 / 1024.0 / 1024.0,
                PrivateMemoryMB = process.PrivateMemorySize64 / 1024.0 / 1024.0,
                ThreadCount = process.Threads.Count,
                HandleCount = process.HandleCount,
                Uptime = DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()
            };
        }

        /// <summary>
        /// Forces immediate flush of pending entries.
        /// </summary>
        public void Flush()
        {
            FlushPendingEntries(null);
        }

        private void FlushPendingEntries(object? state)
        {
            if (_disposed || _pendingEntries.IsEmpty) return;

            var entries = new List<LogEntry>();
            while (_pendingEntries.TryDequeue(out var entry) && entries.Count < 1000)
            {
                entries.Add(entry);
            }

            if (entries.Count == 0) return;

            lock (_fileLock)
            {
                try
                {
                    EnsureWriter();

                    foreach (var entry in entries)
                    {
                        var json = JsonSerializer.Serialize(entry, _jsonOptions);
                        _currentWriter!.WriteLine(json);
                        _currentFileSize += Encoding.UTF8.GetByteCount(json) + 1; // +1 for newline
                    }

                    _currentWriter!.Flush();
                    Interlocked.Add(ref _totalBytesWritten, _currentFileSize);
                }
                catch (Exception ex)
                {
                    // Can't log here - would cause recursion
                    Interlocked.Add(ref _entriesDropped, entries.Count);
                    System.Diagnostics.Debug.WriteLine($"DiagnosticService flush failed: {ex.Message}");
                }
            }
        }

        private void CheckRotation(object? state)
        {
            if (_disposed) return;

            lock (_fileLock)
            {
                if (_currentFileSize >= _maxFileSizeBytes)
                {
                    RotateLogFile();
                }
            }
        }

        private void RotateLogFile()
        {
            try
            {
                _currentWriter?.Dispose();
                _currentWriter = null;

                // Find next available index
                _currentFileIndex = 0;
                while (_currentFileIndex < _maxFileCount)
                {
                    var testPath = GetLogFilePath(_currentFileIndex);
                    if (!File.Exists(testPath) || new FileInfo(testPath).Length == 0)
                        break;
                    _currentFileIndex++;
                }

                // If we've reached max, overwrite oldest
                if (_currentFileIndex >= _maxFileCount)
                {
                    _currentFileIndex = 0;
                    var oldestPath = GetLogFilePath(_currentFileIndex);
                    try { File.Delete(oldestPath); } catch { }
                }

                _currentLogFile = GetLogFilePath(_currentFileIndex);
                _currentWriter = new StreamWriter(_currentLogFile, false, Encoding.UTF8) { AutoFlush = false };
                _currentFileSize = 0;

                // Write header
                var header = new
                {
                    Type = "LogSessionHeader",
                    StartTime = DateTime.UtcNow,
                    ProcessId = Process.GetCurrentProcess().Id,
                    OSVersion = Environment.OSVersion.ToString()
                };
                _currentWriter.WriteLine(JsonSerializer.Serialize(header, _jsonOptions));
                _currentWriter.Flush();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Log rotation failed: {ex.Message}");
            }
        }

        private string GetLogFilePath(int index)
        {
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd");
            return Path.Combine(_logDirectory, $"{_logFilePrefix}_{timestamp}_{index:D3}.log");
        }

        private void EnsureWriter()
        {
            if (_currentWriter == null)
            {
                RotateLogFile();
            }
        }

        private async Task<List<LogEntry>> CollectLogEntriesAsync(DateTime? since)
        {
            var entries = new List<LogEntry>();
            var cutoff = since ?? DateTime.MinValue;

            // Read all log files
            var files = Directory.GetFiles(_logDirectory, $"{_logFilePrefix}_*.log")
                .OrderBy(f => f)
                .ToArray();

            foreach (var file in files)
            {
                try
                {
                    using var reader = new StreamReader(file, Encoding.UTF8);
                    string? line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;

                        try
                        {
                            var entry = JsonSerializer.Deserialize<LogEntry>(line);
                            if (entry != null && entry.Timestamp >= cutoff)
                            {
                                entries.Add(entry);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Skipping malformed log line: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Skipping unreadable log file: {ex.Message}");
                }
            }

            // Also include pending entries
            foreach (var entry in _pendingEntries)
            {
                if (entry.Timestamp >= cutoff)
                    entries.Add(entry);
            }

            return entries.OrderBy(e => e.Timestamp).ToList();
        }

        private async Task ExportJsonAsync(string path, List<LogEntry> entries)
        {
            await using var writer = new StreamWriter(path, false, Encoding.UTF8);
            writer.WriteLine("[");
            for (int i = 0; i < entries.Count; i++)
            {
                var json = JsonSerializer.Serialize(entries[i], _jsonOptions);
                writer.Write(json);
                if (i < entries.Count - 1) writer.Write(",");
                writer.WriteLine();
            }
            writer.WriteLine("]");
        }

        private async Task ExportCsvAsync(string path, List<LogEntry> entries)
        {
            await using var writer = new StreamWriter(path, false, Encoding.UTF8);
            writer.WriteLine("Timestamp,Level,Source,Message,Details,Exception,ThreadId,ProcessId");

            foreach (var entry in entries)
            {
                var detailsStr = entry.Details?.ToString() ?? "";
                var details = detailsStr.Replace("\"", "\"\"");
                var exception = entry.Exception?.Replace("\"", "\"\"") ?? "";
                var message = entry.Message.Replace("\"", "\"\"");

                writer.WriteLine($"\"{entry.Timestamp:o}\",\"{entry.Level}\",\"{entry.Source}\",\"{message}\",\"{details}\",\"{exception}\",{entry.ThreadId},{entry.ProcessId}");
            }
        }

        private async Task ExportTextAsync(string path, List<LogEntry> entries)
        {
            await using var writer = new StreamWriter(path, false, Encoding.UTF8);

            foreach (var entry in entries)
            {
                var sb = new StringBuilder();
                sb.Append($"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff}] [{entry.Level}] [{entry.Source}] {entry.Message}");

                var detailsStr = entry.Details?.ToString();
                if (!string.IsNullOrEmpty(detailsStr))
                    sb.Append($" | Details: {detailsStr}");

                if (!string.IsNullOrEmpty(entry.Exception))
                    sb.Append($" | Exception: {entry.Exception}");

                writer.WriteLine(sb.ToString());
            }
        }

        private string SanitizeSource(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return "Unknown";
            // Remove potential injection characters
            return source.Replace("\n", " ").Replace("\r", " ").Trim();
        }

        private string SanitizeMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "";
            // Truncate extremely long messages
            return message.Length > 10000 ? message.Substring(0, 10000) + "... [truncated]" : message;
        }

        private object? SanitizeDetails(object? details)
        {
            if (details == null) return null;

            // If it's a string, check for sensitive content
            if (details is string str)
            {
                return SanitizeString(str);
            }

            // For objects, serialize and sanitize
            try
            {
                var json = JsonSerializer.Serialize(details, _jsonOptions);
                return SanitizeString(json);
            }
            catch
            {
                return "[unserializable]";
            }
        }

        private string SanitizeString(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // Redact common sensitive patterns
            var redacted = input;

            // Redact potential passwords, tokens, keys
            var sensitivePatterns = new[]
            {
                @"password[""'\s]*[:=][""'\s]*[^""'\s]+",
                @"token[""'\s]*[:=][""'\s]*[^""'\s]+",
                @"key[""'\s]*[:=][""'\s]*[^""'\s]+",
                @"secret[""'\s]*[:=][""'\s]*[^""'\s]+",
                @"authorization[""'\s]*[:=][""'\s]*[^""'\s]+",
                @"bearer[""'\s]*[^""'\s]+"
            };

            foreach (var pattern in sensitivePatterns)
            {
                redacted = System.Text.RegularExpressions.Regex.Replace(
                    redacted, pattern, m => m.Value.Substring(0, Math.Min(m.Value.Length, 20)) + "[REDACTED]",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }

            return redacted;
        }

        private string SanitizeException(Exception ex)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{ex.GetType().Name}: {ex.Message}");

            if (ex.StackTrace != null)
            {
                // Only include top frames to avoid huge logs
                var frames = ex.StackTrace.Split('\n').Take(10);
                foreach (var frame in frames)
                {
                    sb.AppendLine("   " + frame.Trim());
                }
            }

            if (ex.InnerException != null)
            {
                sb.AppendLine("  ---> Inner: " + SanitizeException(ex.InnerException));
            }

            return sb.ToString();
        }

        private static bool IsRunningAsAdmin()
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _flushTimer?.Dispose();
            _rotationTimer?.Dispose();

            // Final flush
            FlushPendingEntries(null);

            lock (_fileLock)
            {
                _currentWriter?.Dispose();
                _currentWriter = null;
            }

            Log(LogLevel.Critical, "Application", "DiagnosticService disposed", new
            {
                TotalEntriesLogged = _totalEntriesLogged,
                TotalBytesWritten = _totalBytesWritten,
                EntriesDropped = _entriesDropped
            });
        }
    }

    /// <summary>
    /// Log severity levels.
    /// </summary>
    public enum LogLevel
    {
        Info,
        Warning,
        Error,
        Critical
    }

    /// <summary>
    /// Structured log entry.
    /// </summary>
    public sealed class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public LogLevel Level { get; set; }
        public string Source { get; set; } = "";
        public string Message { get; set; } = "";
        public object? Details { get; set; }
        public string? Exception { get; set; }
        public int ThreadId { get; set; }
        public int ProcessId { get; set; }
    }

    /// <summary>
    /// Export format options.
    /// </summary>
    public enum ExportFormat
    {
        Json,
        Csv,
        Text
    }

    /// <summary>
    /// Export operation result.
    /// </summary>
    public sealed class ExportResult
    {
        public string ExportPath { get; set; } = "";
        public ExportFormat Format { get; set; }
        public bool Success { get; set; }
        public int EntryCount { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>
    /// Diagnostic service statistics.
    /// </summary>
    public sealed class DiagnosticStats
    {
        public long TotalEntriesLogged { get; set; }
        public long TotalBytesWritten { get; set; }
        public long EntriesDropped { get; set; }
        public int PendingEntries { get; set; }
        public string CurrentLogFile { get; set; } = "";
        public long CurrentFileSizeBytes { get; set; }
        public double WorkingSetMB { get; set; }
        public double PrivateMemoryMB { get; set; }
        public int ThreadCount { get; set; }
        public int HandleCount { get; set; }
        public TimeSpan Uptime { get; set; }
    }
}