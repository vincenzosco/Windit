using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Windit.Util
{
    /// <summary>Small text helpers shared by models and pages.</summary>
    public static class TextUtil
    {
        /// <summary>Builds a full reddit URL from a permalink that may be
        /// relative (/r/...) or already absolute. Avoids double prefixes when
        /// a post came from the web feed (which stores absolute URLs).</summary>
        public static string AbsoluteRedditUrl(string pathOrUrl)
        {
            if (string.IsNullOrEmpty(pathOrUrl))
            {
                return "https://www.reddit.com/";
            }
            return pathOrUrl.StartsWith("http") ? pathOrUrl : "https://www.reddit.com" + pathOrUrl;
        }

        /// <summary>Decodes HTML entities without depending on WebUtility
        /// (which is not available in the Silverlight profile).</summary>
        public static string HtmlDecode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('&') < 0)
            {
                return s;
            }
            var sb = new System.Text.StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c != '&')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }
                int end = s.IndexOf(';', i + 1);
                if (end < 0 || end - i > 10)
                {
                    sb.Append(c);
                    i++;
                    continue;
                }
                string entity = s.Substring(i + 1, end - i - 1);
                string replacement = null;
                switch (entity)
                {
                    case "amp": replacement = "&"; break;
                    case "lt": replacement = "<"; break;
                    case "gt": replacement = ">"; break;
                    case "quot": replacement = "\""; break;
                    case "apos": replacement = "'"; break;
                    case "nbsp": replacement = " "; break;
                    default:
                        if (entity.StartsWith("#x") || entity.StartsWith("#X"))
                        {
                            int code;
                            if (int.TryParse(entity.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                replacement = CodePointToString(code);
                            }
                        }
                        else if (entity.StartsWith("#"))
                        {
                            int code;
                            if (int.TryParse(entity.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
                            {
                                replacement = CodePointToString(code);
                            }
                        }
                        break;
                }
                if (replacement == null)
                {
                    sb.Append(c);
                    i++;
                }
                else
                {
                    sb.Append(replacement);
                    i = end + 1;
                }
            }
            return sb.ToString();
        }

        /// <summary>Unicode code point to string (surrogate pairs included).
        /// char.ConvertFromUtf32 does not exist in the Silverlight profile.</summary>
        private static string CodePointToString(int code)
        {
            if (code < 0 || code > 0x10FFFF)
            {
                return "";
            }
            if (code < 0x10000)
            {
                return ((char)code).ToString();
            }
            code -= 0x10000;
            return new string(new char[] { (char)(0xD800 + (code >> 10)), (char)(0xDC00 + (code & 0x3FF)) });
        }

        /// <summary>Shortens a URL for display.</summary>
        public static string ShortUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return "";
            }
            string s = url;
            if (s.StartsWith("http://"))
            {
                s = s.Substring(7);
            }
            else if (s.StartsWith("https://"))
            {
                s = s.Substring(8);
            }
            if (s.Length > 42)
            {
                s = s.Substring(0, 39) + "...";
            }
            return s;
        }
    }

    /// <summary>Bool to Visibility (no x:Name tricks needed in templates).</summary>
    public sealed class BoolToVisibilityConverter : IValueConverter
    {
        public bool Invert { get; set; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool flag = value is bool && (bool)value;
            if (Invert)
            {
                flag = !flag;
            }
            return flag ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is Visibility && (Visibility)value == Visibility.Visible;
        }
    }

    /// <summary>null/empty string -> Collapsed.</summary>
    public sealed class NullToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string s = value as string;
            return string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return null;
        }
    }

    /// <summary>null/empty -> Collapsed for image URLs.</summary>
    public sealed class UriToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string s = value as string;
            return string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return null;
        }
    }
}