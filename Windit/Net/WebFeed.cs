using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windit.Logging;
using Windit.Models;

namespace Windit.Net
{
    /// <summary>
    /// Feed reader for reddit's mobile web (shreddit) partial endpoints, used
    /// as the guest browsing source: the classic JSON API is WAF-blocked for
    /// anonymous clients (403 since 2026) while the web app's own feed
    /// endpoints keep working inside a guest web session (WebSession).
    ///
    /// Posts arrive as &lt;shreddit-post ...&gt; elements with structured
    /// attributes (id, post-title, author, score, comment-count, permalink,
    /// content-href, created-timestamp...); paging comes back as a
    /// "load-after" faceplate-partial whose src carries the after cursor.
    /// </summary>
    public static class WebFeed
    {
        private const string PartialAccept = "text/vnd.reddit.partial+html";
        private const string HtmlAccept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";

        public sealed class WebFeedResult
        {
            public List<Post> Posts = new List<Post>();
            public string After;
        }

        /// <summary>Full post detail: the post (with self text) plus its
        /// comment tree, as extracted from the server-rendered page.</summary>
        public sealed class WebPostDetail
        {
            public Post Post;
            public List<Comment> Comments = new List<Comment>();
        }

        /// <summary>Guest home feed (reddit's popular feed).</summary>
        public static Task<TaskResult> GetPopularAsync(string after)
        {
            string url = "https://www.reddit.com/svc/shreddit/feeds/popular-feed";
            if (!string.IsNullOrEmpty(after))
            {
                url += "?after=" + Uri.EscapeDataString(after);
            }
            return FetchAsync(url, PartialAccept);
        }

        /// <summary>Community feed: first page is the subreddit page itself,
        /// later pages come from the community-more-posts partial.</summary>
        public static Task<TaskResult> GetCommunityAsync(string subwindit, string after)
        {
            // strip at most one "r/" prefix (Strip is prefix-exact): TrimStart('r', '/')
            // would strip an arbitrary run of leading 'r' and '/' and corrupt bare
            // names that start with 'r' (e.g. "rust" -> "ust")
            string name = Strip((subwindit ?? string.Empty).Trim(), "r/");
            if (name.Length == 0)
            {
                return Task.FromResult(TaskResult.Fail("no subwindit"));
            }
            string url;
            if (string.IsNullOrEmpty(after))
            {
                url = "https://www.reddit.com/r/" + Uri.EscapeDataString(name) + "/";
                return FetchAsync(url, HtmlAccept);
            }
            url = "https://www.reddit.com/svc/shreddit/community-more-posts/best/?after=" +
                  Uri.EscapeDataString(after) + "&name=" + Uri.EscapeDataString(name);
            return FetchAsync(url, PartialAccept);
        }

        /// <summary>Small result wrapper so callers can await uniformly.</summary>
        public sealed class TaskResult
        {
            public WebFeedResult Result;
            public string Error;

            public static TaskResult Ok(WebFeedResult r)
            {
                return new TaskResult { Result = r };
            }

            public static TaskResult Fail(string error)
            {
                return new TaskResult { Error = error };
            }
        }

        private static async Task<TaskResult> FetchAsync(string url, string accept)
        {
            try
            {
                string html = await WebSession.GetAsync(url, accept);
                if (string.IsNullOrEmpty(html))
                {
                    AppLog.W("net", "web_feed_failed", "empty response for " + url);
                    return TaskResult.Fail("empty");
                }
                var result = new WebFeedResult();
                result.Posts = ParsePosts(html);
                result.After = ParseAfter(html);
                AppLog.I("net", "web_feed", result.Posts.Count + " posts, after=" +
                          (result.After == null ? "<end>" : "set") + " for " + url);
                return TaskResult.Ok(result);
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "web_feed", ex);
                return TaskResult.Fail(ex.Message);
            }
        }

