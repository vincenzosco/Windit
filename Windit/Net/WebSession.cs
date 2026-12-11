using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windit.Logging;

namespace Windit.Net
{
    /// <summary>
    /// Guest "web session" against reddit's mobile web (www.reddit.com).
    ///
    /// reddit's WAF (2026) blocks the classic JSON API for unknown clients and
    /// serves a server-side JavaScript proof-of-work challenge to every visitor
    /// of www.reddit.com. The challenge is deterministic (the solution is just
    /// the hex challenge string duplicated) so it can be solved from code: the
    /// resulting session cookies unlock the shreddit partial endpoints that the
    /// mobile web app itself uses for feeds (verified live on 2026-12).
    ///
    /// Cookies are persisted to isolated storage so the (rare) challenge only
    /// runs when the session is missing or expired.
    /// </summary>
    public static class WebSession
    {
        // browser identity: the WAF treats unknown/legacy agents with a hard
        // block page, and the mobile variants of the pages omit the comment
        // tree from the server-rendered HTML. The desktop identity receives
        // the complete page (post body + comments) in one request.
        private const string BrowserUA =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        private const string CookieFile = "websession.cookies";

        /// <summary>Maximum age of a restored web session. Cookies are saved
        /// with a timestamp so a stale token_v2 cannot count as a valid
        /// session forever after reddit invalidated it server-side.</summary>
        private static readonly TimeSpan SessionMaxAge = TimeSpan.FromHours(24);

        // not readonly: a dead session is dropped by replacing the jar
        private static CookieContainer Jar = new CookieContainer();
        private static bool _loaded;
        private static bool _ready;
        private static readonly object Sync = new object();

        /// <summary>true when a usable web session exists (token_v2 cookie).</summary>
        public static bool IsReady
        {
            get { return _ready; }
        }

        /// <summary>Establishes the web session, solving the challenge if needed.</summary>
        public static async Task<bool> EnsureAsync()
        {
            lock (Sync)
            {
                // only short-circuit while the session cookie is still there:
                // _ready alone must not mask a session that disappeared
                if (_ready && HasCookie("token_v2"))
                {
                    return true;
                }
                if (!_loaded)
                {
                    LoadCookies();
                    _loaded = true;
                }
                if (HasCookie("token_v2"))
                {
                    _ready = true;
                    AppLog.D("net", "web_session_reuse", "reusing saved web session");
                    return true;
                }
            }

            try
            {
                AppLog.D("net", "web_session_start", "establishing guest web session");
                string challenge = await GetStringAsync("https://www.reddit.com/login/?dest=x");
                if (string.IsNullOrEmpty(challenge))
                {
                    AppLog.W("net", "web_session_failed", "challenge page unavailable");
                    return false;
                }

                string token = MatchValue(challenge, "name=\"jsc_token\" value=\"([^\"]+)\"");
                string hex = MatchValue(challenge, "\\(async e=>e\\+e\\)\\(\"([a-f0-9]+)\"\\)");
                if (token == null || hex == null)
                {
                    // no challenge = already a valid session (or layout change)
                    if (HasCookie("token_v2"))
                    {
                        _ready = true;
                        SaveCookies();
                        AppLog.D("net", "web_session_ok", "no challenge required");
                        return true;
                    }
                    AppLog.W("net", "web_session_failed", "challenge not recognized");
                    return false;
                }

                string solution = hex + hex;
                string solved = "https://www.reddit.com/login/?dest=x&solution=" + solution +
                                "&js_challenge=1&jsc_token=" + token + "&jsc_orig_r=";
                string after = await GetStringAsync(solved);
                // A session only counts as established when the token_v2 cookie
                // is actually present: the old "page without the challenge
                // marker" fallback also accepted WAF hard block pages as a
                // working session and latched _ready with no usable cookie.
                bool ok = HasCookie("token_v2");
                if (ok)
                {
                    _ready = true;
                    SaveCookies();
                    AppLog.I("net", "web_session_ok", "guest web session established");
                }
                else
                {
                    AppLog.W("net", "web_session_failed", "challenge solution rejected" +
                        (after == null ? ", no response" : ", response " + after.Length + " chars"));
                }
                return ok;
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "web_session", ex);
                return false;
            }
        }

