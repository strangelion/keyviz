using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Keyviz.Models;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class InputTelemetryService : IDisposable
    {
        private readonly record struct ActivePress(
            string AppName,
            string WindowTitle,
            DateTime TimestampUtc,
            long PressTicks,
            double? IntervalAnyMs,
            double? IntervalSameKeyMs);

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ConfigService _configService;
        private readonly string _dbPath;
        private readonly Func<(string AppName, string WindowTitle)> _foregroundResolver;
        private readonly Func<long> _clockTicksProvider;
        private readonly long _clockFrequency;
        private readonly Func<DateTime> _utcNowProvider;

        private readonly object _lock = new object();
        private readonly Dictionary<(string Device, string KeyName), ActivePress> _activePresses = new Dictionary<(string, string), ActivePress>();
        private readonly Dictionary<string, long> _lastPressByApp = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string AppName, string KeyName), long> _lastPressByAppKey = new Dictionary<(string, string), long>();
        private readonly List<InputTelemetryRecord> _records = new List<InputTelemetryRecord>();
        private readonly List<InputTelemetryRecord> _pendingWrite = new List<InputTelemetryRecord>();
        private bool _recordsLoaded;
        private int _totalStoredCount;
        private bool _flushScheduled;

        private readonly Timer _flushTimer;
        private IntPtr _cachedHwnd;
        private string _cachedApp = "Unknown";
        private string _cachedTitle = string.Empty;
        private bool _disposed;

        public string DatabasePath => _dbPath;
        public int CachedRecordCount
        {
            get
            {
                lock (_lock) return _records.Count;
            }
        }

        public InputTelemetryService(
            ConfigService configService,
            string? customDbPath = null,
            Func<(string AppName, string WindowTitle)>? foregroundResolver = null,
            Func<long>? clockTicksProvider = null,
            long? clockFrequency = null,
            Func<DateTime>? utcNowProvider = null)
        {
            _configService = configService;
            _dbPath = string.IsNullOrWhiteSpace(customDbPath)
                ? Path.Combine(
                    Path.GetDirectoryName(configService.ConfigPath) ?? AppDomain.CurrentDomain.BaseDirectory,
                    "telemetry.jsonl")
                : customDbPath;
            _foregroundResolver = foregroundResolver ?? ResolveForegroundApp;
            _clockTicksProvider = clockTicksProvider ?? Stopwatch.GetTimestamp;
            _clockFrequency = clockFrequency ?? Stopwatch.Frequency;
            _utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

            _flushTimer = new Timer(_ => FlushAndMaintain(), null, Timeout.Infinite, Timeout.Infinite);
        }

        private void ScheduleFlushLocked()
        {
            if (_disposed || _flushScheduled) return;
            _flushScheduled = true;
            try
            {
                _flushTimer.Change(3000, Timeout.Infinite);
            }
            catch { _flushScheduled = false; }
        }

        private void LoadRecordsFromDiskLocked()
        {
            _records.Clear();
            _recordsLoaded = true;
            if (!File.Exists(_dbPath))
            {
                _totalStoredCount = 0;
                return;
            }

            var intern = new Dictionary<string, string>(StringComparer.Ordinal);
            string Intern(string? s)
            {
                if (string.IsNullOrEmpty(s)) return string.Empty;
                if (intern.TryGetValue(s, out var existing)) return existing;
                if (intern.Count < 512) intern[s] = s;
                return s;
            }

            try
            {
                foreach (var line in File.ReadLines(_dbPath, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        var rec = JsonSerializer.Deserialize<InputTelemetryRecord>(line, JsonOptions);
                        if (rec != null && !string.IsNullOrEmpty(rec.KeyName))
                        {
                            rec.AppName = Intern(rec.AppName);
                            rec.Device = Intern(rec.Device);
                            rec.KeyName = Intern(rec.KeyName);
                            _records.Add(rec);
                        }
                    }
                    catch
                    {
                        // Skip corrupt or truncated lines gracefully
                    }
                }
            }
            catch (Exception ex)
            {
                DiagLog.Write($"Telemetry load failed ({_dbPath}): {ex.Message}");
            }

            _totalStoredCount = _records.Count;
        }

        private void EnsureLoadedLocked()
        {
            FlushLocked();
            if (!_recordsLoaded)
            {
                LoadRecordsFromDiskLocked();
            }
        }

        public void ReleaseReadCache()
        {
            lock (_lock)
            {
                FlushLocked();
                if (_recordsLoaded)
                {
                    _totalStoredCount = _records.Count;
                }
                _records.Clear();
                _records.TrimExcess();
                _recordsLoaded = false;
            }
        }

        public void LoadAndPrune()
        {
            lock (_lock)
            {
                LoadRecordsFromDiskLocked();
                int removed = PruneLocked();
                if (removed > 0)
                {
                    RewriteFileAtomicLocked();
                    DiagLog.Write($"Telemetry pruned {removed} expired/excess record(s)");
                }
                _totalStoredCount = _records.Count;
                // Keep zero records pinned in memory during normal background operation
                _records.Clear();
                _records.TrimExcess();
                _recordsLoaded = false;
            }
        }

        public void RecordPress(string device, string keyName)
        {
            if (string.IsNullOrWhiteSpace(keyName)) return;
            var cfg = _configService.Current.Telemetry;
            if (!IsDeviceEnabled(cfg, device)) return;

            long ticks = _clockTicksProvider();
            DateTime nowUtc = _utcNowProvider();
            var (appName, winTitle) = _foregroundResolver();
            if (string.IsNullOrWhiteSpace(appName)) appName = "Unknown";

            lock (_lock)
            {
                var key = (device, keyName);
                if (_activePresses.ContainsKey(key)) return; // ignore OS auto-repeat

                double? intervalAny = null;
                if (_lastPressByApp.TryGetValue(appName, out long prevAny))
                {
                    double ms = TicksToMs(ticks - prevAny);
                    if (ms >= 0) intervalAny = Math.Round(ms, 1);
                }

                double? intervalSame = null;
                var appKey = (appName, keyName);
                if (_lastPressByAppKey.TryGetValue(appKey, out long prevSame))
                {
                    double ms = TicksToMs(ticks - prevSame);
                    if (ms >= 0) intervalSame = Math.Round(ms, 1);
                }

                _lastPressByApp[appName] = ticks;
                _lastPressByAppKey[appKey] = ticks;
                _activePresses[key] = new ActivePress(appName, winTitle, nowUtc, ticks, intervalAny, intervalSame);
            }
        }

        public void RecordRelease(string device, string keyName)
        {
            if (string.IsNullOrWhiteSpace(keyName)) return;
            long ticks = _clockTicksProvider();

            lock (_lock)
            {
                var key = (device, keyName);
                if (!_activePresses.Remove(key, out var active)) return;

                double holdMs = Math.Round(Math.Max(0, TicksToMs(ticks - active.PressTicks)), 1);
                var rec = new InputTelemetryRecord
                {
                    TimestampUtc = active.TimestampUtc,
                    AppName = active.AppName,
                    WindowTitle = active.WindowTitle,
                    Device = device,
                    KeyName = keyName,
                    HoldMs = holdMs,
                    IntervalAnyMs = active.IntervalAnyMs,
                    IntervalSameKeyMs = active.IntervalSameKeyMs
                };

                _pendingWrite.Add(rec);
                _totalStoredCount++;
                ScheduleFlushLocked();

                if (_recordsLoaded)
                {
                    _records.Add(rec);
                    int maxCap = Math.Max(100, _configService.Current.Telemetry.MaxRecords);
                    if (_records.Count > maxCap)
                    {
                        int excess = _records.Count - maxCap;
                        _records.RemoveRange(0, excess);
                        _totalStoredCount = _records.Count;
                    }
                }
            }
        }

        public void ClearActivePresses()
        {
            lock (_lock)
            {
                _activePresses.Clear();
            }
        }

        public void CancelActivePress(string device, string keyName)
        {
            if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(keyName)) return;
            lock (_lock)
            {
                _activePresses.Remove((device, keyName));
            }
        }

        public void CancelActiveDevicePresses(string device)
        {
            if (string.IsNullOrWhiteSpace(device)) return;
            lock (_lock)
            {
                List<(string Device, string KeyName)>? toRemove = null;
                foreach (var key in _activePresses.Keys)
                {
                    if (string.Equals(key.Device, device, StringComparison.Ordinal))
                    {
                        toRemove ??= new List<(string, string)>(4);
                        toRemove.Add(key);
                    }
                }
                if (toRemove == null) return;
                for (int i = 0; i < toRemove.Count; i++)
                {
                    _activePresses.Remove(toRemove[i]);
                }
            }
        }

        public IReadOnlyList<string> GetRecordedApps()
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                return _records
                    .Select(r => r.AppName)
                    .Where(a => !string.IsNullOrWhiteSpace(a))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        public (TelemetrySummary Summary, List<InputTelemetryRecord> Recent) Query(
            string? appFilter,
            string? keyFilter,
            int maxRows = 300)
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                var matched = FilterRecordsLocked(appFilter, keyFilter);
                int count = matched.Count;

                double avgHold = 0, minHold = 0, maxHold = 0, avgInterval = 0, p95Interval = 0;
                if (count > 0)
                {
                    avgHold = Math.Round(matched.Average(r => r.HoldMs), 1);
                    minHold = Math.Round(matched.Min(r => r.HoldMs), 1);
                    maxHold = Math.Round(matched.Max(r => r.HoldMs), 1);

                    // Compute interval statistics over active-session presses (<= 10s) so idle gaps do not distort metrics
                    var intervals = matched
                        .Where(r => r.IntervalAnyMs.HasValue && r.IntervalAnyMs.Value >= 0 && r.IntervalAnyMs.Value <= 10000)
                        .Select(r => r.IntervalAnyMs!.Value)
                        .OrderBy(v => v)
                        .ToList();

                    if (intervals.Count > 0)
                    {
                        avgInterval = Math.Round(intervals.Average(), 1);
                        int p95Idx = Math.Clamp((int)Math.Ceiling(intervals.Count * 0.95) - 1, 0, intervals.Count - 1);
                        p95Interval = Math.Round(intervals[p95Idx], 1);
                    }
                }

                long fileBytes = GetFileSizeSafe();
                var recent = matched
                    .AsEnumerable()
                    .Reverse()
                    .Take(Math.Max(1, maxRows))
                    .ToList();

                var summary = new TelemetrySummary(
                    count,
                    avgHold,
                    minHold,
                    maxHold,
                    avgInterval,
                    p95Interval,
                    fileBytes,
                    _records.Count);

                return (summary, recent);
            }
        }

        public void Flush()
        {
            lock (_lock)
            {
                FlushLocked();
            }
        }

        public int PruneNow()
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                int removed = PruneLocked();
                long maxBytes = Math.Max(1, _configService.Current.Telemetry.MaxFileSizeMb) * 1024L * 1024L;
                if (removed > 0 || GetFileSizeSafe() > maxBytes)
                {
                    removed += TrimToFileSizeLocked(maxBytes);
                    RewriteFileAtomicLocked();
                }
                _totalStoredCount = _records.Count;
                return removed;
            }
        }

        public void ClearAll()
        {
            lock (_lock)
            {
                _records.Clear();
                _records.TrimExcess();
                _recordsLoaded = false;
                _totalStoredCount = 0;
                _pendingWrite.Clear();
                _activePresses.Clear();
                _lastPressByApp.Clear();
                _lastPressByAppKey.Clear();
                try
                {
                    if (File.Exists(_dbPath)) File.Delete(_dbPath);
                }
                catch (Exception ex)
                {
                    DiagLog.Write($"Telemetry clear failed ({_dbPath}): {ex.Message}");
                }
            }
        }

        public void ExportCsv(string filePath, string? appFilter, string? keyFilter)
        {
            List<InputTelemetryRecord> rows;
            lock (_lock)
            {
                EnsureLoadedLocked();
                rows = FilterRecordsLocked(appFilter, keyFilter);
            }

            var sb = new StringBuilder(rows.Count * 96 + 128);
            sb.AppendLine("Timestamp,App,WindowTitle,Device,Key,HoldMs,IntervalAnyMs,IntervalSameKeyMs");
            foreach (var r in rows)
            {
                sb.Append(r.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(',')
                  .Append(CsvEscape(r.AppName)).Append(',')
                  .Append(CsvEscape(r.WindowTitle)).Append(',')
                  .Append(CsvEscape(r.Device)).Append(',')
                  .Append(CsvEscape(r.KeyName)).Append(',')
                  .Append(r.HoldMs.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                  .Append(r.IntervalAnyMs?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(r.IntervalSameKeyMs?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty)
                  .AppendLine();
            }

            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            // UTF-8 with BOM so Excel opens Chinese app names and titles cleanly
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        private void FlushAndMaintain()
        {
            if (_disposed) return;
            lock (_lock)
            {
                _flushScheduled = false;
                FlushLocked();
                var cfg = _configService.Current.Telemetry;
                long maxBytes = Math.Max(1, cfg.MaxFileSizeMb) * 1024L * 1024L;
                bool needsPrune = _totalStoredCount > cfg.MaxRecords * 1.1 || GetFileSizeSafe() > maxBytes;
                if (needsPrune)
                {
                    bool wasLoaded = _recordsLoaded;
                    if (!wasLoaded) LoadRecordsFromDiskLocked();
                    PruneLocked();
                    TrimToFileSizeLocked(maxBytes);
                    RewriteFileAtomicLocked();
                    _totalStoredCount = _records.Count;
                    if (!wasLoaded)
                    {
                        _records.Clear();
                        _records.TrimExcess();
                        _recordsLoaded = false;
                    }
                }
            }
        }

        private void FlushLocked()
        {
            if (_pendingWrite.Count == 0) return;
            try
            {
                var dir = Path.GetDirectoryName(_dbPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var sb = new StringBuilder(_pendingWrite.Count * 128);
                foreach (var rec in _pendingWrite)
                {
                    sb.AppendLine(JsonSerializer.Serialize(rec, JsonOptions));
                }
                File.AppendAllText(_dbPath, sb.ToString(), Encoding.UTF8);
                _pendingWrite.Clear();
            }
            catch (Exception ex)
            {
                DiagLog.Write($"Telemetry flush failed ({_dbPath}): {ex.Message}");
            }
        }

        private int PruneLocked()
        {
            var cfg = _configService.Current.Telemetry;
            int before = _records.Count;

            DateTime cutoffUtc = _utcNowProvider().AddDays(-Math.Max(1, cfg.RetentionDays));
            _records.RemoveAll(r => r.TimestampUtc < cutoffUtc);

            int maxRecords = Math.Max(100, cfg.MaxRecords);
            if (_records.Count > maxRecords)
            {
                _records.RemoveRange(0, _records.Count - maxRecords);
            }

            return Math.Max(0, before - _records.Count);
        }

        private int TrimToFileSizeLocked(long maxBytes)
        {
            int removed = 0;
            // Rough conservative estimate: trim oldest 20% slices until estimated serialized size fits
            while (_records.Count > 100 && EstimateBytesLocked() > maxBytes)
            {
                int drop = Math.Max(1, _records.Count / 5);
                _records.RemoveRange(0, drop);
                removed += drop;
            }
            return removed;
        }

        private long EstimateBytesLocked()
        {
            long bytes = 0;
            foreach (var r in _records)
            {
                bytes += 110 + (r.AppName?.Length ?? 0) + (r.WindowTitle?.Length ?? 0) * 2;
            }
            return bytes;
        }

        private void RewriteFileAtomicLocked()
        {
            try
            {
                var dir = Path.GetDirectoryName(_dbPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = _dbPath + ".tmp";
                var sb = new StringBuilder(_records.Count * 128);
                foreach (var r in _records)
                {
                    sb.AppendLine(JsonSerializer.Serialize(r, JsonOptions));
                }
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                File.Move(tmp, _dbPath, overwrite: true);
            }
            catch (Exception ex)
            {
                DiagLog.Write($"Telemetry rewrite failed ({_dbPath}): {ex.Message}");
            }
        }

        private List<InputTelemetryRecord> FilterRecordsLocked(string? appFilter, string? keyFilter)
        {
            bool hasApp = !string.IsNullOrWhiteSpace(appFilter) && !string.Equals(appFilter, "__ALL__", StringComparison.Ordinal);
            bool hasKey = !string.IsNullOrWhiteSpace(keyFilter);
            string trimmedKey = hasKey ? keyFilter!.Trim() : string.Empty;

            return _records.Where(r =>
            {
                if (hasApp && !string.Equals(r.AppName, appFilter, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (hasKey && !r.KeyName.Contains(trimmedKey, StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            }).ToList();
        }

        private long GetFileSizeSafe()
        {
            try
            {
                return File.Exists(_dbPath) ? new FileInfo(_dbPath).Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        private double TicksToMs(long deltaTicks) =>
            _clockFrequency > 0 ? deltaTicks * 1000.0 / _clockFrequency : 0;

        private static bool IsDeviceEnabled(TelemetrySettings cfg, string device)
        {
            if (!cfg.Enabled) return false;
            return device switch
            {
                "Keyboard" => cfg.RecordKeyboard,
                "Mouse" => cfg.RecordMouse,
                "Gamepad" => cfg.RecordGamepad,
                _ => false
            };
        }

        private (string AppName, string WindowTitle) ResolveForegroundApp()
        {
            try
            {
                var hwnd = Win32Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return ("Desktop", string.Empty);

                if (hwnd == _cachedHwnd)
                {
                    return (_cachedApp, _cachedTitle);
                }

                Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
                string appName = "Unknown";
                if (pid != 0)
                {
                    try
                    {
                        using var proc = Process.GetProcessById((int)pid);
                        appName = proc.ProcessName;
                    }
                    catch { }
                }

                var titleBuf = new StringBuilder(160);
                int len = Win32Native.GetWindowTextW(hwnd, titleBuf, titleBuf.Capacity);
                string title = len > 0 ? titleBuf.ToString() : string.Empty;
                if (title.Length > 80) title = title[..80];

                _cachedHwnd = hwnd;
                _cachedApp = appName;
                _cachedTitle = title;
                return (appName, title);
            }
            catch
            {
                return ("Unknown", string.Empty);
            }
        }

        private static string CsvEscape(string? val)
        {
            if (string.IsNullOrEmpty(val)) return string.Empty;
            if (val.Contains(',') || val.Contains('"') || val.Contains('\n') || val.Contains('\r'))
            {
                return "\"" + val.Replace("\"", "\"\"") + "\"";
            }
            return val;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _flushTimer.Dispose();
            Flush();
        }
    }
}
