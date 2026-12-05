using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.IsolatedStorage;
using System.Threading.Tasks;
using Windit.Json;
using Windit.Logging;

namespace Windit.Net
{
    /// <summary>
    /// Windit OAuth for installed apps.
    ///
    /// Register an app at https://www.reddit.com/prefs/apps (type "installed app")
    /// and paste the client id into the app settings. Installed apps have no
    /// client secret: Basic auth is base64(clientId + ":").
    ///
    /// Two flows:
    ///  - installed_client grant: read-only token without any user login,
    ///    used as soon as a feed is opened;
    ///  - authorization_code grant with the in-app WebBrowser: full account
    ///    access (vote, save, submit, subscribe...).
    ///
    /// Tokens live in IsolatedStorageSettings and are refreshed transparently.
    /// </summary>
    public static class AuthService
    {
        public const string DefaultRedirectUri = "https://www.reddit.com/mobile";
        public const string Scopes = "identity read edit vote save subscribe report mysubwindits history submit";

        /// <summary>OAuth client of the official reddit Android app (verified
        /// live against www.reddit.com/api/v1/access_token). Used when no custom
        /// client id is configured, so the user never has to register an app or
        /// create any token — username/email + password are enough.</summary>
        public const string AndroidClientId = "ohXpoqrZYub1kg";

        private const string KeyAccessToken = "auth.access_token";
        private const string KeyRefreshToken = "auth.refresh_token";
        private const string KeyExpiresUtc = "auth.expires_utc";
        private const string KeyTokenType = "auth.token_type";
        private const string KeyUsername = "auth.username";
        private const string KeyDeviceId = "auth.device_id";

        private static readonly object Gate = new object();

        // ------------------------------------------------------------ state

        public static string ClientId
        {
            get
            {
                string id = Windit.Services.SettingsService.ClientId;
                return string.IsNullOrEmpty(id) ? AndroidClientId : id;
            }
        }

        public static bool HasUser
        {
            get
            {
                object value;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(KeyUsername, out value) && value is string && ((string)value).Length > 0;
            }
        }

        public static string Username
        {
            get
            {
                object value;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(KeyUsername, out value) ? value as string : null;
            }
        }

        public static string DeviceId
        {
            get
            {
                var settings = IsolatedStorageSettings.ApplicationSettings;
                object value;
                if (settings.TryGetValue(KeyDeviceId, out value) && value is string && ((string)value).Length > 0)
                {
                    return (string)value;
                }
                string fresh = Guid.NewGuid().ToString("N");
                settings[KeyDeviceId] = fresh;
                settings.Save();
                return fresh;
            }
        }

        private static string AccessToken
        {
            get
            {
                object value;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(KeyAccessToken, out value) ? value as string : null;
            }
        }

        private static DateTime ExpiresUtc
        {
            get
            {
                object value;
                if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(KeyExpiresUtc, out value) && value is long)
                {
                    return new DateTime((long)value, DateTimeKind.Utc);
                }
                return DateTime.MinValue;
            }
        }

        // ------------------------------------------------------------ tokens

        /// <summary>Returns a valid access token (guest or user), refreshing or
        /// requesting one when needed.</summary>
        public static async Task<string> EnsureTokenAsync()
        {
            string token = AccessToken;
            if (!string.IsNullOrEmpty(token) && DateTime.UtcNow < ExpiresUtc.AddSeconds(-60))
            {
                return token;
            }

            string refresh = null;
            object value;
            if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(KeyRefreshToken, out value))
            {
                refresh = value as string;
            }

            HttpResult result = null;
            if (!string.IsNullOrEmpty(refresh))
            {
                AppLog.I("auth", "token_refresh", "refreshing access token");
                result = await RequestTokenAsync("refresh_token=" + Uri.EscapeDataString(refresh));
                if (!result.IsSuccess && (result.Status == 400 || result.Status == 401))
                {
                    // The refresh grant was rejected (revoked, expired or the
                    // password changed): drop the dead credentials so later
                    // calls stop retrying the doomed refresh forever, and fall
                    // back to the installed_client guest grant below. Transient
                    // failures (transport error, 5xx) keep the refresh token.
                    AppLog.W("auth", "token_refresh_dead", "refresh token rejected (status " + result.Status + "), clearing stored tokens");
                    ClearStoredTokens();
                    result = null;
                }
            }
            if (result == null)
            {
                AppLog.I("auth", "token_guest", "requesting installed_client token");
                result = await RequestTokenAsync(
                    "grant_type=" + Uri.EscapeDataString("https://oauth.reddit.com/grants/installed_client") +
                    "&device_id=" + Uri.EscapeDataString(DeviceId) +
                    "&scope=read");
            }

            if (result.IsSuccess)
            {
                StoreToken(result.Body);
                return AccessToken;
            }

