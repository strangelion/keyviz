using System;

namespace Keyviz.Models
{
    public sealed class InputTelemetryRecord
    {
        public DateTime TimestampUtc { get; set; }
        public string AppName { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public string Device { get; set; } = string.Empty; // "Keyboard" | "Mouse" | "Gamepad"
        public string KeyName { get; set; } = string.Empty;
        public double HoldMs { get; set; }
        public double? IntervalAnyMs { get; set; }
        public double? IntervalSameKeyMs { get; set; }
    }

    public sealed record TelemetrySummary(
        int Count,
        double AvgHoldMs,
        double MinHoldMs,
        double MaxHoldMs,
        double AvgIntervalMs,
        double P95IntervalMs,
        long FileBytes,
        int TotalStoredCount);
}
