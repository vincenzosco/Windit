using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Windit.Logging;

namespace Windit.Themes
{
    /// <summary>
    /// Theme engine for the WP8.1 Silverlight port.
    ///
    /// All seven themes extracted from the Windit Android app live in
    /// Themes/Theme_&lt;name&gt;.xaml as ResourceDictionaries with the same brush
    /// keys (CanvasBrush, Tone1-8, Primary, Upvote, Downvote, ...). The active
    /// dictionary is swapped at runtime; pages refresh their lists and chrome on
    /// ThemeChanged. Silverlight has no ThemeResource/DynamicResource, so XAML
    /// references brushes with {StaticResource ...} and reloads after a swap.
    /// </summary>
    public sealed class ThemeManager : INotifyPropertyChanged
    {
        public sealed class ThemeInfo
        {
            public string Name { get; set; }
            public string DisplayName { get; set; }
            public bool IsDark { get; set; }

            public override string ToString()
            {
                return DisplayName;
            }
        }

        public static readonly ThemeInfo[] Themes = new ThemeInfo[]
        {
            new ThemeInfo { Name = "alienblue", DisplayName = "Windit Classico (chiaro)", IsDark = false },
            new ThemeInfo { Name = "night", DisplayName = "Windit Notte", IsDark = true },
            new ThemeInfo { Name = "midnight", DisplayName = "Windit Mezzanotte", IsDark = true },
            new ThemeInfo { Name = "mint", DisplayName = "Windit Menta", IsDark = true },
            new ThemeInfo { Name = "pony", DisplayName = "Windit Rosa", IsDark = true },
            new ThemeInfo { Name = "trees", DisplayName = "Windit Verde", IsDark = true },
            new ThemeInfo { Name = "anonymousbrowsing", DisplayName = "Windit Anonimo (scuro)", IsDark = true },
        };

        private ResourceDictionary _active;
        private string _themeName = "alienblue";
        private double _fontScale = 1.0;

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Bumped on every theme/font change; pages use it to detect staleness.</summary>
        public int Revision { get; private set; }

        public static ThemeManager Current { get; set; }

        public string ThemeName
        {
            get { return _themeName; }
        }

        public string ThemeDisplayName
        {
            get
            {
                for (int i = 0; i < Themes.Length; i++)
                {
                    if (Themes[i].Name == _themeName)
                    {
                        return Themes[i].DisplayName;
                    }
                }
                return _themeName;
            }
        }

        public bool IsDark
        {
            get
            {
                for (int i = 0; i < Themes.Length; i++)
                {
                    if (Themes[i].Name == _themeName)
                    {
                        return Themes[i].IsDark;
                    }
                }
                return false;
            }
        }

        /// <summary>Font scale bound from XAML through FontScaleConverter.</summary>
        public double FontScale
        {
            get { return _fontScale; }
            set
            {
                if (Math.Abs(_fontScale - value) < 0.001)
                {
                    return;
                }
                _fontScale = value;
                Revision++;
                Raise("FontScale");
            }
        }

        /// <summary>Loads the theme dictionary and swaps it into Application.Resources.</summary>
        public void ApplyTheme(string name)
        {
            try
            {
                string file = "/Windit;component/Themes/Theme_" + (string.IsNullOrEmpty(name) ? "alienblue" : name) + ".xaml";
                var dictionary = new ResourceDictionary();
                Application.LoadComponent(dictionary, new Uri(file, UriKind.Relative));
                Application app = Application.Current;

                bool replaced = false;
                for (int i = 0; i < app.Resources.MergedDictionaries.Count; i++)
                {
                    if (app.Resources.MergedDictionaries[i].Contains("ThemeName"))
                    {
                        app.Resources.MergedDictionaries[i] = dictionary;
                        replaced = true;
                        break;
                    }
                }
                if (!replaced)
                {
                    app.Resources.MergedDictionaries.Add(dictionary);
                }
                _active = dictionary;
                _themeName = string.IsNullOrEmpty(name) ? "alienblue" : name;
                Revision++;
                Raise("ThemeName");
                Raise("ThemeDisplayName");
                Raise("IsDark");
                AppLog.I("theme", "apply", "theme applied: " + _themeName);
            }
            catch (Exception ex)
            {
                AppLog.LogException("theme", "apply", ex);
            }
        }

        /// <summary>Brush lookup with a safe fallback (never crashes a page).</summary>
        public static Brush Brush(string key, string fallbackHex)
        {
            try
            {
                if (Current != null && Current._active != null && Current._active.Contains(key))
                {
                    Brush brush = Current._active[key] as Brush;
                    if (brush != null)
                    {
                        return brush;
                    }
                }
            }
            catch (Exception)
            {
            }
            return FallbackBrush(fallbackHex);
        }

        public static Brush FallbackBrush(string hex)
        {
            try
            {
                string value = (hex ?? "#FF000000").TrimStart('#');
                if (value.Length == 6)
                {
                    value = "FF" + value;
                }
                byte a = Convert.ToByte(value.Substring(0, 2), 16);
                byte r = Convert.ToByte(value.Substring(2, 2), 16);
                byte g = Convert.ToByte(value.Substring(4, 2), 16);
                byte b = Convert.ToByte(value.Substring(6, 2), 16);
                return new SolidColorBrush(Color.FromArgb(a, r, g, b));
            }
            catch (Exception)
            {
                return new SolidColorBrush(Colors.Black);
            }
        }

        private void Raise(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    /// <summary>
    /// FontSize converter driven by ThemeManager.FontScale:
    /// FontSize="{Binding FontScale, Source={StaticResource ThemeManager},
    ///           Converter={StaticResource FontScaleConverter}, ConverterParameter=14}"
    /// </summary>
    public sealed class FontScaleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double scale = value is double ? (double)value : 1.0;
            double baseSize;
            if (parameter == null || !double.TryParse(parameter.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out baseSize))
            {
                baseSize = 14.0;
            }
            double result = baseSize * scale;
            return result;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return 1.0;
        }
    }
}