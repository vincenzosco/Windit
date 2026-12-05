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

        private static readonly CookieContainer Jar = new CookieContainer();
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
                if (_ready)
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
                bool ok = HasCookie("token_v2") || (after != null && after.IndexOf("js_challenge") < 0);
                if (ok)
                {
                    _ready = true;
                    SaveCookies();
                    AppLog.I("net", "web_session_ok", "guest web session established");
                }
                else
                {
                    AppLog.W("net", "web_session_failed", "challenge solution rejected");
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
            return await RequestAsync(url, accept, null);
        }

        // ------------------------------------------------------------ request

        private static Task<string> GetStringAsync(string url)
        {
            return RequestAsync(url, null, null);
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

        private static void SaveCookies()
        {
            try
            {
                var sb = new StringBuilder();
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
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            int tab = line.IndexOf('\t');
                            if (tab <= 0)
                            {
                                continue;
                            }
                            var cookie = new Cookie(line.Substring(0, tab), line.Substring(tab + 1), "/", ".reddit.com");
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