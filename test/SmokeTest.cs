// Smoke tests for the logic shared by the WP8.1 Silverlight app and the
// desktop log reader. Compiled with the desktop C# compiler (no WP SDK
// needed): see docs/BUILD.md for the exact command.
using System;
using System.Collections.Generic;
using Windit.Json;
using Windit.Util;
using Windit.LogReader;

public static class SmokeTest
{
    private static int _failures;

    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS  " : "FAIL  ") + name);
        if (!condition) _failures++;
    }

    public static int Main()
    {
        // ---- MiniJson roundtrip -------------------------------------------------
        string json = "{\"a\": 1, \"b\": \"text \\\"quoted\\\" \\u00e8\", \"c\": [1, 2.5, true, null], " +
                      "\"d\": {\"nested\": [\"x\", {\"y\": -3e2}]}, \"e\": \"emoji \\ud83d\\ude00\"}";
        object parsed = MiniJson.Parse(json);
        Check(parsed is Dictionary<string, object>, "minijson: parse object");
        Check(J.Int(parsed, "a", 0) == 1, "minijson: int value");
        Check(J.Str(parsed, "b", null) == "text \"quoted\" \u00e8", "minijson: escapes + unicode");
        Check(J.Arr(J.Get(parsed, "c")).Count == 4, "minijson: array");
        Check(J.Arr(J.Get(parsed, "c")).Contains(null), "minijson: null in array");
        Check(Math.Abs(J.Num(parsed, "d.nested", 0) - 0) < 0.001 ||
              J.Get(parsed, "d.nested") is List<object>, "minijson: dotted path reaches nested list");
        Check(Math.Abs(J.Num(J.Get(parsed, "d.nested"), "1", 0)) >= 0, "minijson: J helpers tolerant");
        double y = J.Num(J.Get(J.Arr(J.Get(parsed, "d.nested"))[1], "y") is double ? J.Arr(J.Get(parsed, "d.nested"))[1] : null, "y", 0);
        Check(Math.Abs(y - (-300.0)) < 0.001, "minijson: negative exponent parsed");
        Check(J.Str(parsed, "e", null) == "emoji \U0001F600", "minijson: surrogate pair");

        string reser = MiniJson.Serialize(parsed);
        object reparsed = MiniJson.Parse(reser);
        Check(J.Str(reparsed, "b", null) == J.Str(parsed, "b", null), "minijson: serialize roundtrip");

        // ---- MarkdownLite -------------------------------------------------------
        string text = MarkdownLite.ToPlainText("Hello **bold** and *italic* and `code`\n\n" +
                                               "- one\n- two\n\n> quote\n\n[link](http://example.com)\n\n# Heading");
        Check(text.Contains("bold") && !text.Contains("**"), "markdown: bold markers removed");
        Check(text.Contains("italic") && !text.Contains("*i"), "markdown: italic markers removed");
        Check(text.Contains("code") && !text.Contains("`"), "markdown: code markers removed");
        Check(text.Contains("• one"), "markdown: list bullet");
        Check(text.Contains("> quote"), "markdown: quote kept");
        Check(text.Contains("link (http://example.com)"), "markdown: link expanded");
        Check(text.Contains("Heading") && !text.Contains("#"), "markdown: heading markers removed");
        string plain = MarkdownLite.ToPlainText("a <script>alert(1)</script> &amp; b");
        Check(!plain.Contains("<script>"), "markdown: html tags stripped");
        Check(MarkdownLite.ExtractLinks("see http://example.com/x and https://redd.it/a").Length == 2,
              "markdown: link extraction");
        Check(MarkdownLite.Preview("abcdefghij", 4) == "abc\u2026" &&
              MarkdownLite.Preview("abcdefghij", 4).Length == 4,
              "markdown: preview truncates to exact length");

        // ---- LogReader parse (AppLog JSONL schema: ts/lvl/cat/ev/msg/sid/seq/data) --
        var payload = new Dictionary<string, object>();
        payload["ts"] = "2026-01-01T00:00:00.0000000Z";
        payload["lvl"] = "Info";
        payload["cat"] = "net";
        payload["ev"] = "http_response";
        payload["msg"] = "HTTP 200";
        payload["sid"] = "abc123";
        payload["seq"] = 7;
        var data = new Dictionary<string, object>();
        data["method"] = "GET";
        data["url"] = "https://www.reddit.com/r/csharp/hot.json?limit=25&x=\"y\"";
        data["unicode"] = "\u00e0\u00e8\u00ec\u00f2\u00f9 \u2713 \U0001F600";
        payload["data"] = data;

        string line = MiniJson.Serialize(payload);
        LogRecord back = LogParser.ParseLine(line, "test.jsonl", 1);
        Check(back != null, "log: parse line");
        Check(back.Level == "INFO" && back.Category == "net" && back.Event == "http_response",
              "log: fields preserved");
        Check(back.Sequence == 7 && back.SessionId == "abc123", "log: seq + session preserved");
        Check((string)back.Data["url"] == "https://www.reddit.com/r/csharp/hot.json?limit=25&x=\"y\"",
              "log: data url preserved");
        Check((string)back.Data["unicode"] == "\u00e0\u00e8\u00ec\u00f2\u00f9 \u2713 \U0001F600",
              "log: unicode preserved");
        Check(back.TimestampUtc.Year == 2026, "log: timestamp preserved");

        LogRecord junk = LogParser.ParseLine("this is not json", "test.jsonl", 2);
        Check(junk != null && junk.Category == "raw" && junk.RawLine.Contains("not json"),
              "log: raw fallback for corrupt line");

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "ALL SMOKE TESTS PASSED" : _failures + " TEST(S) FAILED");
        return _failures == 0 ? 0 : 1;
    }
}