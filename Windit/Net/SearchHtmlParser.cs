using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Windit.Models;
using Windit.Util;

namespace Windit.Net
{
    /// <summary>Parses the server-rendered Reddit search results used when
    /// the JSON search endpoints are blocked by the web application firewall.</summary>
    public static class SearchHtmlParser
    {
        private static readonly Regex AnchorPattern = new Regex(
            "<a\\b[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static bool IsUnavailablePage(string html)
        {
            return string.IsNullOrEmpty(html) || IsChallengeOrBlock(html);
        }

        /// <summary>Recognizes Reddit WAF challenge and hard-block responses.</summary>
        public static bool IsChallengeOrBlock(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return false;
            }
            return html.IndexOf("js_challenge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   html.IndexOf("jsc_token", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   html.IndexOf("whoa there, pardner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   html.IndexOf("blocked by network security", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   html.IndexOf("<title>Welcome to Reddit</title>", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string Attribute(string tag, string name)
        {
            Match match = Regex.Match(tag,
                "\\b" + Regex.Escape(name) + "\\s*=\\s*(['\"])(.*?)\\1",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success ? TextUtil.HtmlDecode(match.Groups[2].Value) : null;
        }

        private static string PathFromHref(string href)
        {
            if (string.IsNullOrEmpty(href))
            {
                return "";
            }
            try
            {
                Uri absolute;
                if (Uri.TryCreate(href, UriKind.Absolute, out absolute))
                {
                    return absolute.PathAndQuery;
                }
                return Uri.UnescapeDataString(href);
            }
            catch (UriFormatException)
            {
                return href;
            }
        }

        public static ListingPage<Post> ParsePosts(string html)
        {
            var page = new ListingPage<Post>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (IsUnavailablePage(html))
            {
                page.IsAvailable = false;
                return page;
            }

            foreach (Match anchor in AnchorPattern.Matches(html))
            {
                string tag = anchor.Value.Substring(0, anchor.Value.IndexOf('>') + 1);
                if (!string.Equals(Attribute(tag, "data-testid"), "post-title", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string href = Attribute(tag, "href");
                Match link = Regex.Match(PathFromHref(href),
                    "^/r/([^/?#]+)/comments/([A-Za-z0-9]+)/", RegexOptions.IgnoreCase);
                if (!link.Success || !seen.Add(link.Groups[2].Value))
                {
                    continue;
                }

                string title = Attribute(tag, "aria-label");
                if (string.IsNullOrEmpty(title))
                {
                    title = Regex.Replace(anchor.Groups[1].Value, "<[^>]+>", " ");
                    title = TextUtil.HtmlDecode(title).Trim();
                }
                var post = new Post();
                post.Id = link.Groups[2].Value;
                post.FullName = "t3_" + post.Id;
                post.Subwindit = link.Groups[1].Value;
                post.Title = title;
                post.Permalink = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? href
                    : "https://www.reddit.com" + href;
                post.IsWebSource = true;
                page.Items.Add(post);
            }

            string nextHref = null;
            foreach (Match anchor in AnchorPattern.Matches(html))
            {
                string tag = anchor.Value.Substring(0, anchor.Value.IndexOf('>') + 1);
                string href = Attribute(tag, "href");
                if (string.Equals(Attribute(tag, "rel"), "next", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Attribute(tag, "aria-label"), "Next", StringComparison.OrdinalIgnoreCase))
                {
                    nextHref = href;
                    break;
                }
                if (nextHref == null && !string.IsNullOrEmpty(href) &&
                    href.IndexOf("after=", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    nextHref = href;
                }
            }
            if (!string.IsNullOrEmpty(nextHref))
            {
                Match after = Regex.Match(nextHref, "(?:\\?|&)after=([^&#]+)", RegexOptions.IgnoreCase);
                if (after.Success)
                {
                    page.After = PathFromHref(after.Groups[1].Value);
                }
            }
            return page;
        }

        public static ListingPage<Subwindit> ParseCommunities(string html)
        {
            var page = new ListingPage<Subwindit>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (IsUnavailablePage(html))
            {
                page.IsAvailable = false;
                return page;
            }
            foreach (Match anchor in AnchorPattern.Matches(html))
            {
                string tag = anchor.Value.Substring(0, anchor.Value.IndexOf('>') + 1);
                string href = PathFromHref(Attribute(tag, "href"));
                Match link = Regex.Match(href, "^/r/([^/?#]+)/?(?:[?#].*)?$", RegexOptions.IgnoreCase);
                if (link.Success && seen.Add(link.Groups[1].Value))
                {
                    page.Items.Add(new Subwindit { Name = link.Groups[1].Value });
                }
            }
            return page;
        }

        public static ListingPage<UserProfile> ParseUsers(string html)
        {
            var page = new ListingPage<UserProfile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (IsUnavailablePage(html))
            {
                page.IsAvailable = false;
                return page;
            }
            foreach (Match anchor in AnchorPattern.Matches(html))
            {
                string tag = anchor.Value.Substring(0, anchor.Value.IndexOf('>') + 1);
                string href = PathFromHref(Attribute(tag, "href"));
                Match link = Regex.Match(href, "^/(?:user|u)/([A-Za-z0-9_-]+)/?(?:[?#].*)?$", RegexOptions.IgnoreCase);
                if (link.Success && seen.Add(link.Groups[1].Value))
                {
                    page.Items.Add(new UserProfile { Name = link.Groups[1].Value });
                }
            }
            return page;
        }
    }
}