        /// <summary>GET on www.reddit.com inside the web session.</summary>
        public static async Task<string> GetAsync(string url, string accept)
        {
            if (!await EnsureAsync())
            {
                return null;
            }
            string body;
            try
            {
                body = await RequestAsync(url, accept, null);
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "web_session_get", ex);
                return null;
            }
            if (!LooksLikeChallengeOrBlock(body))
            {
                return body;
            }
            // reddit can invalidate the session at any time: a challenge or
            // hard block page means token_v2 is dead. Drop the session and
            // retry once with a freshly established one instead of handing
            // the block page to callers as if it were the requested content.
            AppLog.W("net", "web_session_stale", "challenge/block page for " + url + ", re-establishing session");
            AppLog.D("net", "web_session_stale_page", PageSignature(body));
            InvalidateSession();
            if (!await EnsureAsync())
            {
                return null;
            }
            try
            {
                body = await RequestAsync(url, accept, null);
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "web_session_retry", ex);
                return null;
            }
            if (LooksLikeChallengeOrBlock(body))
            {
                // still blocked behind a fresh session: surface an error so
                // callers do not report the block page as an empty result
                AppLog.W("net", "web_session_blocked", "still blocked after re-challenge for " + url + " (" + PageSignature(body) + ")");
                return null;
            }
            return body;
        }

        /// <summary>
        /// True when the response is a WAF challenge stub or a hard block
        /// page instead of the requested content (see the class doc: the WAF
        /// serves both to clients without a usable web session).
        /// </summary>
        private static bool LooksLikeChallengeOrBlock(string body)
        {
            return SearchHtmlParser.IsChallengeOrBlock(body);
        }

        /// <summary>Short human-readable description of a served page (title
        /// and size) so blocked responses are diagnosable from the logs.
        /// The body itself is never logged: it may contain session material.</summary>
        private static string PageSignature(string body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return "empty page";
            }
            string title = "(untitled)";
            Match m = Regex.Match(body, "<title>([^<]*)");
            if (m.Success)
            {
                title = m.Groups[1].Value.Trim();
            }
            return "page '" + title + "' (" + body.Length + " chars)";
        }

        /// <summary>Drops the current session (cookies + ready flag) so the
        /// next EnsureAsync re-runs the challenge.</summary>
        private static void InvalidateSession()
        {
            lock (Sync)
            {
                _ready = false;
                Jar = new CookieContainer();
            }
            SaveCookies();
        }

        /// <summary>Clears the in-memory and persisted Reddit cookies on logout.</summary>
        public static void ClearSession()
        {
            lock (Sync)
            {
                _ready = false;
                _loaded = true;
                Jar = new CookieContainer();
                try
                {
                    using (IsolatedStorageFile iso = IsolatedStorageFile.GetUserStoreForApplication())
                    {
                        if (iso.FileExists(CookieFile))
                        {
                            iso.DeleteFile(CookieFile);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLog.LogException("cache", "web_cookies_clear", ex);
                }
            }
        }

        // ------------------------------------------------------------ request

        private static Task<string> GetStringAsync(string url)
        {
            return RequestAsync(url, null, null);
        }

        /// <summary>Sets one request header, ignoring the restricted headers
        /// Silverlight refuses instead of failing the whole request.</summary>
        private static void TryHeader(HttpWebRequest req, string name, string value)
        {
            try
            {
                req.Headers[name] = value;
            }
            catch (Exception) { }
        }

        /// <summary>Outcome of a JSON call that establishes or uses the
        /// authenticated web session.</summary>
        public sealed class AuthResult
        {
            public int Status { get; set; }
            public string Body { get; set; }
            public bool Success { get; set; }
        }

        /// <summary>POSTs a JSON body with the session cookies attached and
        /// keeps every cookie the reply sets: a successful login turns the
        /// guest session into the user's one. Error replies are returned too
        /// (reddit reports field level problems in their bodies), so callers
        /// can explain what went wrong. Never throws.</summary>
        public static Task<AuthResult> PostAuthAsync(string url, string jsonBody,
            string authorization = null)
        {
            var tcs = new TaskCompletionSource<AuthResult>();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(new Uri(url, UriKind.Absolute));
                req.Method = "POST";
                req.UserAgent = BrowserUA;
                req.CookieContainer = Jar;
                req.AllowAutoRedirect = true;
                req.Accept = "application/json";
                req.ContentType = "application/json";
                if (!string.IsNullOrEmpty(authorization))
                {
                    TryHeader(req, "Authorization", authorization);
                }
                byte[] payload = Encoding.UTF8.GetBytes(jsonBody ?? "");
                TryHeader(req, "Accept-Language",
                    System.Globalization.CultureInfo.CurrentUICulture.Name + ",en;q=0.8");
                req.BeginGetRequestStream(ar =>
                {
                    try
                    {
                        var open = (HttpWebRequest)ar.AsyncState;
                        using (Stream stream = open.EndGetRequestStream(ar))
                        {
                            stream.Write(payload, 0, payload.Length);
                        }
                        open.BeginGetResponse(ar2 =>
                        {
                            var result = new AuthResult();
                            try
                            {
                                var pending = (HttpWebRequest)ar2.AsyncState;
                                using (var resp = (HttpWebResponse)pending.EndGetResponse(ar2))
                                {
                                    result.Status = (int)resp.StatusCode;
                                    result.Success = result.Status >= 200 && result.Status < 300;
                                    using (var reader = new StreamReader(resp.GetResponseStream()))
                                    {
                                        result.Body = reader.ReadToEnd();
                                    }
                                }
                            }
                            catch (WebException wex)
                            {
                                var resp = wex.Response as HttpWebResponse;
                                if (resp != null)
                                {
                                    result.Status = (int)resp.StatusCode;
                                    try
                                    {
                                        using (var reader = new StreamReader(resp.GetResponseStream()))
                                        {
                                            result.Body = reader.ReadToEnd();
                                        }
                                    }
                                    catch (Exception) { }
                                }
                                else
                                {
                                    result.Status = -1;
                                }
                            }
                            catch (Exception)
                            {
                                result.Status = -1;
                            }
                            SaveCookies();
                            tcs.SetResult(result);
                        }, open);
                    }
                    catch (Exception ex)
                    {
                        tcs.SetException(ex);
                    }
                }, req);
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
            return tcs.Task;
        }

        /// <summary>POSTs a urlencoded form exactly like the website's login
        /// form does: browser user agent, the session's cookies, and reddit's
        /// origin headers. Every cookie the reply sets is kept, so a
        /// successful login upgrades the guest session to the user's one.
        /// Error replies are returned too. Never throws.</summary>
        public static Task<AuthResult> PostFormAsync(string url, string formBody)
        {
            return PostFormAsync(url, formBody, null);
        }

        /// <summary>POSTs an authenticated Reddit API form with the session
        /// cookies and the modhash supplied by /api/me.json.</summary>
        public static Task<AuthResult> PostFormAsync(string url, string formBody, string modhash)
        {
            var tcs = new TaskCompletionSource<AuthResult>();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(new Uri(url, UriKind.Absolute));
                req.Method = "POST";
                req.UserAgent = BrowserUA;
                req.CookieContainer = Jar;
                req.AllowAutoRedirect = true;
                req.Accept = "*/*";
                req.ContentType = "application/x-www-form-urlencoded";
                TryHeader(req, "Origin", "https://www.reddit.com");
                TryHeader(req, "Referer", "https://www.reddit.com/");
                if (!string.IsNullOrEmpty(modhash))
                {
                    TryHeader(req, "X-Modhash", modhash);
                }
                byte[] payload = Encoding.UTF8.GetBytes(formBody ?? "");
                TryHeader(req, "Accept-Language",
                    System.Globalization.CultureInfo.CurrentUICulture.Name + ",en;q=0.8");
                req.BeginGetRequestStream(ar =>
                {
                    try
                    {
                        var open = (HttpWebRequest)ar.AsyncState;
                        using (Stream stream = open.EndGetRequestStream(ar))
                        {
                            stream.Write(payload, 0, payload.Length);
                        }
                        open.BeginGetResponse(ar2 =>
                        {
                            var result = new AuthResult();
                            try
                            {
                                var pending = (HttpWebRequest)ar2.AsyncState;
                                using (var resp = (HttpWebResponse)pending.EndGetResponse(ar2))
                                {
                                    result.Status = (int)resp.StatusCode;
                                    result.Success = result.Status >= 200 && result.Status < 300;
                                    using (var reader = new StreamReader(resp.GetResponseStream()))
                                    {
                                        result.Body = reader.ReadToEnd();
                                    }
                                }
                            }
                            catch (WebException wex)
                            {
                                var resp = wex.Response as HttpWebResponse;
                                if (resp != null)
                                {
                                    result.Status = (int)resp.StatusCode;
                                    try
                                    {
                                        using (var reader = new StreamReader(resp.GetResponseStream()))
                                        {
                                            result.Body = reader.ReadToEnd();
                                        }
                                    }
                                    catch (Exception) { }
                                }
                                else
                                {
                                    result.Status = -1;
                                }
                            }
                            catch (Exception)
                            {
                                result.Status = -1;
                            }
                            SaveCookies();
                            tcs.SetResult(result);
                        }, open);
                    }
                    catch (Exception ex)
                    {
                        tcs.SetException(ex);
                    }
                }, req);
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
            return tcs.Task;
        }

        /// <summary>GET or form-POST in the browser context: same user agent
        /// and cookie jar as the session calls, but without the reddit session
        /// machinery. The reCAPTCHA widget must run in exactly the same client
        /// context as the login request its token feeds, because tokens are
        /// bound to that context and reddit rejects mismatched ones. Never
        /// throws; returns null on failure.</summary>
        public static Task<string> RawAsync(string url, string formBodyOrNull)
        {
            var tcs = new TaskCompletionSource<string>();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(new Uri(url, UriKind.Absolute));
                req.Method = formBodyOrNull == null ? "GET" : "POST";
                req.UserAgent = BrowserUA;
                req.CookieContainer = Jar;
                req.AllowAutoRedirect = true;
                byte[] payload = formBodyOrNull == null
                    ? null
                    : Encoding.UTF8.GetBytes(formBodyOrNull);
                if (payload != null)
                {
                    req.ContentType = "application/x-www-form-urlencoded";
                }
                TryHeader(req, "Accept-Language",
                    System.Globalization.CultureInfo.CurrentUICulture.Name + ",en;q=0.8");
                Action<HttpWebRequest> send = null;
                send = r =>
                {
                    r.BeginGetResponse(ar =>
                    {
                        try
                        {
                            var pending = (HttpWebRequest)ar.AsyncState;
                            using (var resp = (HttpWebResponse)pending.EndGetResponse(ar))
                            using (var reader = new StreamReader(resp.GetResponseStream()))
                            {
                                tcs.SetResult(reader.ReadToEnd());
                            }
                        }
                        catch (Exception)
                        {
                            tcs.SetResult(null);
                        }
                        SaveCookies();
                    }, r);
                };
                if (payload == null)
                {
                    send(req);
                }
                else
                {
                    req.BeginGetRequestStream(ar =>
                    {
                        try
                        {
                            var open = (HttpWebRequest)ar.AsyncState;
                            using (Stream stream = open.EndGetRequestStream(ar))
                            {
                                stream.Write(payload, 0, payload.Length);
                            }
                            send(open);
                        }
                        catch (Exception)
                        {
                            tcs.SetResult(null);
                        }
                    }, req);
                }
            }
            catch (Exception)
            {
                tcs.SetResult(null);
            }
            return tcs.Task;
        }

        private static Task<string> RequestAsync(string url, string accept, string body)
        {
            var tcs = new TaskCompletionSource<string>();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(new Uri(url, UriKind.Absolute));
                req.Method = body == null ? "GET" : "POST";
                req.UserAgent = BrowserUA;
                req.CookieContainer = Jar;
                req.AllowAutoRedirect = true;
                req.Accept = accept;
                if (!string.IsNullOrEmpty(accept))
                {
                    req.Accept = accept;
                }
                else
                {
                    req.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
                }
                // browser-like navigation headers: the WAF fingerprints
                // requests that look like a real Chrome navigation and
                // challenges bare ones. Some headers are restricted on
                // Silverlight, hence the per-header try/catch.
                TryHeader(req, "Accept-Language",
                    System.Globalization.CultureInfo.CurrentUICulture.Name + ",en;q=0.8");
                TryHeader(req, "Upgrade-Insecure-Requests", "1");
                TryHeader(req, "Sec-Fetch-Dest", "document");
                TryHeader(req, "Sec-Fetch-Mode", "navigate");
                TryHeader(req, "Sec-Fetch-Site", "none");
                TryHeader(req, "Sec-Fetch-User", "?1");
                if (body != null)
                {
                    req.ContentType = "application/x-www-form-urlencoded";
                }
                req.BeginGetResponse(ar =>
                {
                    try
                    {
                        var req2 = (HttpWebRequest)ar.AsyncState;
                        using (var resp = (HttpWebResponse)req2.EndGetResponse(ar))
                        using (var reader = new StreamReader(resp.GetResponseStream()))
                        {
                            tcs.SetResult(reader.ReadToEnd());
                        }
                    }
                    catch (Exception ex)
                    {
                        tcs.SetException(ex);
                    }
                }, req);
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
            return tcs.Task;
        }

        // ------------------------------------------------------------ cookies

        private static bool HasCookie(string name)
        {
            try
            {
                foreach (Cookie c in Jar.GetCookies(new Uri("https://www.reddit.com")))
                {
                    if (c.Name == name && !string.IsNullOrEmpty(c.Value))
                    {
                        return true;
                    }
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        /// <summary>Attaches the current Reddit cookie jar to an HTTP request.
        /// Call EnsureAsync first so persisted cookies have been loaded.</summary>
        public static void AttachCookies(HttpWebRequest request)
        {
            if (request != null)
            {
                request.UserAgent = BrowserUA;
                request.CookieContainer = Jar;
            }
        }

        /// <summary>Value of a session cookie, or "" when it is absent.</summary>
        public static string GetCookie(string name)
        {
            try
            {
                foreach (Cookie c in Jar.GetCookies(new Uri("https://www.reddit.com")))
                {
                    if (c.Name == name)
                    {
                        return c.Value ?? "";
                    }
                }
            }
            catch (Exception)
            {
            }
            return "";
        }

        /// <summary>Copy of the current session cookies as name/value pairs.
        /// The sign-in page re-injects them so the web view and the app's HTTP
        /// calls share one identity.</summary>
        public static List<KeyValuePair<string, string>> SnapshotCookies()
        {
            var list = new List<KeyValuePair<string, string>>();
            try
            {
                foreach (Cookie c in Jar.GetCookies(new Uri("https://www.reddit.com")))
                {
                    if (!string.IsNullOrEmpty(c.Name) && !string.IsNullOrEmpty(c.Value))
                    {
                        list.Add(new KeyValuePair<string, string>(c.Name, c.Value));
                    }
                }
            }
            catch (Exception)
            {
            }
            return list;
        }

        private static void SaveCookies()
        {
            lock (Sync)
            {
                try
                {
                    var sb = new StringBuilder();
                    // save stamp first: restored cookies must expire (see LoadCookies)
                    sb.Append("#saved\t").Append(DateTime.UtcNow.Ticks).Append('\n');
                    foreach (Cookie c in Jar.GetCookies(new Uri("https://www.reddit.com")))
                    {
                        sb.Append(c.Name).Append('\t').Append(c.Value).Append('\n');
                    }
                    using (IsolatedStorageFile iso = IsolatedStorageFile.GetUserStoreForApplication())
                    {
                        using (var writer = new StreamWriter(new IsolatedStorageFileStream(CookieFile, FileMode.Create, iso)))
                        {
                            writer.Write(sb.ToString());
                        }
                    }
                    AppLog.D("cache", "web_cookies_saved", "web session cookies saved");
                }
                catch (Exception ex)
                {
                    AppLog.LogException("cache", "web_cookies_save", ex);
                }
            }
        }

        private static void LoadCookies()
        {
            try
            {
                using (IsolatedStorageFile iso = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!iso.FileExists(CookieFile))
                    {
                        return;
                    }
                    using (var reader = new StreamReader(new IsolatedStorageFileStream(CookieFile, FileMode.Open, iso)))
                    {
                        var lines = new List<string>();
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            lines.Add(line);
                        }
                        long savedTicks = 0;
                        foreach (string entry in lines)
                        {
                            int tab = entry.IndexOf('\t');
                            if (tab > 0 && entry.Substring(0, tab) == "#saved")
                            {
                                long.TryParse(entry.Substring(tab + 1), out savedTicks);
                            }
                        }
                        // Expire restored cookies: without this an old token_v2
                        // counts as a valid session forever. Files written by
                        // older versions carry no stamp and are treated as expired.
                        if (savedTicks <= 0 ||
                            DateTime.UtcNow - new DateTime(savedTicks, DateTimeKind.Utc) > SessionMaxAge)
                        {
                            AppLog.D("cache", "web_cookies_expired", "saved web session expired, discarding");
                            return;
                        }
                        foreach (string entry in lines)
                        {
                            int tab = entry.IndexOf('\t');
                            if (tab <= 0 || entry.Substring(0, tab) == "#saved")
                            {
                                continue;
                            }
                            var cookie = new Cookie(entry.Substring(0, tab), entry.Substring(tab + 1), "/", ".reddit.com");
                            Jar.Add(new Uri("https://www.reddit.com"), cookie);
                        }
                    }
                    AppLog.D("cache", "web_cookies_loaded", "web session cookies restored");
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("cache", "web_cookies_load", ex);
            }
        }

        private static string MatchValue(string text, string pattern)
        {
            Match m = Regex.Match(text, pattern);
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}