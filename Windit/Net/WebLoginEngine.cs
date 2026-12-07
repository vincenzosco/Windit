using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Windit.Json;
using Windit.Logging;
using Windit.Util;

namespace Windit.Net
{
    /// <summary>
    /// Signs in through reddit's real web login, without any OAuth app
    /// registration. Two halves:
    ///
    /// 1. A CAPTCHA-ONLY view (the in-app web view): it opens a tiny reddit
    ///    text page (robots.txt - real reddit origin and cookies, but no
    ///    Content-Security-Policy to block scripts and no document.domain to
    ///    break document.open), replaces the document with a minimal page,
    ///    and runs Google's real reCAPTCHA Enterprise widget there in its own
    ///    box. The widget issues a token bound to the reddit origin (bare
    ///    HTTP token requests are refused with "INVALID"; the widget must
    ///    really execute). If Google asks for a challenge it appears inside
    ///    that view and the user solves it there - nowhere else. Credentials
    ///    never touch JavaScript; they stay in the app's native form.
    ///
    /// 2. Server side (PostLoginAsync, our own HTTP stack): the login form
    ///    goes to /svc/shreddit/account/login exactly as the website sends it
    ///    (form POST + widget token + csrf token). A successful reply sets the
    ///    reddit_session cookie, which is swapped for an API access token at
    ///    /auth/v2/oauth/access-token/session using the Android app's public
    ///    client id. No tokens to create, no app to register.
    ///
    /// The page reports back through window.__winditResult (a JSON string)
    /// polled by the caller with one eval call.
    /// </summary>
    public static class WebLoginEngine
    {
        /// <summary>Document origin for the captcha page. It must look like
        /// reddit to the widget, whose tokens carry the origin they were
        /// issued from.</summary>
        public const string PageOrigin = "https://www.reddit.com/";

        /// <summary>Where the captcha view starts: a tiny reddit text page.
        /// Same reddit origin and cookies as reddit's own pages, but it has
        /// no Content-Security-Policy (which would block the widget script)
        /// and no document.domain (which makes document.open throw), so the
        /// document can be taken over by the captcha page.</summary>
        public const string StartUrl = "https://www.reddit.com/robots.txt";

        /// <summary>reddit's own web login site key (public by design).</summary>
        private const string SiteKey = "6LfirrMoAAAAAHZOipvza4kpp_VtTwLNuXVwURNQ";

        /// <summary>The action reddit's login page signs its tokens with.</summary>
        private const string LoginAction = "v1/web/login_with_password";

        /// <summary>Base64("ohXpoqrZYub1kg:") - the Android app's public client
        /// id, accepted by the token exchange as client authentication.</summary>
        private const string ClientBasic = "b2hYcG9xclpZdWIxa2c6";

        /// <summary>Scopes the API token is asked for (the set the Android
        /// app uses).</summary>
        private const string Scopes =
            "identity read edit vote save subscribe report mysubwindits history submit";

        private const string LoginPostUrl =
            "https://www.reddit.com/svc/shreddit/account/login";
        private const string TokenUrl =
            "https://www.reddit.com/auth/v2/oauth/access-token/session";
        private const string MeUrl = "https://www.reddit.com/api/me.json";

        // ------------------------------------------------------------ page

        /// <summary>
        /// The captcha page shown in the view: a title, one line of text and
        /// the widget's own box. Nothing else - the credentials live in the
        /// app's native form and are posted by the app itself.
        /// </summary>
        public static string BuildCaptchaHtml()
        {
            return
                "<!DOCTYPE html><html><head><meta charset=\"utf-8\">" +
                "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
                "<style>" +
                "body{margin:0;background:#fff;color:#1a1a1b;" +
                "font-family:'Segoe UI',sans-serif}" +
                "#wrap{padding:14px}" +
                "h1{font-size:17px;margin:0 0 6px}" +
                "p{margin:0 0 12px;color:#5f6368;font-size:13px;line-height:1.4}" +
                "#cap{min-height:70px}" +
                "#windit_status{margin-top:10px;color:#7c7c7c;font-size:12px;min-height:14px}" +
                "</style></head><body><div id=\"wrap\">" +
                "<h1>" + HtmlEscape(L10n.T("str_login_captcha_title")) + "</h1>" +
                "<p>" + HtmlEscape(L10n.T("str_login_captcha_hint")) + "</p>" +
                "<div id=\"cap\"></div>" +
                "<div id=\"windit_status\"></div>" +
                "</div></body></html>";
        }

