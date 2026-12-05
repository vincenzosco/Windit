using System;
using System.Collections.Generic;

namespace Windit.LogReader
{
    /// <summary>One log record parsed from a JSONL line.</summary>
    public sealed class LogRecord
    {
        public DateTime TimestampUtc { get; set; }

        /// <summary>False when the record had a missing or unparseable "ts"
        /// value: the time is unknown and must not be rendered as a real one.</summary>
        public bool TimestampKnown { get; set; }
        public string Level { get; set; }
        public string Category { get; set; }
        public string Event { get; set; }
        public string Message { get; set; }
        public string SessionId { get; set; }
        public int Sequence { get; set; }
        public Dictionary<string, object> Data { get; set; }
        public string FileName { get; set; }
        public int LineNumber { get; set; }
        public string RawLine { get; set; }

        public DateTime TimestampLocal
        {
            get { return TimestampUtc.Kind == DateTimeKind.Utc ? TimestampUtc.ToLocalTime() : TimestampUtc; }
        }

        public string TimeText
        {
            get { return TimestampKnown ? TimestampLocal.ToString("yyyy-MM-dd HH:mm:ss.fff") : "(ora sconosciuta)"; }
        }

        public int LevelRank
        {
            get
            {
                switch ((Level ?? "INFO").ToUpperInvariant())
                {
                    case "VERBOSE": return 0;
                    case "DEBUG": return 1;
                    case "INFO": return 2;
                    case "WARN": return 3;
                    case "ERROR": return 4;
                    case "CRITICAL": return 5;
                    default: return 2;
                }
            }
        }

        public string DataText
        {
            get
            {
                return Data == null || Data.Count == 0 ? "" : Windit.Json.MiniJson.Serialize(Data);
            }
        }

        /// <summary>Pretty multi-line JSON for the details pane.</summary>
        public string DetailText
        {
            get
            {
                var lines = new List<string>();
                lines.Add(TimestampKnown
                    ? "time     : " + TimeText + " (" + TimestampUtc.ToString("o") + ")"
                    : "time     : (ora sconosciuta)");
                lines.Add("level    : " + Level);
                lines.Add("category : " + Category);
                lines.Add("event    : " + Event);
                lines.Add("message  : " + Message);
                lines.Add("session  : " + SessionId + "  seq " + Sequence);
                lines.Add("file     : " + FileName + "  line " + LineNumber);
                if (Data != null && Data.Count > 0)
                {
                    lines.Add("data     :");
                    foreach (KeyValuePair<string, object> pair in Data)
                    {
                        lines.Add("  " + pair.Key + " = " + Windit.Json.MiniJson.Serialize(pair.Value));
                    }
                }
                lines.Add("");
                lines.Add("raw      : " + RawLine);
                return string.Join(Environment.NewLine, lines.ToArray());
            }
        }
    }
}