            AppLog.W("auth", "token_failed", "token request failed, continuing anonymously");
            return null;
        }

        /// <summary>Builds the browser URL for the user login flow.</summary>
        public static string BuildAuthorizeUrl(string state)
        {
            return "https://www.reddit.com/api/v1/authorize" +
                   "?client_id=" + Uri.EscapeDataString(ClientId ?? "") +
                   "&response_type=code" +
                   "&state=" + Uri.EscapeDataString(state ?? "winditwp81") +
                   "&redirect_uri=" + Uri.EscapeDataString(Windit.Services.SettingsService.RedirectUri) +
                   "&duration=permanent" +
                   "&scope=" + Uri.EscapeDataString(Scopes);
        }

        /// <summary>Exchanges the ?code=... from the redirect for tokens.</summary>
        public static async Task<bool> ExchangeCodeAsync(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return false;
            }
            AppLog.I("auth", "code_exchange", "exchanging authorization code");
            HttpResult result = await RequestTokenAsync(
                "grant_type=authorization_code" +
                "&code=" + Uri.EscapeDataString(code) +
                "&redirect_uri=" + Uri.EscapeDataString(Windit.Services.SettingsService.RedirectUri));
            if (!result.IsSuccess)
            {
                AppLog.E("auth", "code_exchange_failed", "status " + result.Status);
                return false;
            }
            if (!StoreToken(result.Body))
            {
                return false;
            }
            await LoadUsernameAsync();
            if (!HasUser)
            {
                // Identity lookup failed after the tokens were stored: roll
                // back so the app is never left half-authenticated (every call
                // would carry the user's Bearer token while the UI shows logged out).
                AppLog.W("auth", "code_exchange_failed", "identity lookup failed, rolling back stored tokens");
                ClearStoredTokens();
                return false;
            }
            return true;
        }

        /// <summary>Password login through the same reddit auth endpoint the
        /// official Android app and the reddit login page use
        /// (www.reddit.com/auth/v2/login/password). No OAuth app registration is
        /// needed: the user only types username (or email) and password. A
        /// successful reply upgrades the guest web session into the user's one.
        /// Returns null on success, a localized error message otherwise.</summary>
        public static async Task<string> LoginWithPasswordAsync(string username, string password)
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                return Windit.Util.L10n.T("str_login_missing");
            }
            AppLog.I("auth", "login_password", "password login for " + username);

            // The auth service refuses a password attempt without a valid
            // reCAPTCHA token, exactly as it does for the official clients.
            string captcha = await Recaptcha.GetTokenAsync("login");
            if (string.IsNullOrEmpty(captcha))
            {
                return Windit.Util.L10n.Format("str_login_failed", "captcha");
            }

            string json =
                "{\"identifier\":" + JsonString(username) +
                ",\"password\":" + JsonString(password) +
                ",\"app_name\":\"android\"" +
                ",\"recaptcha_token\":" + JsonString(captcha) +
                ",\"recaptcha_action\":\"login\"}";
            WebSession.AuthResult result = await WebSession.PostAuthAsync(
                "https://www.reddit.com/auth/v2/login/password", json);

            if (!result.Success)
            {
                string body = result.Body ?? "";
                AppLog.W("auth", "login_password_failed",
                    "status " + result.Status + " " +
                    body.Substring(0, Math.Min(160, body.Length)));
                if (body.IndexOf("two_factor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (body.IndexOf("otp", StringComparison.OrdinalIgnoreCase) >= 0 &&
                     body.IndexOf("DOES_NOT_EXIST", StringComparison.OrdinalIgnoreCase) < 0))
                {
                    return Windit.Util.L10n.T("str_login_2fa");
                }
                if (body.IndexOf("captcha", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return Windit.Util.L10n.Format("str_login_failed", "captcha");
                }
                // wrong username, wrong password and friends all land here
                return Windit.Util.L10n.T("str_login_bad_credentials");
            }

            // The login reply carries Set-Cookie for the account session, so
            // the web feeds, comment pages and vote calls now run as the
            // logged-in user. Read the account name back through that session.
            string name = await LoadWebUsernameAsync();
            if (string.IsNullOrEmpty(name))
            {
                name = username;
            }
            var settings = IsolatedStorageSettings.ApplicationSettings;
            settings[KeyUsername] = name;
            settings.Save();
            AppLog.I("auth", "login_ok", "logged in as u/" + name);

            // Best effort: swap the session for an API access token so the
            // JSON API calls keep using Bearer auth like before.
            await ExchangeSessionTokenAsync();
            return null;
        }

        /// <summary>Reads the account name from the authenticated web session
        /// (the classic /api/me.json answers for any logged-in cookie session).
        /// Returns null when the session cannot identify the user.</summary>
        private static async Task<string> LoadWebUsernameAsync()
        {
            try
            {
                string body = await WebSession.GetAsync(
                    "https://www.reddit.com/api/me.json", "application/json");
                object parsed = MiniJson.Parse(body ?? "{}");
                var root = parsed as Dictionary<string, object>;
                object dataObj;
                object name;
                if (root != null && root.TryGetValue("data", out dataObj))
                {
                    var data = dataObj as Dictionary<string, object>;
                    if (data != null && data.TryGetValue("name", out name))
                    {
                        return name as string;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login_username_failed", ex);
            }
            return null;
        }

        /// <summary>Best effort: exchanges the authenticated web session for an
        /// API access token (the same call the official app runs right after
        /// login). The web calls work without it, so failures are only logged.</summary>
        private static async Task ExchangeSessionTokenAsync()
        {
            try
            {
                var sb = new System.Text.StringBuilder("{\"scopes\":[");
                bool first = true;
                foreach (string part in Scopes.Split(' '))
                {
                    if (part.Length == 0)
                    {
                        continue;
                    }
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    sb.Append(JsonString(part));
                }
                sb.Append("]}");
                WebSession.AuthResult result = await WebSession.PostAuthAsync(
                    "https://www.reddit.com/auth/v2/oauth/access-token/session", sb.ToString());
                if (result.Success && StoreToken(result.Body))
                {
                    AppLog.I("auth", "login_token_ok", "session exchanged for an api access token");
                }
                else
                {
                    AppLog.D("auth", "login_token_skip",
                        "session token exchange unavailable (status " + result.Status + ")");
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login_token_error", ex);
            }
        }

        /// <summary>Escapes a string for embedding in a JSON request body.</summary>
        private static string JsonString(string value)
        {
            var sb = new System.Text.StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\')
                {
                    sb.Append('\\').Append(c);
                }
                else if (c < 0x20)
                {
                    sb.Append("\\u").Append(((int)c).ToString("x4"));
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.Append('"').ToString();
        }

        public static void SignOut()
        {
            var settings = IsolatedStorageSettings.ApplicationSettings;
            settings.Remove(KeyAccessToken);
            settings.Remove(KeyRefreshToken);
            settings.Remove(KeyExpiresUtc);
            settings.Remove(KeyUsername);
            settings.Save();
            // Purge the offline cache too: cached feeds are personalized per
            // account and must not leak to the next user of this device.
            Windit.Services.CacheService.Clear();
            AppLog.I("auth", "sign_out", "user signed out");
        }

        // ------------------------------------------------------------ internals

        private static async Task<HttpResult> RequestTokenAsync(string formBody)
        {
            // script apps authenticate with client id AND secret; installed
            // apps have no secret (Basic = base64(id + ":"))
            string secret = Windit.Services.SettingsService.ClientSecret;
            string basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                (ClientId ?? "") + ":" + (secret ?? "")));
            var headers = new Dictionary<string, string>();
            headers["Authorization"] = "Basic " + basic;
            return await HttpService.PostFormAsync("https://www.reddit.com/api/v1/access_token", formBody, headers);
        }

        /// <summary>Removes the stored tokens and username, rolling back a
        /// partially completed login or a dead refresh grant.</summary>
        private static void ClearStoredTokens()
        {
            var settings = IsolatedStorageSettings.ApplicationSettings;
            settings.Remove(KeyAccessToken);
            settings.Remove(KeyRefreshToken);
            settings.Remove(KeyExpiresUtc);
            settings.Remove(KeyUsername);
            settings.Save();
        }

        private static bool StoreToken(string body)
        {
            try
            {
                object parsed = MiniJson.Parse(body);
                string access = J.Str(parsed, "access_token", null);
                if (string.IsNullOrEmpty(access))
                {
                    string err = J.Str(parsed, "error", "?");
                    string desc = J.Str(parsed, "error_description", "");
                    AppLog.W("auth", "token_missing", "no access_token in response: " + err + " " + desc);
                    return false;
                }
                double expiresIn = J.Num(parsed, "expires_in", 3600);
                string refresh = J.Str(parsed, "refresh_token", null);
                var settings = IsolatedStorageSettings.ApplicationSettings;
                settings[KeyAccessToken] = access;
                settings[KeyExpiresUtc] = DateTime.UtcNow.AddSeconds(expiresIn).Ticks;
                settings[KeyTokenType] = J.Str(parsed, "token_type", "bearer");
                if (!string.IsNullOrEmpty(refresh))
                {
                    settings[KeyRefreshToken] = refresh;
                }
                settings.Save();
                AppLog.I("auth", "token_stored", "token stored, expires in " + expiresIn.ToString("0", CultureInfo.InvariantCulture) + "s");
                return true;
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "token_store", ex);
                return false;
            }
        }

        private static async Task LoadUsernameAsync()
        {
            try
            {
                HttpResult result = await HttpService.GetAsync("https://oauth.reddit.com/api/v1/me", AuthHeaders());
                if (result.IsSuccess)
                {
                    object parsed = MiniJson.Parse(result.Body);
                    string name = J.Str(parsed, "name", null);
                    if (!string.IsNullOrEmpty(name))
                    {
                        IsolatedStorageSettings.ApplicationSettings[KeyUsername] = name;
                        IsolatedStorageSettings.ApplicationSettings.Save();
                        AppLog.I("auth", "identity", "logged in as u/" + name);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "identity", ex);
            }
        }

        /// <summary>Headers that authenticate a call when a token is available.</summary>
        public static Dictionary<string, string> AuthHeaders()
        {
            var headers = new Dictionary<string, string>();
            string token = AccessToken;
            if (!string.IsNullOrEmpty(token))
            {
                headers["Authorization"] = "Bearer " + token;
            }
            return headers;
        }

        public static bool HasToken
        {
            get { return !string.IsNullOrEmpty(AccessToken); }
        }
    }
}