using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windit.Json;
using Windit.Logging;
using Windit.Models;
using Windit.Services;

namespace Windit.Net
{
    /// <summary>
    /// Windit Data API client. Public endpoints work anonymously (www.reddit.com
    /// *.json), authenticated calls go to oauth.reddit.com with the token from
    /// AuthService. Every response can be cached to isolated storage so the app
    /// still opens when the network is down.
    /// </summary>
    public static class WinditApi
    {
        private const int PageSize = 25;

        private static string Base
        {
            // Always the web host: the WAF answers 403 to oauth.reddit.com
            // with Bearer auth from this network, while www.reddit.com
            // *.json with the web session cookie returns the logged-in view.
            get { return "https://www.reddit.com"; }
        }

        // ------------------------------------------------------------ feeds

        /// <summary>Home (front page), popular or one subwindit.</summary>
        public static async Task<ListingPage<Post>> GetFeedAsync(string subwindit, FeedSort sort, TopPeriod period, string after)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string path;
            if (string.IsNullOrEmpty(subwindit))
            {
                path = "/" + sort.ToPath() + ".json";
            }
            else
            {
                path = "/r/" + Uri.EscapeDataString(subwindit) + "/" + sort.ToPath() + ".json";
            }
            string query = "?limit=" + PageSize + "&raw_json=1";
            if (sort == FeedSort.Top || sort == FeedSort.Best)
            {
                query += "&t=" + period.ToParam();
            }
            if (!string.IsNullOrEmpty(after))
            {
                query += "&after=" + Uri.EscapeDataString(after);
            }

            // Scope the cache key per account: the home feed is personalized,
            // so one account's cache must never be served to another account
            // or to a guest on a shared device.
            string cacheKey = "feed:" + (AuthService.Username ?? "guest") + ":" + (subwindit ?? "home") + ":" + sort + ":" + period + ":" + (after ?? "first");
            if (string.IsNullOrEmpty(after))
            {
                string cached = CacheService.TryLoad(cacheKey);
                if (cached != null)
                {
                    AppLog.D("api", "cache_hit", cacheKey);
                    return ParsePosts(cached);
                }
            }

            HttpResult result = await HttpService.GetAsync(Base + path + query, AuthService.AuthHeaders());
            if (!result.IsSuccess)
            {
                AppLog.W("api", "feed_failed", "status " + result.Status + " for " + path);
                string fallback = CacheService.TryLoad(cacheKey);
                if (fallback != null)
                {
                    AppLog.I("api", "cache_fallback", "serving cached feed after network error");
                    return ParsePosts(fallback);
                }
                return new ListingPage<Post>();
            }
            if (string.IsNullOrEmpty(after))
            {
                CacheService.Save(cacheKey, result.Body);
            }
            return ParsePosts(result.Body);
        }

