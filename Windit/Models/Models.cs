using System;
using System.Collections.Generic;
using System.ComponentModel;
using Windit.Json;

namespace Windit.Models
{
    public enum FeedSort
    {
        Best,
        Hot,
        New,
        Top,
        Rising
    }

    public enum TopPeriod
    {
        Hour,
        Day,
        Week,
        Month,
        Year,
        All
    }

    public static class SortHelper
    {
        public static string ToPath(this FeedSort sort)
        {
            switch (sort)
            {
                case FeedSort.Best: return "best";
                case FeedSort.New: return "new";
                case FeedSort.Top: return "top";
                case FeedSort.Rising: return "rising";
                default: return "hot";
            }
        }

        public static string ToParam(this TopPeriod period)
        {
            switch (period)
            {
                case TopPeriod.Hour: return "hour";
                case TopPeriod.Day: return "day";
                case TopPeriod.Week: return "week";
                case TopPeriod.Month: return "month";
                case TopPeriod.Year: return "year";
                default: return "all";
            }
        }

        public static string Label(this FeedSort sort)
        {
            return sort.ToString().ToUpperInvariant();
        }
    }

    public static class Format
    {
        /// <summary>Compact score like the Windit app: 980, 1.2k, 34.5k, 1.1M.</summary>
        public static string Score(double value)
        {
            double v = Math.Round(value);
            double abs = Math.Abs(v);
            if (abs < 1000)
            {
                return ((long)v).ToString();
            }
            if (abs < 1000000)
            {
                double k = v / 1000.0;
                return (abs < 10000 ? k.ToString("0.0") : k.ToString("0")) + "k";
            }
            return (v / 1000000.0).ToString("0.#") + "M";
        }

        /// <summary>Short relative age: 5m, 3h, 2d, 4mo, 1y.</summary>
        public static string Ago(double createdUtcSeconds)
        {
            var created = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(createdUtcSeconds);
            TimeSpan age = DateTime.UtcNow - created;
            if (age.TotalMinutes < 1)
            {
                return "now";
            }
            if (age.TotalMinutes < 60)
            {
                return ((int)age.TotalMinutes) + "m";
            }
            if (age.TotalHours < 24)
            {
                return ((int)age.TotalHours) + "h";
            }
            if (age.TotalDays < 30)
            {
                return ((int)age.TotalDays) + "d";
            }
            if (age.TotalDays < 365)
            {
                return ((int)(age.TotalDays / 30)) + "mo";
            }
            return ((int)(age.TotalDays / 365)) + "y";
        }
    }

    /// <summary>A post (Windit "t3" thing). Raises change notifications for vote state.</summary>
    public sealed class Post : INotifyPropertyChanged
    {
        private double _score;
        private int _likes; // -1 down, 0 none, +1 up
        private bool _saved;

        public string Id { get; set; }
        public string FullName { get; set; }
        public string Subwindit { get; set; }
        public string Author { get; set; }
        public string Title { get; set; }
        public string SelfText { get; set; }
        public string Url { get; set; }
        public string Permalink { get; set; }
        public string Domain { get; set; }
        public bool IsSelf { get; set; }
        public bool Over18 { get; set; }
        public bool Spoiler { get; set; }
        public bool Stickied { get; set; }
        public bool Locked { get; set; }
        public bool Archived { get; set; }
        public double CreatedUtc { get; set; }
        public int NumComments { get; set; }
        public string Thumbnail { get; set; }
        public string ImageUrl { get; set; }
        public string PostHint { get; set; }
        public string FlairText { get; set; }
        public string LinkFlairBackgroundColor { get; set; }
        public string Distinguished { get; set; }
        public int Gilded { get; set; }
        public double UpvoteRatio { get; set; }
        public string SubwinditSubscribers { get; set; }