        /// <summary>
        /// JS that seeds the page's cookie jar with the app's web session
        /// cookies, so the page context and the HTTP login share one identity.
        /// Each entry is "name=value"; the first '=' splits them.
        /// </summary>
        public static string BuildCookieScript(IEnumerable<KeyValuePair<string, string>> cookies)
        {
            var sb = new StringBuilder();
            sb.Append("(function(){try{var a=[");
            bool first = true;
            if (cookies != null)
            {
                foreach (var kv in cookies)
                {
                    if (string.IsNullOrEmpty(kv.Key) || kv.Value == null)
                    {
                        continue;
                    }
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    sb.Append(JsonString(kv.Key + "=" + kv.Value));
                }
            }
            sb.Append("];for(var i=0;i<a.length;i++){var j=a[i].indexOf('=');" +
                "var n=a[i].slice(0,j);var v=a[i].slice(j+1);" +
                "document.cookie=n+'='+v+'; path=/; domain=.reddit.com';" +
                "document.cookie=n+'='+v+'; path=/';}" +
                "return 'ok';}catch(e){return 'err';}})();");
            return sb.ToString();
        }

        /// <summary>
        /// JS evaluated once after the captcha page loads: mounts the real
        /// reCAPTCHA Enterprise widget into its own box and prepares the token
        /// request. No reddit request is made from the page - the app performs
        /// the login itself once the token exists.
        /// </summary>
        public static string BuildBootstrapScript()
        {
            return
                "(function () {" +
                "  if (window.__winditBoot) { return 'ok'; }" +
                "  window.__winditBoot = true;" +
                "  window.__winditResult = '';" +
                "  window.__winditReady = false;" +
                "  window.__winditWidget = -1;" +
                "  function status(t) {" +
                "    var el = document.getElementById('windit_status');" +
                "    if (el) { el.textContent = t; }" +
                "  }" +
                "  window.__winditStatus = status;" +
                "  function finish(obj) {" +
                "    window.__winditResult = JSON.stringify(obj);" +
                "  }" +
                "  window.__winditFinish = finish;" +
                "  window.__winditGetToken = function () {" +
                "    window.__winditResult = '';" +
                "    if (!(window.grecaptcha && window.grecaptcha.enterprise &&" +
                "          window.__winditWidget >= 0)) {" +
                "      finish({ ok: false, error: 'captcha_load' }); return;" +
                "    }" +
                "    window.grecaptcha.enterprise.ready(function () {" +
                "      window.grecaptcha.enterprise.execute(window.__winditWidget," +
                "        { action: '" + LoginAction + "' }).then(function (tok) {" +
                "        finish({ ok: true, token: tok });" +
                "      }, function () { finish({ ok: false, error: 'captcha' }); });" +
                "    }, function () { finish({ ok: false, error: 'captcha' }); });" +
                "  };" +
                "  try {" +
                "    var s = document.createElement('script');" +
                "    s.src = 'https://www.google.com/recaptcha/enterprise.js?render=explicit';" +
                "    s.onload = function () {" +
                "      try {" +
                "        window.__winditWidget = window.grecaptcha.enterprise.render('cap'," +
                "          { sitekey: '" + SiteKey + "' });" +
                "        window.__winditReady = true;" +
                "        status('');" +
                "      } catch (e) { finish({ ok: false, error: 'captcha_load' }); }" +
                "    };" +
                "    s.onerror = function () { finish({ ok: false, error: 'captcha_load' }); };" +
                "    document.head.appendChild(s);" +
                "  } catch (e) { finish({ ok: false, error: 'captcha_load' }); }" +
                "  return 'ok';" +
                "})();";
        }

