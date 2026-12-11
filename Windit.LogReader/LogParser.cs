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
        /// <summary>Parses one log file. "rootFolder" is the scanned folder used
        /// to build the file identity (path relative to it, so same-named files in
        /// different subfolders stay distinct); unreadable files are reported
        /// through "warnings" instead of looking like an empty log.</summary>
        public static List<LogRecord> ParseFile(string path, string rootFolder, List<string> warnings)
        {
            var records = new List<LogRecord>();
            string name = MakeRelativeName(path, rootFolder);
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception)
            {
                if (warnings != null)
                {
                    warnings.Add(path);
                }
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
            // A missing or unparseable "ts" is kept as "time unknown" instead of
            // being replaced with a fabricated wall-clock time.
            DateTime? parsedTs = ParseTimestamp(ts);
            record.TimestampUtc = parsedTs ?? DateTime.MinValue;
            record.TimestampKnown = parsedTs.HasValue;
            record.Level = (J.Str(parsed, "lvl", "INFO")).ToUpperInvariant();
            record.Category = J.Str(parsed, "cat", "");
            record.Event = J.Str(parsed, "ev", "");
            record.Message = J.Str(parsed, "msg", "");
            record.SessionId = J.Str(parsed, "sid", "");
            record.Sequence = J.Int(parsed, "seq", 0);
            record.Data = J.Obj(J.Get(parsed, "data"));
            return record;
        }

        /// <summary>Parses the JSONL "ts" value; returns null when it is missing
        /// or unparseable so the record can be marked as "time unknown".</summary>
        private static DateTime? ParseTimestamp(string ts)
        {
            if (string.IsNullOrEmpty(ts))
            {
                return null;
            }
            DateTime parsed;
            if (DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc) : parsed;
            }
            return null;
        }

        /// <summary>Every *.jsonl / *.log under a folder (recursively). Unreadable
        /// subfolders are skipped one by one and reported through "warnings" so a
        /// single locked folder cannot hide the whole log set.</summary>
        public static List<string> FindLogFiles(string folder, List<string> warnings)
        {
            var files = new List<string>();
            if (string.IsNullOrEmpty(folder))
            {
                return files;
            }
            if (!Directory.Exists(folder))
            {
                if (warnings != null)
                {
                    warnings.Add(folder);
                }
                return files;
            }
            CollectLogFiles(folder, files, warnings);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        private static void CollectLogFiles(string dir, List<string> files, List<string> warnings)
        {
            try
            {
                foreach (string path in Directory.GetFiles(dir, "*.jsonl"))
                {
                    files.Add(path);
                }
                foreach (string path in Directory.GetFiles(dir, "*.log"))
                {
                    files.Add(path);
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    CollectLogFiles(sub, files, warnings);
                }
            }
            catch (Exception)
            {
                // Locked or ACL-denied folder: skip this subtree and keep
                // scanning the other branches instead of aborting the search.
                if (warnings != null)
                {
                    warnings.Add(dir);
                }
            }
        }

        /// <summary>Path of a log file relative to the scanned root folder, so
        /// same-named files in different subfolders keep distinct identities.
        /// Falls back to the given path when it is not under the root.</summary>
        private static string MakeRelativeName(string path, string rootFolder)
        {
            try
            {
                if (!string.IsNullOrEmpty(rootFolder))
                {
                    string root = Path.GetFullPath(rootFolder);
                    if (!root.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    {
                        root += Path.DirectorySeparatorChar;
                    }
                    string full = Path.GetFullPath(path);
                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        return full.Substring(root.Length);
                    }
                }
            }
            catch (Exception)
            {
                // fall back to the original path below
            }
            return path;
        }
    }
}