        /// <summary>true when the post came from the web feed (guest browsing):
        /// its details/comments are not available through the JSON API.</summary>
        public bool IsWebSource { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;

        public double Score
        {
            get { return _score; }
            set { _score = value; Raise("Score"); Raise("ScoreText"); Raise("VoteArrowState"); }
        }

        public string ScoreText
        {
            get { return Format.Score(_score); }
        }

        public int Likes
        {
            get { return _likes; }
            set
            {
                if (_likes == value)
                {
                    return;
                }
                int delta = value - _likes;
                _likes = value;
                Score = _score + delta;
                Raise("Likes");
                Raise("IsUpvoted");
                Raise("IsDownvoted");
            }
        }

        public bool IsUpvoted { get { return _likes > 0; } }
        public bool IsDownvoted { get { return _likes < 0; } }

        public bool Saved
        {
            get { return _saved; }
            set { _saved = value; Raise("Saved"); }
        }

        public string CreatedAgo
        {
            get { return Format.Ago(CreatedUtc); }
        }

        public string SubwinditPrefixed
        {
            get { return "r/" + (Subwindit ?? ""); }
        }

        public string AuthorPrefixed
        {
            get { return "u/" + (Author ?? ""); }
        }

        public string MetaLine
        {
            get
            {
                // The card shows the community on its own line. HTML search
                // results may not include author or creation time, so omit
                // absent fields instead of rendering a blank u/ or epoch age.
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(Author))
                {
                    parts.Add(AuthorPrefixed);
                }
                if (CreatedUtc > 0)
                {
                    parts.Add(CreatedAgo);
                }
                return string.Join("  ·  ", parts);
            }
        }

        public string CommentCountText
        {
            get { return Format.Score(NumComments); }
        }

        /// <summary>True when the post body is plain text shown inline.</summary>
        public bool HasBody
        {
            get { return !string.IsNullOrEmpty(SelfText); }
        }

        public bool HasImage
        {
            get { return !string.IsNullOrEmpty(ImageUrl); }
        }

        private void Raise(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }

        // ------------------------------------------------------------ parsing

        public static Post FromJson(object thing)
        {
            object data = J.Get(thing, "data");
            if (data == null)
            {
                data = thing;
            }
            if (data == null)
            {
                return null;
            }
            var post = new Post();
            post.Id = J.Str(data, "id", "");
            post.FullName = J.Str(data, "name", "t3_" + post.Id);
            post.Subwindit = J.Str(data, "subreddit", "");
            post.Author = J.Str(data, "author", "");
            post.Title = Windit.Util.TextUtil.HtmlDecode(J.Str(data, "title", ""));
            post.SelfText = MarkdownLiteStrip(J.Str(data, "selftext", ""));
            post.Url = J.Str(data, "url", "");
            post.Permalink = J.Str(data, "permalink", "");
            post.Domain = J.Str(data, "domain", "");
            post.IsSelf = J.Bool(data, "is_self", false);
            post.Over18 = J.Bool(data, "over_18", false);
            post.Spoiler = J.Bool(data, "spoiler", false);
            post.Stickied = J.Bool(data, "stickied", false);
            post.Locked = J.Bool(data, "locked", false);
            post.Archived = J.Bool(data, "archived", false);
            post.CreatedUtc = J.Num(data, "created_utc", 0);
            post.NumComments = J.Int(data, "num_comments", 0);
            post.Thumbnail = NormalizeThumb(J.Str(data, "thumbnail", ""));
            post.PostHint = J.Str(data, "post_hint", "");
            post.FlairText = J.Str(data, "link_flair_text", null);
            post.Distinguished = J.Str(data, "distinguished", null);
            post.Gilded = J.Int(data, "gilded", 0);
            post.UpvoteRatio = J.Num(data, "upvote_ratio", 0);
            post.SubwinditSubscribers = Format.Score(J.Num(data, "subwindit_subscribers", 0));
            string preview = J.Str(data, "preview.images.0.source.url", null);
            if (string.IsNullOrEmpty(preview))
            {
                preview = J.Str(data, "preview.images.0.resolutions.2.url", null);
            }
            post.ImageUrl = NormalizeThumb(preview);
            if (string.IsNullOrEmpty(post.ImageUrl) && J.Bool(data, "is_video", false))
            {
                post.ImageUrl = NormalizeThumb(J.Str(data, "media.windit_video_preview.fallback_url", null));
            }
            if (string.IsNullOrEmpty(post.ImageUrl) && post.PostHint == "image")
            {
                post.ImageUrl = NormalizeThumb(post.Url);
            }

            object likes = J.Get(data, "likes");
            post._likes = likes is bool ? ((bool)likes ? 1 : -1) : 0;
            post._score = J.Num(data, "score", 0);
            post._saved = J.Bool(data, "saved", false);
            return post;
        }

        private static string MarkdownLiteStrip(string text)
        {
            return Windit.Util.MarkdownLite.ToPlainText(text);
        }