        /// <summary>
        /// JS that replaces whatever the web view downloaded with the captcha
        /// page. document.open keeps the document's origin and cookies, so the
        /// page sits on reddit.com with no trace of reddit's own HTML. If
        /// document.open is refused, a plain document.write (which opens the
        /// document implicitly) is tried instead.
        /// </summary>
        public static string BuildWriteScript()
        {
            return
                "(function(){var h=" + JsonString(BuildCaptchaHtml()) + ";" +
                "try{document.open();document.write(h);document.close();}" +
                "catch(e){try{document.write(h);document.close();}" +
                "catch(e2){return 'fail:'+((e2&&e2.message)||'write');}}" +
                "return 'ok';})()";
        }

        /// <summary>
        /// JS that asks the mounted widget for a fresh token. The token lands
        /// in window.__winditResult; if Google wants a challenge the widget
        /// shows it inside its own box and the call resolves when the user
        /// has solved it.
        /// </summary>
        public static string BuildTokenScript()
        {
            return
                "(function(){if(!window.__winditBoot){return 'not-ready';}" +
                "window.__winditGetToken();return 'ok';})()";
        }

        // ------------------------------------------------------------ result

        /// <summary>What the page reported about the widget.</summary>
        public sealed class Result
        {
            public bool Ok { get; set; }
            public string Error { get; set; }
            public string Token { get; set; }
        }

