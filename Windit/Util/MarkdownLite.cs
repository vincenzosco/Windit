using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Windit.Util
{
    /// <summary>
    /// Very small markdown/HTML-to-plain-text converter for post bodies and
    /// comments. Windows Phone 8.1 Silverlight has no rich markdown renderer,
    /// so the app shows readable text and keeps the links as "text (url)".
    /// </summary>
    public static class MarkdownLite
    {
        // only strip well-formed tags (letter right after "<" or "</") so
        // plain-text comparisons like "1 < 2 and 3 > 0" keep their text
        private static readonly Regex HtmlTag = new Regex("</?[a-zA-Z][^>]*>");
        private static readonly Regex MarkdownLink = new Regex(@"\[([^\]]+)\]\(([^)\s]+)\)");
        private static readonly Regex MarkdownImage = new Regex(@"!\[([^\]]*)\]\(([^)\s]+)\)");
        private static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");
        private static readonly Regex Italic = new Regex(@"(^|[\s(])\*([^*\n]+)\*");
        private static readonly Regex Strike = new Regex(@"~~(.+?)~~");
        private static readonly Regex Code = new Regex("`([^`\n]+)`");

        public static string ToPlainText(string markdown)
        {
            if (string.IsNullOrEmpty(markdown))
            {
                return "";
            }
            string s = markdown;

            // HTML first: windit selftext can contain inline HTML
            s = s.Replace("<br/>", "\n").Replace("<br />", "\n").Replace("<br>", "\n");
            s = s.Replace("</p>", "\n\n").Replace("<p>", "");
            // note: &lt;/&gt; must NOT be decoded here — entities are decoded by
            // TextUtil.HtmlDecode only AFTER the tag stripping below, so escaped
            // markup typed as literal text (e.g. "&lt;b&gt;") is shown instead of
            // being unescaped into a tag and then deleted by the stripper
            s = Regex.Replace(s, @"<a\s[^>]*href\s*=\s*[""']?([^""'\s>]+)[""']?[^>]*>(.*?)</a>", "$2 ($1)", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<blockquote[^>]*>", "> ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</blockquote>", "\n", RegexOptions.IgnoreCase);
            s = HtmlTag.Replace(s, "");
            s = TextUtil.HtmlDecode(s);

            // markdown images and links
            s = MarkdownImage.Replace(s, delegate(Match m)
            {
                return "[image] (" + m.Groups[2].Value + ")";
            });
            s = MarkdownLink.Replace(s, delegate(Match m)
            {
                string text = m.Groups[1].Value.Trim();
                string url = m.Groups[2].Value.Trim();
                return text + " (" + url + ")";
            });

            // emphasis markers -> plain text
            s = Bold.Replace(s, "$1");
            s = Italic.Replace(s, "$1$2");
            s = Strike.Replace(s, "$1");
            s = Code.Replace(s, "$1");

            // headings and list markers stay visible but simplified
            s = Regex.Replace(s, @"^\s{0,3}#{1,6}\s*", "", RegexOptions.Multiline);
            s = Regex.Replace(s, @"^\s{0,3}[-*+]\s+", "• ", RegexOptions.Multiline);
            s = Regex.Replace(s, @"^\s{0,3}\d+\.\s+", "• ", RegexOptions.Multiline);

            // normalize whitespace
            s = Regex.Replace(s, "[ \t]+\n", "\n");
            s = Regex.Replace(s, "\n{3,}", "\n\n");
            return s.Trim();
        }

        /// <summary>Extracts http(s) links from already-converted plain text.</summary>
        public static string[] ExtractLinks(string plainText)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return new string[0];
            }
            var list = new System.Collections.Generic.List<string>();
            foreach (Match m in Regex.Matches(plainText, @"https?://[^\s()<>]+"))
            {
                if (!list.Contains(m.Value))
                {
                    list.Add(m.Value);
                }
            }
            return list.ToArray();
        }

        /// <summary>Trims a long body for preview rows.</summary>
        public static string Preview(string plainText, int maxChars)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return "";
            }
            string s = plainText.Replace("\n", " ").Trim();
            if (s.Length <= maxChars)
            {
                return s;
            }
            return s.Substring(0, maxChars - 1) + "…";
        }
    }
}