        private static string NormalizeThumb(string url)
        {
            if (string.IsNullOrEmpty(url) || url == "self" || url == "default" || url == "nsfw" || url == "spoiler" || url == "image")
            {
                return null;
            }
            return Windit.Util.TextUtil.HtmlDecode(url);
        }
    }

    /// <summary>A comment (Windit "t1" thing) or a "load more comments" stub.</summary>
    public sealed class Comment
    {
        public string Id { get; set; }
        public string FullName { get; set; }
        public string Author { get; set; }
        public string Body { get; set; }
        public double Score { get; set; }
        public string ScoreText { get; set; }
        public double CreatedUtc { get; set; }
        public string CreatedAgo { get; set; }
        public int Depth { get; set; }
        public string Permalink { get; set; }
        public bool IsSubmitter { get; set; }
        public bool ScoreHidden { get; set; }
        public string Distinguished { get; set; }
        public bool IsMore { get; set; }
        public int MoreCount { get; set; }
        public List<Comment> Replies { get; set; }

        public Comment()
        {
            Replies = new List<Comment>();
        }

        public string AuthorPrefixed
        {
            get { return "u/" + (Author ?? "[deleted]"); }
        }

        public string MetaLine
        {
            get
            {
                string score = ScoreHidden ? "•" : Format.Score(Score) + " pts";
                return AuthorPrefixed + "  ·  " + score + "  ·  " + CreatedAgo;
            }
        }

        public bool HasBody
        {
            get { return !string.IsNullOrEmpty(Body); }
        }

        /// <summary>Left margin in device-independent pixels for the comment tree.</summary>
        public double Indent
        {
            get { return Math.Min(Depth, 8) * 14.0; }
        }

        public static Comment FromJson(object thing, int depth)
        {
            string kind = J.Str(thing, "kind", "");
            object data = J.Get(thing, "data");
            if (data == null)
            {
                return null;
            }
            if (kind == "more")
            {
                var more = new Comment();
                more.IsMore = true;
                more.Depth = depth;
                more.Id = J.Str(data, "id", "");
                more.MoreCount = J.Int(data, "count", 0);
                more.Body = more.MoreCount > 0
                    ? "Load " + more.MoreCount + " more replies"
                    : "Continue this thread";
                return more;
            }
            var comment = new Comment();
            comment.Id = J.Str(data, "id", "");
            comment.FullName = J.Str(data, "name", "t1_" + comment.Id);
            comment.Author = J.Str(data, "author", "");
            // pass the raw body (no pre-decode): ToPlainText decodes entities
            // after stripping tags, so escaped markup typed as literal text
            // (e.g. "&lt;b&gt;") is not deleted as if it were a real tag
            comment.Body = Windit.Util.MarkdownLite.ToPlainText(J.Str(data, "body", ""));
            comment.Score = J.Num(data, "score", 0);
            comment.ScoreHidden = J.Bool(data, "score_hidden", false);
            comment.ScoreText = Format.Score(comment.Score);
            comment.CreatedUtc = J.Num(data, "created_utc", 0);
            comment.CreatedAgo = Format.Ago(comment.CreatedUtc);
            comment.Depth = depth;
            comment.Permalink = J.Str(data, "permalink", "");
            comment.IsSubmitter = J.Bool(data, "is_submitter", false);
            comment.Distinguished = J.Str(data, "distinguished", null);

            object replies = J.Get(data, "replies");
            var replyDict = replies as Dictionary<string, object>;
            if (replyDict != null)
            {
                foreach (object child in J.Arr(J.Get(replies, "data.children")))
                {
                    Comment sub = FromJson(child, depth + 1);
                    if (sub != null)
                    {
                        comment.Replies.Add(sub);
                    }
                }
            }
            return comment;
        }
    }

    /// <summary>Flattened comment tree item, ready for the LongListSelector.</summary>
    public sealed class CommentRow
    {
        public Comment Comment { get; set; }
    }

    /// <summary>A subwindit/community ("t5" thing).</summary>
    public sealed class Subwindit
    {
        public string Id { get; set; }
        public string Name { get; set; }            // display name without r/
        public string Title { get; set; }
        public string PublicDescription { get; set; }
        public string Description { get; set; }
        public double Subscribers { get; set; }
        public string SubscribersText { get; set; }
        public string IconUrl { get; set; }
        public string HeaderUrl { get; set; }
        public string KeyColor { get; set; }
        public bool Over18 { get; set; }
        public bool UserIsSubscriber { get; set; }
        public bool IsActive { get; set; }