        /// <summary>Fetches the post page and extracts the post body and the
        /// full comment tree. The server-rendered page includes both when the
        /// request carries a desktop browser identity (WebSession).</summary>
        public static async Task<WebPostDetail> GetPostDetailAsync(string permalink)
        {
            try
            {
                string url = Windit.Util.TextUtil.AbsoluteRedditUrl(permalink);
                string html = await WebSession.GetAsync(url, HtmlAccept);
                if (string.IsNullOrEmpty(html))
                {
                    // Full page navigations are challenged more aggressively than
                    // the partial endpoint the shreddit client uses for its own
                    // in-app navigation; the fragment it returns still carries
                    // the post and comment tree components.
                    AppLog.D("net", "web_post_partial_retry", "full page blocked, trying partial endpoint");
                    html = await WebSession.GetAsync(url, PartialAccept);
                }
                if (string.IsNullOrEmpty(html))
                {
                    return null;
                }
                var detail = new WebPostDetail();
                detail.Post = null;

                Match pm = Regex.Match(html, "<shreddit-post\\s([^>]*)>");
                if (pm.Success)
                {
                    Post post = ParsePost(pm.Groups[1].Value);
                    // the post body lives in a markdown div between the post
                    // tag and the comment tree
                    int pmEnd = pm.Index + pm.Length;
                    int end = html.IndexOf("<shreddit-comment", pmEnd, StringComparison.Ordinal);
                    string region = html.Substring(pmEnd, (end < 0 ? html.Length : end) - pmEnd);
                    post.SelfText = HtmlToText(ExtractMd(region));
                    detail.Post = post;
                }

                var matches = Regex.Matches(html, "<shreddit-comment\\s([^>]*)>");
                for (int i = 0; i < matches.Count; i++)
                {
                    try
                    {
                        Match m = matches[i];
                        int mEnd = m.Index + m.Length;
                        int regionEnd = i + 1 < matches.Count ? matches[i + 1].Index : html.Length;
                        string region = html.Substring(mEnd, regionEnd - mEnd);
                        Comment comment = ParseComment(m.Groups[1].Value, region);
                        if (comment != null)
                        {
                            detail.Comments.Add(comment);
                        }
                    }
                    catch (Exception ex)
                    {
                        AppLog.LogException("net", "web_comment_parse", ex);
                    }
                }
                AppLog.I("net", "web_post_detail",
                    (detail.Post == null ? "no post" : "post ok") + ", " + detail.Comments.Count +
                    " comments for " + url);
                return detail;
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "web_post_detail", ex);
                return null;
            }
        }

        private static Comment ParseComment(string attrBlob, string region)
        {
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match a in Attr.Matches(attrBlob))
            {
                if (!attrs.ContainsKey(a.Groups[1].Value))
                {
                    attrs[a.Groups[1].Value] = Decode(a.Groups[2].Value);
                }
            }
            string author = Get(attrs, "author");
            string thingId = Get(attrs, "thingid");
            if (string.IsNullOrEmpty(thingId) && string.IsNullOrEmpty(author))
            {
                return null;
            }

            var comment = new Comment();
            comment.FullName = thingId;
            comment.Id = thingId != null && thingId.StartsWith("t1_") ? thingId.Substring(3) : thingId;
            comment.Author = author;
            comment.Body = HtmlToText(ExtractMd(region));
            comment.Score = ToDouble(Get(attrs, "score"));
            comment.ScoreText = Format.Score(comment.Score);
            comment.Depth = (int)ToDouble(Get(attrs, "depth"));
            string permalink = Get(attrs, "permalink");
            comment.Permalink = permalink == null ? null : Windit.Util.TextUtil.AbsoluteRedditUrl(permalink);
            string created = Get(attrs, "created");
            if (!string.IsNullOrEmpty(created))
            {
                DateTime dt;
                if (DateTime.TryParse(created, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal, out dt))
                {
                    comment.CreatedUtc = (dt - new DateTime(1970, 1, 1)).TotalSeconds;
                }
            }
            comment.CreatedAgo = Format.Ago(comment.CreatedUtc);
            return comment;
        }

        /// <summary>Returns the inner HTML of the first markdown body block in
        /// the region (comment bodies and post self text use the same shape).</summary>
        private static string ExtractMd(string region)
        {
            int md = region.IndexOf("<div class=\"md", StringComparison.Ordinal);
            if (md < 0)
            {
                return null;
            }
            int openEnd = region.IndexOf('>', md);
            int close = region.IndexOf("</div>", openEnd, StringComparison.Ordinal);
            if (openEnd < 0 || close < 0)
            {
                return null;
            }
            return region.Substring(openEnd + 1, close - openEnd - 1);
        }

        /// <summary>Very small HTML-to-text conversion for post bodies and
        /// comments (line breaks at block boundaries, tags dropped).</summary>
        private static string HtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return "";
            }
            string s = Regex.Replace(html, "<(br|/p|/li|/h[1-6]|/blockquote|/div)[^>]*>", "\n");
            s = Regex.Replace(s, "<[^>]+>", "");
            s = Decode(s);
            s = Regex.Replace(s, "[ \t]+", " ");
            s = Regex.Replace(s, @"\n\s*\n+", "\n\n");
            return s.Trim();
        }

        // ------------------------------------------------------------ parsing

        private static readonly Regex PostTag = new Regex(
            "<shreddit-post\\s([^>]*)>", RegexOptions.Singleline);

        private static readonly Regex Attr = new Regex(
            "([\\w\\-]+)=\"([^\"]*)\"", RegexOptions.Singleline);

        private static readonly Regex LoadAfter = new Regex(
            "after=([A-Za-z0-9%+/=_\\-]+)");

        public static List<Post> ParsePosts(string html)
        {
            var posts = new List<Post>();
            foreach (Match m in PostTag.Matches(html))
            {
                try
                {
                    Post post = ParsePost(m.Groups[1].Value);
                    if (post != null && !string.IsNullOrEmpty(post.Id))
                    {
                        posts.Add(post);
                    }
                }
                catch (Exception ex)
                {
                    AppLog.LogException("net", "web_feed_parse", ex);
                }
            }
            return posts;
        }

        private static Post ParsePost(string attrBlob)
        {
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match a in Attr.Matches(attrBlob))
            {
                if (!attrs.ContainsKey(a.Groups[1].Value))
                {
                    attrs[a.Groups[1].Value] = Decode(a.Groups[2].Value);
                }
            }

            string rawId = Get(attrs, "id");
            if (string.IsNullOrEmpty(rawId))
            {
                return null;
            }

            var post = new Post();
            post.IsWebSource = true;
            post.FullName = rawId;
            post.Id = rawId.StartsWith("t3_") ? rawId.Substring(3) : rawId;
            post.Title = Get(attrs, "post-title");
            post.Author = Get(attrs, "author");
            post.Subwindit = Strip(Get(attrs, "subreddit-prefixed-name"), "r/");
            post.Score = ToDouble(Get(attrs, "score"));
            post.NumComments = (int)ToDouble(Get(attrs, "comment-count"));
            post.UpvoteRatio = ToDouble(Get(attrs, "upvote-ratio"));
            post.Domain = Get(attrs, "domain");
            post.FlairText = Get(attrs, "flair-text");
            // adult-content flag: the web markup uses over-18, some variants nsfw
            post.Over18 = Get(attrs, "over-18") == "true" || Get(attrs, "nsfw") == "true";

            string permalink = Get(attrs, "permalink");
            if (!string.IsNullOrEmpty(permalink))
            {
                post.Permalink = Windit.Util.TextUtil.AbsoluteRedditUrl(permalink);
            }

            string content = Get(attrs, "content-href");
            string type = Get(attrs, "post-type");
            post.IsSelf = type == "self";
            if (!string.IsNullOrEmpty(content))
            {
                post.Url = content;
                if (type == "image" && (content.EndsWith(".jpg") || content.EndsWith(".jpeg") ||
                                        content.EndsWith(".png") || content.EndsWith(".gif") ||
                                        content.EndsWith(".webp")))
                {
                    post.ImageUrl = content;
                    post.Thumbnail = content;
                    post.PostHint = "image";
                }
            }

            string created = Get(attrs, "created-timestamp");
            if (!string.IsNullOrEmpty(created))
            {
                DateTime dt;
                if (DateTime.TryParse(created, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal, out dt))
                {
                    post.CreatedUtc = (dt - new DateTime(1970, 1, 1)).TotalSeconds;
                }
            }
            return post;
        }

        private static string ParseAfter(string html)
        {
            // the next-page partial is registered with an "after" cursor in its
            // src URL; prefer the one next to the load-after slot
            int slot = html.IndexOf("slot=\"load-after\"", StringComparison.Ordinal);
            if (slot < 0)
            {
                return null;
            }
            int end = Math.Min(html.Length, slot + 1200);
            string region = html.Substring(slot, end - slot);
            Match m = LoadAfter.Match(region);
            return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
        }

        private static string Get(Dictionary<string, string> attrs, string key)
        {
            string value;
            return attrs.TryGetValue(key, out value) ? value : null;
        }

        private static string Decode(string value)
        {
            return Windit.Util.TextUtil.HtmlDecode(value);
        }

        private static string Strip(string value, string prefix)
        {
            if (value == null)
            {
                return null;
            }
            return value.StartsWith(prefix) ? value.Substring(prefix.Length) : value;
        }

        private static double ToDouble(string value)
        {
            double d;
            return double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out d) ? d : 0;
        }
    }
}