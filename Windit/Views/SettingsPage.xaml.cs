using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Phone.Controls;
using Windit.Logging;
using Windit.Net;
using Windit.Services;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>
    /// Settings: theme (the seven themes extracted from the Windit Android app),
    /// font scale, NSFW policy, thumbnails, in-app browser, log verbosity and
    /// OAuth credentials.
    /// </summary>
    public partial class SettingsPage : PhoneApplicationPage
    {
        private bool _loading;

        private static readonly string[] NsfwModes = new string[] { "hide", "blur", "show" };
        private static readonly string[] VerbosityNames = new string[] { "verbose", "debug", "info", "warn", "error", "critical" };

        public SettingsPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("SettingsPage", NavigationService.CurrentSource.ToString());
            LoadValues();
        }

        private void LoadValues()
        {
            _loading = true;

            ThemeList.Items.Clear();
            int selected = 0;
            for (int i = 0; i < ThemeManager.Themes.Length; i++)
            {
                ThemeList.Items.Add(ThemeManager.Themes[i].DisplayName);
                if (ThemeManager.Themes[i].Name == SettingsService.Theme)
                {
                    selected = i;
                }
            }
            ThemeList.SelectedIndex = selected;

            FontSlider.Value = SettingsService.FontScale;
            FontLabel.Text = Windit.Util.L10n.Format("str_font_preview", SettingsService.FontScale.ToString("0.00"));

            string nsfw = SettingsService.NsfwMode;
            NsfwHide.IsChecked = nsfw == "hide";
            NsfwBlur.IsChecked = nsfw == "blur";
            NsfwShow.IsChecked = nsfw == "show";

            ThumbnailsBox.IsChecked = SettingsService.ShowThumbnails;
            InAppBrowserBox.IsChecked = SettingsService.OpenLinksInApp;

            VerbosityList.Items.Clear();
            for (int i = 0; i < VerbosityNames.Length; i++)
            {
                VerbosityList.Items.Add(VerbosityNames[i]);
            }
            VerbosityList.SelectedIndex = Math.Max(0, Math.Min(VerbosityNames.Length - 1, SettingsService.Verbosity));

            ClientIdBox.Text = SettingsService.ClientId;
            ClientSecretBox.Text = SettingsService.ClientSecret;
            RedirectUriBox.Text = SettingsService.RedirectUri;
            SignOutButton.Visibility = AuthService.HasUser ? Visibility.Visible : Visibility.Collapsed;

            AboutText.Text = "Windit 1.0 - client Windit per Windows Phone 8.1 Silverlight.\n" +
                             "Temi, icone e tipografia estratti dall'app Windit Android 2026.48.1 (apktool).\n" +
                             "Le icone sono geometrie XAML derivate dai VectorDrawable originali; i font " +
                             "Windit Sans sono inclusi come risorse dell'app.\n" +
                             "Progetto di studio: non affiliato a Windit Inc.";
            _loading = false;
        }

        // ------------------------------------------------------------ theme

        private void ThemeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || ThemeList.SelectedIndex < 0)
            {
                return;
            }
            string name = ThemeManager.Themes[ThemeList.SelectedIndex].Name;
            SettingsService.Theme = name;
            ThemeManager.Current.ApplyTheme(name);
            AppLog.LogAction("theme_change", AppLog.NewData("theme", name));
        }

        private void FontSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading)
            {
                return;
            }
            double scale = Math.Round(FontSlider.Value, 2);
            SettingsService.FontScale = scale;
            ThemeManager.Current.FontScale = scale;
            FontLabel.Text = Windit.Util.L10n.Format("str_font_preview", scale.ToString("0.00"));
        }

        private void Nsfw_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading)
            {
                return;
            }
            string mode = NsfwHide.IsChecked == true ? NsfwModes[0] : (NsfwBlur.IsChecked == true ? NsfwModes[1] : NsfwModes[2]);
            SettingsService.NsfwMode = mode;
        }

        private void Thumbnails_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loading)
            {
                SettingsService.ShowThumbnails = ThumbnailsBox.IsChecked == true;
            }
        }

        private void InApp_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loading)
            {
                SettingsService.OpenLinksInApp = InAppBrowserBox.IsChecked == true;
            }
        }

        private void VerbosityList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || VerbosityList.SelectedIndex < 0)
            {
                return;
            }
            SettingsService.Verbosity = VerbosityList.SelectedIndex;
            AppLog.Verbosity = (LogLevel)VerbosityList.SelectedIndex;
        }

        // ------------------------------------------------------------ data

        private void OpenLogs_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/LogViewerPage.xaml", UriKind.Relative));
        }

        private void ClearCache_Click(object sender, RoutedEventArgs e)
        {
            CacheService.Clear();
            MessageBox.Show(Windit.Util.L10n.Format("str_cache_cleared", (CacheService.TotalBytes() / 1024).ToString()), "Cache", MessageBoxButton.OK);
        }

        private void ClearLogs_Click(object sender, RoutedEventArgs e)
        {
            AppLog.Close("logs cleared from settings");
            LogStore.DeleteAll();
            AppLog.Open();
            AppLog.I("logs", "cleared", "log files deleted from settings page");
            MessageBox.Show(Windit.Util.L10n.T("str_logs_deleted"), Windit.Util.L10n.T("str_logs_title"), MessageBoxButton.OK);
        }

        private void Rate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                new Microsoft.Phone.Tasks.MarketplaceReviewTask().Show();
                AppLog.LogAction("store", AppLog.NewData("action", "review"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "rate", ex);
            }
        }

        private void ShareApp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var task = new Microsoft.Phone.Tasks.ShareStatusTask();
                task.Status = "Windit per Windows Phone";
                task.Show();
                AppLog.LogAction("store", AppLog.NewData("action", "share"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "share_app", ex);
            }
        }

        private void SaveAuth_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.ClientId = ClientIdBox.Text;
            SettingsService.ClientSecret = ClientSecretBox.Text;
            SettingsService.RedirectUri = RedirectUriBox.Text;
            AppLog.I("auth", "settings_saved", "oauth settings saved");
            MessageBox.Show(Windit.Util.L10n.T("str_creds_saved"), "Account", MessageBoxButton.OK);
        }

        private void SignOut_Click(object sender, RoutedEventArgs e)
        {
            AuthService.SignOut();
            SignOutButton.Visibility = Visibility.Collapsed;
        }
    }
}