        /// <summary>Post detail plus its comment tree (flattened rows).</summary>
        public static async Task<KeyValuePair<Post, List<Comment>>> GetPostAsync(string postId36, string subwindit)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string path = string.IsNullOrEmpty(subwindit)
                ? "/comments/" + Uri.EscapeDataString(postId36) + ".json"
                : "/r/" + Uri.EscapeDataString(subwindit) + "/comments/" + Uri.EscapeDataString(postId36) + ".json";
            string query = "?limit=500&depth=10&raw_json=1&sort=confidence";
            HttpResult result = await HttpService.GetAsync(Base + path + query, AuthService.AuthHeaders());
            var empty = new KeyValuePair<Post, List<Comment>>(null, new List<Comment>());
            if (!result.IsSuccess)
            {
                AppLog.W("api", "post_failed", "status " + result.Status + " for " + path);
                return empty;
            }
            try
            {
                object parsed = MiniJson.Parse(result.Body);
                // response is an array: [post listing, comment listing]
                var root = J.Arr(parsed);
                Post post = null;
                var comments = new List<Comment>();
                if (root.Count > 0)
                {
                    foreach (object child in J.Arr(J.Get(root[0], "data.children")))
                    {
                        Post candidate = Post.FromJson(child);
                        if (candidate != null)
                        {
                            post = candidate;
                            break;
                        }
                    }
                }
                if (root.Count > 1)
                {
                    foreach (object child in J.Arr(J.Get(root[1], "data.children")))
                    {
                        Comment comment = Comment.FromJson(child, 0);
                        if (comment != null)
                        {
                            comments.Add(comment);
                        }
                    }
                }
                return new KeyValuePair<Post, List<Comment>>(post, comments);
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "post_parse", ex);
                return empty;
            }
        }

        // ------------------------------------------------------------ search

        public static async Task<ListingPage<Post>> SearchPostsAsync(string query, string after)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/search.json?q=" + Uri.EscapeDataString(query) +
                         "&sort=relevance&t=all&limit=" + PageSize + "&raw_json=1&type=link";
            if (!string.IsNullOrEmpty(after))
            {
                url += "&after=" + Uri.EscapeDataString(after);
            }
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParsePosts(result.Body) : new ListingPage<Post>();
        }

        public static async Task<ListingPage<Subwindit>> SearchSubwinditsAsync(string query)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/subwindits/search.json?q=" + Uri.EscapeDataString(query) +
                         "&limit=" + PageSize + "&raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParseSubwindits(result.Body) : new ListingPage<Subwindit>();
        }

        public static async Task<ListingPage<UserProfile>> SearchUsersAsync(string query)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/users/search.json?q=" + Uri.EscapeDataString(query) +
                         "&limit=" + PageSize + "&raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParseUsers(result.Body) : new ListingPage<UserProfile>();
        }

        // ------------------------------------------------------------ communities

        public static async Task<ListingPage<Subwindit>> GetSubscribedAsync()
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/subwindits/mine/subscriber.json?limit=100&raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParseSubwindits(result.Body) : new ListingPage<Subwindit>();
        }

        public static async Task<ListingPage<Subwindit>> GetPopularSubwinditsAsync()
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/subwindits/popular.json?limit=" + PageSize + "&raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParseSubwindits(result.Body) : new ListingPage<Subwindit>();
        }

        public static async Task<Subwindit> GetSubwinditAsync(string name)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/r/" + Uri.EscapeDataString(name) + "/about.json?raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            if (!result.IsSuccess)
            {
                return null;
            }
            try
            {
                return Subwindit.FromJson(MiniJson.Parse(result.Body));
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "subwindit_parse", ex);
                return null;
            }
        }

        // ------------------------------------------------------------ users

        public static async Task<UserProfile> GetUserAsync(string name)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/user/" + Uri.EscapeDataString(name) + "/about.json?raw_json=1";
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            if (!result.IsSuccess)
            {
                return null;
            }
            try
            {
                return UserProfile.FromJson(J.Get(MiniJson.Parse(result.Body), "data"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "user_parse", ex);
                return null;
            }
        }

        public static async Task<ListingPage<Post>> GetUserPostsAsync(string name, string after)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/user/" + Uri.EscapeDataString(name) + "/submitted.json?limit=" + PageSize + "&raw_json=1";
            if (!string.IsNullOrEmpty(after))
            {
                url += "&after=" + Uri.EscapeDataString(after);
            }
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParsePosts(result.Body) : new ListingPage<Post>();
        }

        public static async Task<ListingPage<Post>> GetUserSavedAsync(string name, string after)
        {
            await AuthService.EnsureTokenAsync(); // guest token: reddit blocks anonymous calls
            string url = Base + "/user/" + Uri.EscapeDataString(name) + "/saved.json?limit=" + PageSize + "&raw_json=1";
            if (!string.IsNullOrEmpty(after))
            {
                url += "&after=" + Uri.EscapeDataString(after);
            }
            HttpResult result = await HttpService.GetAsync(url, AuthService.AuthHeaders());
            return result.IsSuccess ? ParsePosts(result.Body) : new ListingPage<Post>();
        }

        // ------------------------------------------------------------ actions

        public static async Task<bool> VoteAsync(string fullName, int direction)
        {
            string body = "dir=" + direction + "&id=" + Uri.EscapeDataString(fullName);
            HttpResult result = await PostFormAsync(Base + "/api/vote", body);
            Dictionary<string, object> data = AppLog.NewData("target", fullName);
            data["dir"] = direction;
            AppLog.LogAction("vote", data);
            return result.IsSuccess;
        }

        public static async Task<bool> SaveAsync(string fullName, bool save)
        {
            string url = Base + "/api/" + (save ? "save" : "unsave");
            HttpResult result = await PostFormAsync(url, "id=" + Uri.EscapeDataString(fullName));
            AppLog.LogAction(save ? "save" : "unsave", AppLog.NewData("target", fullName));
            return result.IsSuccess;
        }

        public static async Task<bool> SubscribeAsync(string subwinditName, bool subscribe)
        {
            string url = Base + "/api/subscribe";
            string body = "action=" + (subscribe ? "sub" : "unsub") +
                          "&sr_name=" + Uri.EscapeDataString(subwinditName);
            HttpResult result = await PostFormAsync(url, body);
            AppLog.LogAction(subscribe ? "subscribe" : "unsubscribe", AppLog.NewData("subwindit", subwinditName));
            return result.IsSuccess;
        }

        public static async Task<bool> SubmitTextAsync(string subwindit, string title, string text)
        {
            string body = "api_type=json&kind=self" +
                          "&sr=" + Uri.EscapeDataString(subwindit) +
                          "&title=" + Uri.EscapeDataString(title) +
                          "&text=" + Uri.EscapeDataString(text ?? "");
            HttpResult result = await PostFormAsync(Base + "/api/submit", body);
            AppLog.LogAction("submit_text", AppLog.NewData("subwindit", subwindit));
            return result.IsSuccess;
        }

        public static async Task<bool> SubmitLinkAsync(string subwindit, string title, string url)
        {
            string body = "api_type=json&kind=link" +
                          "&sr=" + Uri.EscapeDataString(subwindit) +
                          "&title=" + Uri.EscapeDataString(title) +
                          "&url=" + Uri.EscapeDataString(url);
            HttpResult result = await PostFormAsync(Base + "/api/submit", body);
            AppLog.LogAction("submit_link", AppLog.NewData("subwindit", subwindit));
            return result.IsSuccess;
        }

        public static async Task<bool> ReplyAsync(string parentFullName, string text)
        {
            string body = "api_type=json&thing_id=" + Uri.EscapeDataString(parentFullName) +
                          "&text=" + Uri.EscapeDataString(text);
            HttpResult result = await PostFormAsync(Base + "/api/comment", body);
            AppLog.LogAction("comment", AppLog.NewData("parent", parentFullName));
            return result.IsSuccess;
        }

        private static async Task<HttpResult> PostFormAsync(string url, string body)
        {
            var headers = AuthService.AuthHeaders();
            if (!headers.ContainsKey("Authorization"))
            {
                AppLog.W("api", "action_anonymous", "action requires login");
                return new HttpResult { Status = -1, Error = "login required" };
            }
            return await HttpService.PostFormAsync(url, body, headers);
        }

        // ------------------------------------------------------------ parsing

        private static ListingPage<Post> ParsePosts(string json)
        {
            var page = new ListingPage<Post>();
            try
            {
                object parsed = MiniJson.Parse(json);
                foreach (object child in J.Arr(J.Get(parsed, "data.children")))
                {
                    Post post = Post.FromJson(child);
                    if (post != null)
                    {
                        page.Items.Add(post);
                    }
                }
                page.After = J.Str(parsed, "data.after", null);
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "posts_parse", ex);
            }
            return page;
        }

        private static ListingPage<Subwindit> ParseSubwindits(string json)
        {
            var page = new ListingPage<Subwindit>();
            try
            {
                object parsed = MiniJson.Parse(json);
                foreach (object child in J.Arr(J.Get(parsed, "data.children")))
                {
                    Subwindit sub = Subwindit.FromJson(child);
                    if (sub != null && !string.IsNullOrEmpty(sub.Name))
                    {
                        page.Items.Add(sub);
                    }
                }
                page.After = J.Str(parsed, "data.after", null);
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "subwindits_parse", ex);
            }
            return page;
        }

        private static ListingPage<UserProfile> ParseUsers(string json)
        {
            var page = new ListingPage<UserProfile>();
            try
            {
                object parsed = MiniJson.Parse(json);
                foreach (object child in J.Arr(J.Get(parsed, "data.children")))
                {
                    UserProfile user = UserProfile.FromJson(J.Get(child, "data"));
                    if (user != null && !string.IsNullOrEmpty(user.Name))
                    {
                        page.Items.Add(user);
                    }
                }
                page.After = J.Str(parsed, "data.after", null);
            }
            catch (Exception ex)
            {
                AppLog.LogException("api", "users_parse", ex);
            }
            return page;
        }
    }
}