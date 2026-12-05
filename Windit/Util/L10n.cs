using System;

namespace Windit.Util
{
    /// <summary>Minimal localization helper. UI strings live in
    /// Themes/Strings_&lt;lang&gt;.xaml (sys:String resources) and the language is
    /// picked automatically from the phone settings at startup
    /// (System.Globalization.CultureInfo.CurrentUICulture). Supported: it, en,
    /// pl; anything else falls back to English.</summary>
    public static class L10n
    {
        /// <summary>Two-letter language actually loaded (it/en/pl).</summary>
        public static string Language = "en";

        /// <summary>Returns the localized string for a key, or the key itself
        /// when the resource is missing.</summary>
        public static string T(string key)
        {
            try
            {
                var app = System.Windows.Application.Current;
                if (app != null)
                {
                    object v = app.Resources[key];
                    string s = v as string;
                    if (s != null)
                    {
                        return s;
                    }
                    foreach (object d in app.Resources.MergedDictionaries)
                    {
                        var dict = d as System.Windows.ResourceDictionary;
                        if (dict != null)
                        {
                            v = dict[key];
                            s = v as string;
                            if (s != null)
                            {
                                return s;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return key;
        }

        /// <summary>Localized composite string (composite formatting).</summary>
        public static string Format(string key, params object[] args)
        {
            try
            {
                return string.Format(T(key), args);
            }
            catch (Exception)
            {
                return T(key);
            }
        }
    }
}