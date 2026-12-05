using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Windit.Json;

namespace Windit.LogReader
{
    /// <summary>
    /// Reads the JSONL log files written by the phone app (isolated storage
    /// logs/ folder, copied to the PC with ISETool). Tolerant parser: malformed
    /// lines are kept as raw records instead of being dropped.
    /// </summary>
    public static class LogParser
    {
        public static List<LogRecord> ParseFile(string path)
        {
            var records = new List<LogRecord>();
            string name = Path.GetFileName(path);
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception)
            {
                return records;
            }
            for (int i = 0; i < lines.Length; i++)
            {
                LogRecord record = ParseLine(lines[i], name, i + 1);
                if (record != null)
                {
                    records.Add(record);
                }
            }
            return records;
        }

        public static LogRecord ParseLine(string line, string fileName, int lineNumber)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }
            object parsed = MiniJson.Parse(line);
            var record = new LogRecord();
            record.FileName = fileName;
            record.LineNumber = lineNumber;
            record.RawLine = line.Length > 500 ? line.Substring(0, 500) + "…" : line;

            if (parsed == null)
            {
                record.TimestampUtc = DateTime.UtcNow;
                record.Level = "INFO";
                record.Category = "raw";
                record.Event = "unparsed";
                record.Message = line.Length > 200 ? line.Substring(0, 200) + "…" : line;
                return record;
            }

            string ts = J.Str(parsed, "ts", null);
            record.TimestampUtc = ParseTimestamp(ts);
            record.Level = (J.Str(parsed, "lvl", "INFO")).ToUpperInvariant();
            record.Category = J.Str(parsed, "cat", "");
            record.Event = J.Str(parsed, "ev", "");
            record.Message = J.Str(parsed, "msg", "");
            record.SessionId = J.Str(parsed, "sid", "");
            record.Sequence = J.Int(parsed, "seq", 0);
            record.Data = J.Obj(J.Get(parsed, "data"));
            return record;
        }

        private static DateTime ParseTimestamp(string ts)
        {
            if (string.IsNullOrEmpty(ts))
            {
                return DateTime.UtcNow;
            }
            DateTime parsed;
            if (DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc) : parsed;
            }
            return DateTime.UtcNow;
        }

        /// <summary>Every *.jsonl / *.log under a folder (recursively).</summary>
        public static List<string> FindLogFiles(string folder)
        {
            var files = new List<string>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return files;
            }
            try
            {
                foreach (string path in Directory.GetFiles(folder, "*.jsonl", SearchOption.AllDirectories))
                {
                    files.Add(path);
                }
                foreach (string path in Directory.GetFiles(folder, "*.log", SearchOption.AllDirectories))
                {
                    files.Add(path);
                }
            }
            catch (Exception)
            {
            }
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }
    }
}