        public string Prefixed
        {
            get { return "r/" + (Name ?? ""); }
        }

        public string MetaLine
        {
            get { return SubscribersText + " members"; }
        }

        public static Subwindit FromJson(object thing)
        {
            object data = J.Get(thing, "data");
            if (data == null)
            {
                data = thing;
            }
            if (data == null)
            {
                return null;
            }
            var sub = new Subwindit();
            sub.Id = J.Str(data, "id", "");
            sub.Name = J.Str(data, "display_name", J.Str(data, "subreddit", ""));
            sub.Title = Windit.Util.TextUtil.HtmlDecode(J.Str(data, "title", ""));
            sub.PublicDescription = Windit.Util.MarkdownLite.ToPlainText(Windit.Util.TextUtil.HtmlDecode(J.Str(data, "public_description", "")));
            sub.Description = Windit.Util.MarkdownLite.ToPlainText(Windit.Util.TextUtil.HtmlDecode(J.Str(data, "description", "")));
            sub.Subscribers = J.Num(data, "subscribers", 0);
            sub.SubscribersText = Format.Score(sub.Subscribers);
            sub.IconUrl = Normalize(J.Str(data, "community_icon", null));
            if (string.IsNullOrEmpty(sub.IconUrl))
            {
                sub.IconUrl = Normalize(J.Str(data, "icon_img", null));
            }
            sub.HeaderUrl = Normalize(J.Str(data, "header_img", null));
            sub.KeyColor = J.Str(data, "key_color", null);
            sub.Over18 = J.Bool(data, "over18", false);
            sub.UserIsSubscriber = J.Bool(data, "user_is_subscriber", false);
            sub.IsActive = sub.Subscribers > 0;
            return sub;
        }

        private static string Normalize(string url)
        {
            if (string.IsNullOrEmpty(url) || url == "self" || url == "default")
            {
                return null;
            }
            return Windit.Util.TextUtil.HtmlDecode(url);
        }
    }

    /// <summary>A user profile ("t2" thing).</summary>
    public sealed class UserProfile
    {
        public string Name { get; set; }
        public string IconUrl { get; set; }
        public double TotalKarma { get; set; }
        public string TotalKarmaText { get; set; }
        public double LinkKarma { get; set; }
        public double CommentKarma { get; set; }
        public double CreatedUtc { get; set; }
        public string CakeDay { get; set; }
        public bool IsGold { get; set; }
        public bool IsMod { get; set; }
        public string Description { get; set; }

        public static UserProfile FromJson(object data)
        {
            if (data == null)
            {
                return null;
            }
            var user = new UserProfile();
            user.Name = J.Str(data, "name", "");
            user.IconUrl = Normalize(J.Str(data, "icon_img", J.Str(data, "snoovatar_img", null)));
            user.LinkKarma = J.Num(data, "link_karma", 0);
            user.CommentKarma = J.Num(data, "comment_karma", 0);
            user.TotalKarma = user.LinkKarma + user.CommentKarma;
            user.TotalKarmaText = Format.Score(user.TotalKarma);
            user.CreatedUtc = J.Num(data, "created_utc", 0);
            user.CakeDay = Format.Ago(user.CreatedUtc);
            user.IsGold = J.Bool(data, "is_gold", false);
            user.IsMod = J.Bool(data, "is_mod", false);
            user.Description = Windit.Util.MarkdownLite.ToPlainText(Windit.Util.TextUtil.HtmlDecode(J.Str(data, "subwindit.public_description", "")));
            return user;
        }

        private static string Normalize(string url)
        {
            return string.IsNullOrEmpty(url) ? null : Windit.Util.TextUtil.HtmlDecode(url);
        }
    }

    /// <summary>One page of a listing (posts, subwindits or users).</summary>
    public sealed class ListingPage<T>
    {
        public ListingPage()
        {
            IsAvailable = true;
        }

        public static ListingPage<T> Unavailable()
        {
            return new ListingPage<T> { IsAvailable = false };
        }

        public List<T> Items = new List<T>();
        public string After { get; set; }
        /// <summary>False when the source returned no usable page (e.g. a WAF challenge), not when a valid page has no results.</summary>
        public bool IsAvailable { get; set; }
    }
}