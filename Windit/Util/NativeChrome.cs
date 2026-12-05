using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Shell;

namespace Windit.Util
{
    /// <summary>
    /// Native Windows Phone 8.1 Silverlight chrome helpers:
    /// system tray with the native ProgressIndicator, colours driven by the
    /// active Windit theme so the OS chrome matches the app.
    /// </summary>
    public static class NativeChrome
    {
        /// <summary>Attach the native system tray + progress indicator to a page.</summary>
        public static void Apply(PhoneApplicationPage page)
        {
            if (page == null) return;

            SystemTray.SetIsVisible(page, true);
            SystemTray.SetOpacity(page, 0.0); // transparent tray = native immersive look

            var fg = Application.Current.Resources["Tone8Brush"] as SolidColorBrush;
            var bg = Application.Current.Resources["CanvasBrush"] as SolidColorBrush;
            if (fg != null) SystemTray.SetForegroundColor(page, fg.Color);
            if (bg != null) SystemTray.SetBackgroundColor(page, bg.Color);

            if (SystemTray.GetProgressIndicator(page) == null)
            {
                SystemTray.SetProgressIndicator(page, new ProgressIndicator
                {
                    IsVisible = false,
                    IsIndeterminate = true,
                    Text = string.Empty
                });
            }
        }

        /// <summary>Show (text != null) or hide (null/empty) the native progress indicator.</summary>
        public static void Progress(PhoneApplicationPage page, string text)
        {
            if (page == null) return;
            var pi = SystemTray.GetProgressIndicator(page);
            if (pi == null) return;

            if (string.IsNullOrEmpty(text))
            {
                pi.IsVisible = false;
                pi.Text = string.Empty;
            }
            else
            {
                pi.IsVisible = true;
                pi.IsIndeterminate = true;
                pi.Text = text;
            }
        }
    }
}