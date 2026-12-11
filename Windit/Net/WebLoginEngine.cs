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
    /// registration.
    ///
    /// The captcha cannot run on the phone: Google's reCAPTCHA script is
    /// modern ES6 and no Windows Phone 8.1 browser engine (IE11 or the
    /// WebKit bridge) can parse it. So the token is minted on a PC with a
    /// real browser (see tools/pc-login - a bookmarklet on a reddit page)
    /// and pasted into the app. The token is bound to the reddit origin,
    /// not to a device, so the app can use it directly.
    ///
    /// The login itself runs on the app's own HTTP stack, exactly as the
    /// website sends it: form POST to /svc/shreddit/account/login with the
    /// widget token, the session's csrf token and the credentials from the
    /// native form. A successful reply sets the reddit_session cookie, which
    /// is swapped for an API access token at
    /// /auth/v2/oauth/access-token/session using the Android app's public
    /// client id. No tokens to create, no app to register.
    /// </summary>
    public static class WebLoginEngine
    {
        /// <summary>The action reddit's login page signs its tokens with. The
        /// PC bookmarklet must mint the token with the same action.</summary>
        public const string LoginAction = "v1/web/login_with_password";

        /// <summary>Base64("ohXpoqrZYub1kg:") - the Android app's public client
        /// id, accepted by the token exchange as client authentication.</summary>
        private const string ClientBasic = "b2hYcG9xclpZdWIxa2c6";

        /// <summary>Scopes the API token is asked for (the set the Android
        /// app uses).</summary>
        private const string Scopes =
            "identity read edit vote save subscribe report mysubreddits history submit";

        private const string LoginPostUrl =
            "https://www.reddit.com/svc/shreddit/account/login";
        private const string TokenUrl =
            "https://www.reddit.com/auth/v2/oauth/access-token/session";
        private const string MeUrl = "https://www.reddit.com/api/me.json";

        /// <summary>
        /// True when the pasted code is an already-exchanged API access token
        /// (the PC companion can do the whole login and hand over the token)
        /// rather than a widget token for the login form below. Reddit access
        /// tokens are JWT-shaped ("eyJ..."); widget tokens are not.
        /// </summary>
        public static bool IsAccessToken(string code)
        {
            return !string.IsNullOrEmpty(code) && code.StartsWith("eyJ", StringComparison.Ordinal);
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
                // Sign-out clears the local cookie jar. Re-establish Reddit's
                // anonymous web session before reading CSRF and posting login.
                if (!await WebSession.EnsureAsync())
                {
                    outcome.Error = "network";
                    return outcome;
                }
                string csrf = WebSession.GetCookie("csrf_token");
                if (string.IsNullOrEmpty(csrf))
                {
                    outcome.Error = "network";
                    AppLog.W("auth", "web_login_csrf_missing", "login refused because the session has no CSRF token");
                    return outcome;
                }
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
                    " body.len=" + (reply.Body == null ? 0 : reply.Body.Length) +
                    " body=" + Head(reply.Body));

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
                AppLog.D("auth", "web_login_token", "status=" + exchanged.Status +
                    " body=" + Head(exchanged.Body));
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

                // Account name: read it from the same web session. The reply
                // nests it under data.name; data.subreddit carries the profile
                // display name as a second chance.
                string me = await WebSession.RawAsync(MeUrl, null);
                AppLog.D("auth", "me_fetch", "len=" + (me == null ? 0 : me.Length) +
                    " head=" + Head(me));
                string name = null;
                try
                {
                    object parsed = MiniJson.Parse(me ?? "");
                    name = J.Str(parsed, "data.name", null);
                    if (string.IsNullOrEmpty(name))
                    {
                        string prefixed = J.Str(parsed, "data.subreddit.display_name_prefixed", null);
                        if (!string.IsNullOrEmpty(prefixed))
                        {
                            name = prefixed.StartsWith("u/", StringComparison.OrdinalIgnoreCase)
                                ? prefixed.Substring(2)
                                : prefixed;
                        }
                    }
                }
                catch (Exception meEx)
                {
                    AppLog.W("auth", "me_fetch", "parse failed: " + meEx.Message);
                }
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
                // reddit tags several failures this way. The password alert
                // means the token was fine and the credentials were not.
                return b.Contains("name=\"password\"") ? "credentials" : "interaction";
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

        /// <summary>Short head of a response body for logging, with any
        /// credential values replaced by *** first.</summary>
        private static string Head(string body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return "";
            }
            string s = body.Length <= 220 ? body : body.Substring(0, 220) + "...";
            foreach (string key in new[] { "\"access_token\":\"", "\"refresh_token\":\"", "\"token\":\"" })
            {
                int i = s.IndexOf(key, StringComparison.Ordinal);
                if (i >= 0)
                {
                    int v = i + key.Length;
                    int end = s.IndexOf('"', v);
                    if (end > v)
                    {
                        s = s.Substring(0, v) + "***" + s.Substring(end);
                    }
                }
            }
            return s;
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
    }
}
