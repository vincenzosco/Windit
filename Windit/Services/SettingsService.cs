using System;
using System.IO.IsolatedStorage;
using Windit.Logging;

namespace Windit.Services
{
    /// <summary>
    /// Typed application settings persisted in IsolatedStorageSettings.
    /// Every getter is defensive: a missing key returns the documented default.
    /// </summary>
    public static class SettingsService
    {
        private const string KeyTheme = "settings.theme";
        private const string KeyFontScale = "settings.font_scale";
        private const string KeyNsfw = "settings.nsfw";
        private const string KeyThumbnails = "settings.thumbnails";
        private const string KeyVerbosity = "settings.verbosity";
        private const string KeyClientId = "settings.client_id";
        private const string KeyClientSecret = "settings.client_secret";
        private const string KeyRedirectUri = "settings.redirect_uri";
        private const string KeyDefaultSort = "settings.default_sort";
        private const string KeyOpenLinksInApp = "settings.open_links_in_app";
        private const string KeyLastTopPost = "settings.last_top_post";

        private static IsolatedStorageSettings Store
        {
            get { return IsolatedStorageSettings.ApplicationSettings; }
        }

        private static object Get(string key)
        {
            object value;
            return Store.TryGetValue(key, out value) ? value : null;
        }

        private static void Set(string key, object value)
        {
            Store[key] = value;
            Store.Save();
        }

        // ------------------------------------------------------------ values

        /// <summary>Top post of the last feed visit, used for the native
        /// ShellToast "new posts" notification.</summary>
        public static string LastTopPost
        {
            get { return Get(KeyLastTopPost) as string; }
            set { Set(KeyLastTopPost, value ?? ""); }
        }

        /// <summary>Theme name: alienblue, night, midnight, mint, pony, trees,
        /// anonymousbrowsing (all extracted from the Windit Android app).</summary>
        public static string Theme
        {
            get
            {
                string value = Get(KeyTheme) as string;
                return string.IsNullOrEmpty(value) ? "alienblue" : value;
            }
            set { Set(KeyTheme, value ?? "alienblue"); }
        }

        /// <summary>Font scale 0.85 - 1.30 applied to reading surfaces.</summary>
        public static double FontScale
        {
            get
            {
                object value = Get(KeyFontScale);
                if (value is double)
                {
                    double scale = (double)value;
                    if (scale >= 0.7 && scale <= 1.6)
                    {
                        return scale;
                    }
                }
                return 1.0;
            }
            set { Set(KeyFontScale, value); }
        }

        /// <summary>NSFW handling: "hide", "blur" (placeholder) or "show".</summary>
        public static string NsfwMode
        {
            get
            {
                string value = Get(KeyNsfw) as string;
                return string.IsNullOrEmpty(value) ? "hide" : value;
            }
            set { Set(KeyNsfw, value ?? "hide"); }
        }

        public static bool ShowThumbnails
        {
            get
            {
                object value = Get(KeyThumbnails);
                return value is bool ? (bool)value : true;
            }
            set { Set(KeyThumbnails, value); }
        }

        /// <summary>Minimum log level persisted (0 Verbose .. 5 Critical).</summary>
        public static int Verbosity
        {
            get
            {
                object value = Get(KeyVerbosity);
                return value is double ? (int)(double)value : (value is int ? (int)value : (int)LogLevel.Debug);
            }
            set { Set(KeyVerbosity, value); }
        }

        /// <summary>OAuth client id of the "installed app" registered on windit.</summary>
        public static string ClientId
        {
            get
            {
                string value = Get(KeyClientId) as string;
                return value == null ? "" : value.Trim();
            }
            set { Set(KeyClientId, value == null ? "" : value.Trim()); }
        }

        /// <summary>OAuth client secret of a "script" app (reddit.com/prefs/apps).
        /// Required for the password login; installed apps leave it empty.</summary>
        public static string ClientSecret
        {
            get
            {
                string value = Get(KeyClientSecret) as string;
                return value == null ? "" : value.Trim();
            }
            set { Set(KeyClientSecret, value == null ? "" : value.Trim()); }
        }

        public static string RedirectUri
        {
            get
            {
                string value = Get(KeyRedirectUri) as string;
                return string.IsNullOrEmpty(value) ? Net.AuthService.DefaultRedirectUri : value.Trim();
            }
            set { Set(KeyRedirectUri, value == null ? "" : value.Trim()); }
        }

        /// <summary>Default feed sort: Best, Hot, New, Top, Rising.</summary>
        public static string DefaultSort
        {
            get
            {
                string value = Get(KeyDefaultSort) as string;
                return string.IsNullOrEmpty(value) ? "Best" : value;
            }
            set { Set(KeyDefaultSort, value ?? "Best"); }
        }

        /// <summary>Open links inside the app (WebPage) instead of the system browser.</summary>
        public static bool OpenLinksInApp
        {
            get
            {
                object value = Get(KeyOpenLinksInApp);
                return value is bool ? (bool)value : true;
            }
            set { Set(KeyOpenLinksInApp, value); }
        }

        /// <summary>Applies persisted values that must be live before the first page.</summary>
        public static void ApplyToRuntime()
        {
            try
            {
                AppLog.Verbosity = (LogLevel)Math.Max(0, Math.Min(5, Verbosity));
            }
            catch (Exception)
            {
            }
        }
    }
}