        /// <summary>Parses the window.__winditResult JSON reported by the page.
        /// Returns null when the text is not a complete result yet.</summary>
        public static Result ParseResult(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            try
            {
                object parsed = MiniJson.Parse(json);
                var map = parsed as Dictionary<string, object>;
                if (map == null)
                {
                    return null;
                }
                object ok;
                map.TryGetValue("ok", out ok);
                bool okFlag = ok is bool && (bool)ok;
                if (okFlag)
                {
                    object token;
                    map.TryGetValue("token", out token);
                    string tok = token as string;
                    if (string.IsNullOrEmpty(tok))
                    {
                        return null;
                    }
                    return new Result { Ok = true, Token = tok };
                }
                object err;
                map.TryGetValue("error", out err);
                string error = err as string;
                if (string.IsNullOrEmpty(error))
                {
                    return null;
                }
                return new Result { Ok = false, Error = error };
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------ server side

        /// <summary>Outcome of the server-side half of the sign-in.</summary>
        public sealed class LoginOutcome
        {
            public bool Ok { get; set; }
            /// <summary>Machine code: credentials, 2fa, captcha, interaction,
            /// ratelimit, token, network, or httpNNN.</summary>
            public string Error { get; set; }
            public string Username { get; set; }
        }

        /// <summary>
        /// Sends the login the way the website does - form POST with the widget
        /// token and the session's csrf token - then swaps the session cookie
        /// for an API access token and stores both. Runs on the app's own HTTP
        /// stack, which the anti-bot layer accepts. Never throws.
        /// </summary>
        public static async Task<LoginOutcome> PostLoginAsync(string username, string password, string widgetToken)
        {
            var outcome = new LoginOutcome();
            try
            {
                string csrf = WebSession.GetCookie("csrf_token");
                var form = new StringBuilder();
                form.Append("username=").Append(FormEncode(username));
                form.Append("&password=").Append(FormEncode(password));
                form.Append("&otp=");
                form.Append("&recaptcha_token=").Append(FormEncode(widgetToken));
                form.Append("&recaptcha_action=").Append(FormEncode(LoginAction));
                form.Append("&recaptcha_use_checkbox=false");
                form.Append("&csrf_token=").Append(FormEncode(csrf));

                WebSession.AuthResult reply =
                    await WebSession.PostFormAsync(LoginPostUrl, form.ToString());
                AppLog.D("auth", "web_login_post", "status=" + reply.Status +
                    " body.len=" + (reply.Body == null ? 0 : reply.Body.Length));

                if (!reply.Success)
                {
                    outcome.Error = ClassifyLoginError(reply.Body, reply.Status);
                    return outcome;
                }

                // The reply set reddit_session. Swap it for an API token like
                // the official app does, using its public client id.
                string scopesJson = BuildScopesJson();
                WebSession.AuthResult exchanged = await WebSession.PostAuthAsync(
                    TokenUrl, scopesJson, "Basic " + ClientBasic);
                AppLog.D("auth", "web_login_token", "status=" + exchanged.Status);
                string token = ExtractJsonString(exchanged.Body, "access_token");
                if (string.IsNullOrEmpty(token))
                {
                    token = ExtractJsonString(exchanged.Body, "token");
                }
                int expires = ExtractJsonInt(exchanged.Body, "expires_in", 3600);
                if (string.IsNullOrEmpty(token))
                {
                    outcome.Error = "token";
                    return outcome;
                }

                // Account name: the API reads it from the same session.
                string me = await WebSession.RawAsync(MeUrl, null);
                string name = ExtractJsonString(me, "name");
                if (string.IsNullOrEmpty(name))
                {
                    name = username;
                }

                if (!AuthService.AdoptWebLogin(token, expires, name))
                {
                    outcome.Error = "token";
                    return outcome;
                }
                outcome.Ok = true;
                outcome.Username = name ?? username;
                AppLog.I("auth", "web_login_done", "session adopted as u/" + outcome.Username);
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_post", ex);
                outcome.Error = "network";
            }
            return outcome;
        }

        /// <summary>Maps an error reply to a small machine code the UI turns
        /// into a localized message.</summary>
        private static string ClassifyLoginError(string body, int status)
        {
            string b = body ?? "";
            if (b.Contains("two_factor"))
            {
                return "2fa";
            }
            if (b.Contains("user-interaction") || b.Contains("user_interaction"))
            {
                return "interaction";
            }
            if (b.Contains("recaptcha_token") || b.Contains("RECAPTCHA"))
            {
                return "captcha";
            }
            if (b.Contains("USERNAME_DOES_NOT_EXIST") || b.Contains("INVALID_CREDENTIALS") ||
                b.Contains("WRONG_PASSWORD") || b.Contains("Invalid email or password") ||
                b.Contains("name=\"password\""))
            {
                return "credentials";
            }
            if (b.Contains("RATELIMIT") || b.Contains("ratelimit"))
            {
                return "ratelimit";
            }
            return "http" + status.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The scopes array as a JSON body for the token exchange.</summary>
        private static string BuildScopesJson()
        {
            var sb = new StringBuilder("{\"scopes\":[");
            string[] parts = Scopes.Split(' ');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }
                sb.Append(JsonString(parts[i]));
            }
            return sb.Append("]}").ToString();
        }

        /// <summary>First string value for a key in a flat-ish JSON body.</summary>
        private static string ExtractJsonString(string body, string key)
        {
            if (string.IsNullOrEmpty(body))
            {
                return null;
            }
            string needle = "\"" + key + "\":\"";
            int at = body.IndexOf(needle, StringComparison.Ordinal);
            if (at < 0)
            {
                return null;
            }
            int start = at + needle.Length;
            var sb = new StringBuilder();
            for (int i = start; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '\\' && i + 1 < body.Length)
                {
                    sb.Append(body[i + 1]);
                    i++;
                }
                else if (c == '"')
                {
                    break;
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        /// <summary>First integer value for a key in a JSON body.</summary>
        private static int ExtractJsonInt(string body, string key, int fallback)
        {
            if (string.IsNullOrEmpty(body))
            {
                return fallback;
            }
            string needle = "\"" + key + "\":";
            int at = body.IndexOf(needle, StringComparison.Ordinal);
            if (at < 0)
            {
                return fallback;
            }
            int i = at + needle.Length;
            int value;
            if (int.TryParse(body.Substring(i).TrimStart().Split(',')[0].Trim().Trim('"'),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return value > 0 ? value : fallback;
            }
            return fallback;
        }

        /// <summary>Percent-encodes one form field value.</summary>
        private static string FormEncode(string value)
        {
            return Uri.EscapeDataString(value ?? "");
        }

        /// <summary>Escapes a string for embedding in a JS single call.</summary>
        private static string JsonString(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\')
                {
                    sb.Append('\\').Append(c);
                }
                else if (c < 0x20)
                {
                    sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>Escapes text for HTML element content.</summary>
        private static string HtmlEscape(string value)
        {
            return (value ?? "")
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;");
        }
    }
}