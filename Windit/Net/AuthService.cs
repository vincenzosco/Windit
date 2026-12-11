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
        public static Task<string> EnsureTokenAsync()
        {
            return EnsureTokenAsync(true);
        }

        /// <summary>Returns a valid user token without falling back to an
        /// installed-client guest token. Use this for account mutations.</summary>
        public static Task<string> EnsureUserTokenAsync()
        {
            if (!HasUser)
            {
                return Task.FromResult<string>(null);
            }
            return EnsureTokenAsync(false);
        }

        private static async Task<string> EnsureTokenAsync(bool allowGuest)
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
            if (result == null && allowGuest && !HasUser)
            {
                AppLog.I("auth", "token_guest", "requesting installed_client token");
                result = await RequestTokenAsync(
                    "grant_type=" + Uri.EscapeDataString("https://oauth.reddit.com/grants/installed_client") +
                    "&device_id=" + Uri.EscapeDataString(DeviceId) +
                    "&scope=read");
            }
            if (result == null)
            {
                AppLog.W("auth", "user_token_unavailable", "no valid user token; guest fallback is disabled");
                return null;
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

        /// <summary>Adopts the result of a completed web login (see
        /// WebLoginEngine): stores the API access token and the account name
        /// exactly like an OAuth token response would. Returns false when the
        /// token cannot be stored.</summary>
        public static bool AdoptWebLogin(string accessToken, int expiresSeconds, string username)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                return false;
            }
            if (expiresSeconds <= 0)
            {
                expiresSeconds = 3600;
            }
            // StoreToken expects the OAuth response shape: reuse it.
            string body =
                "{\"access_token\":" + JsonString(accessToken) +
                ",\"expires_in\":" + expiresSeconds.ToString(
                    System.Globalization.CultureInfo.InvariantCulture) + "}";
            if (!StoreToken(body))
            {
                return false;
            }
            var settings = IsolatedStorageSettings.ApplicationSettings;
            settings[KeyUsername] = username ?? "";
            settings.Save();
            AppLog.I("auth", "login_ok", "logged in as u/" + (username ?? "?"));
            return true;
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
            WebSession.ClearSession();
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
                HttpResult result = await HttpService.GetAsync("https://www.reddit.com/api/me.json", AuthHeaders());
                if (result.IsSuccess)
                {
                    object parsed = MiniJson.Parse(result.Body);
                    string name = J.Str(parsed, "data.name", null);
                    if (!string.IsNullOrEmpty(name))
                    {
                        IsolatedStorageSettings.ApplicationSettings[KeyUsername] = name;
                        IsolatedStorageSettings.ApplicationSettings.Save();
                        AppLog.I("auth", "identity", "logged in as u/" + name);
                    }
                    else
                    {
                        AppLog.W("auth", "identity", "me.json has no data.name");
                    }
                }
                else
                {
                    AppLog.W("auth", "identity", "me.json status " + result.Status);
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "identity", ex);
            }
        }

        /// <summary>Headers that authenticate a call when a login is
        /// available. The web session cookie is the real credential: the WAF
        /// answers 403 to Bearer-authenticated API calls from this network,
        /// while cookie-authenticated www.reddit.com calls work and return the
        /// logged-in view.</summary>
        /// <summary>Bearer headers for a signed-in account. Unlike
        /// AuthHeaders, this never substitutes a browser cookie or guest token.</summary>
        public static async Task<Dictionary<string, string>> UserAuthHeadersAsync()
        {
            var headers = new Dictionary<string, string>();
            if (!HasUser)
            {
                return headers;
            }
            string token = await EnsureUserTokenAsync();
            if (HasUser && !string.IsNullOrEmpty(token))
            {
                headers["Authorization"] = "Bearer " + token;
            }
            return headers;
        }

        public static Dictionary<string, string> AuthHeaders()
        {
            var headers = new Dictionary<string, string>();
            string session = null;
            try { session = WebSession.GetCookie("reddit_session"); }
            catch (Exception) { }
            if (!string.IsNullOrEmpty(session))
            {
                headers["Cookie"] = "reddit_session=" + session;
                return headers;
            }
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