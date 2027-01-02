using System;
using System.Collections.Generic;
using System.Text;

namespace BallKick.SimCore.Observability
{
    public enum LogLevel : byte
    {
        Trace = 0,
        Debug = 1,
        Info = 2,
        Warn = 3,
        Error = 4
    }

    public readonly struct StructuredLogEntry
    {
        public string Level { get; }
        public string EventName { get; }
        public long TimestampUnixMs { get; }
        public string JsonLine { get; }

        public StructuredLogEntry(string level, string eventName, long timestampUnixMs, string jsonLine)
        {
            Level = level;
            EventName = eventName;
            TimestampUnixMs = timestampUnixMs;
            JsonLine = jsonLine;
        }
    }

    /// <summary>
    /// JSON-compatible buffered client logger aligned with @digitalcanopy/logging.
    /// Automatically redacts PII, auth secrets, and raw health record keys, and
    /// suppresses all emitted entries when OptOut is enabled. Zero UnityEngine imports.
    /// </summary>
    public sealed class StructuredClientLogger
    {
        private static readonly HashSet<string> RedactedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "email",
            "user_email",
            "phone",
            "address",
            "name",
            "full_name",
            "raw_steps",
            "health_record",
            "health_data",
            "heart_rate",
            "gps",
            "lat",
            "lng",
            "latitude",
            "longitude",
            "token",
            "access_token",
            "refresh_token",
            "authorization",
            "password",
            "secret"
        };

        private readonly Queue<StructuredLogEntry> _buffer = new Queue<StructuredLogEntry>();
        private readonly int _maxBuffered;

        public string ServiceName { get; }
        public LogLevel MinimumLevel { get; set; }
        public bool OptOut { get; set; }
        public int BufferedCount => _buffer.Count;
        public int DroppedCount { get; private set; }

        public StructuredClientLogger(
            string serviceName = "ball-kick-client",
            LogLevel minimumLevel = LogLevel.Info,
            int maxBuffered = 256,
            bool optOut = false)
        {
            ServiceName = string.IsNullOrWhiteSpace(serviceName) ? "ball-kick-client" : serviceName;
            MinimumLevel = minimumLevel;
            _maxBuffered = maxBuffered > 0 ? maxBuffered : 256;
            OptOut = optOut;
        }

        public bool Info(string eventName, IDictionary<string, object?>? fields = null, long timestampUnixMs = 0) =>
            Log(LogLevel.Info, eventName, fields, timestampUnixMs);

        public bool Warn(string eventName, IDictionary<string, object?>? fields = null, long timestampUnixMs = 0) =>
            Log(LogLevel.Warn, eventName, fields, timestampUnixMs);

        public bool Error(string eventName, IDictionary<string, object?>? fields = null, long timestampUnixMs = 0) =>
            Log(LogLevel.Error, eventName, fields, timestampUnixMs);

        public bool Log(
            LogLevel level,
            string eventName,
            IDictionary<string, object?>? fields = null,
            long timestampUnixMs = 0)
        {
            if (OptOut || level < MinimumLevel || string.IsNullOrWhiteSpace(eventName))
            {
                return false;
            }

            string levelText = level.ToString().ToLowerInvariant();
            long ts = timestampUnixMs > 0
                ? timestampUnixMs
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            string json = BuildJsonLine(levelText, eventName, ts, fields);
            while (_buffer.Count >= _maxBuffered)
            {
                _buffer.Dequeue();
                DroppedCount++;
            }
            _buffer.Enqueue(new StructuredLogEntry(levelText, eventName, ts, json));
            return true;
        }

        public IReadOnlyList<StructuredLogEntry> Flush()
        {
            if (_buffer.Count == 0)
            {
                return Array.Empty<StructuredLogEntry>();
            }
            var items = new StructuredLogEntry[_buffer.Count];
            int idx = 0;
            while (_buffer.Count > 0)
            {
                items[idx++] = _buffer.Dequeue();
            }
            return items;
        }

        public static bool IsSensitiveKey(string key) => RedactedKeys.Contains(key);

        private string BuildJsonLine(
            string levelText,
            string eventName,
            long ts,
            IDictionary<string, object?>? fields)
        {
            var sb = new StringBuilder(160);
            sb.Append("{\"service\":\"");
            AppendEscaped(sb, ServiceName);
            sb.Append("\",\"level\":\"");
            AppendEscaped(sb, levelText);
            sb.Append("\",\"event\":\"");
            AppendEscaped(sb, eventName);
            sb.Append("\",\"ts\":");
            sb.Append(ts);

            if (fields != null)
            {
                foreach (var kv in fields)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                    sb.Append(",\"");
                    AppendEscaped(sb, kv.Key);
                    sb.Append("\":");

                    if (IsSensitiveKey(kv.Key))
                    {
                        sb.Append("\"[REDACTED]\"");
                    }
                    else
                    {
                        AppendJsonValue(sb, kv.Value);
                    }
                }
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendJsonValue(StringBuilder sb, object? value)
        {
            if (value == null)
            {
                sb.Append("null");
            }
            else if (value is bool b)
            {
                sb.Append(b ? "true" : "false");
            }
            else if (value is int i)
            {
                sb.Append(i);
            }
            else if (value is long l)
            {
                sb.Append(l);
            }
            else if (value is float f)
            {
                if (float.IsNaN(f) || float.IsInfinity(f)) sb.Append("null");
                else sb.Append(f.ToString("G", System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (value is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(d.ToString("G", System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append('"');
                AppendEscaped(sb, value.ToString() ?? string.Empty);
                sb.Append('"');
            }
        }

        private static void AppendEscaped(StringBuilder sb, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
        }
    }
}
