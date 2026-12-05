using System;
using System.Windows;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Tasks;
using Windit.Logging;

namespace Windit.Views
{
    /// <summary>In-app browser for links opened from posts and comments.</summary>
    public partial class WebPage : PhoneApplicationPage
    {
        private string _url;

        public WebPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("WebPage", NavigationService.CurrentSource.ToString());
            if (!NavigationContext.QueryString.TryGetValue("url", out _url) || string.IsNullOrEmpty(_url))
            {
                StatusText.Text = Windit.Util.L10n.T("str_no_url");
                StatusText.Visibility = Visibility.Visible;
                return;
            }
            UrlText.Text = Util.TextUtil.ShortUrl(_url);
            if (Browser.Source == null)
            {
                Open();
            }
        }

        private void Open()
        {
            try
            {
                StatusText.Visibility = Visibility.Visible;
                StatusText.Text = Windit.Util.L10n.T("str_loading");
                Browser.Navigate(new Uri(_url, UriKind.Absolute));
            }
            catch (Exception ex)
            {
                AppLog.LogException("web", "navigate", ex);
                StatusText.Text = Windit.Util.L10n.T("str_url_invalid");
            }
        }

        private void Browser_Navigating(object sender, NavigatingEventArgs e)
        {
            if (e.Uri != null)
            {
                UrlText.Text = Util.TextUtil.ShortUrl(e.Uri.ToString());
                AppLog.D("web", "navigating", e.Uri.ToString());
            }
        }

        private void Browser_Navigated(object sender, NavigationEventArgs e)
        {
            StatusText.Visibility = Visibility.Collapsed;
            if (e.Uri != null)
            {
                UrlText.Text = Util.TextUtil.ShortUrl(e.Uri.ToString());
            }
        }

        private void Refresh_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_url))
            {
                Open();
            }
        }

        private void External_Click(object sender, EventArgs e)
        {
            try
            {
                var task = new WebBrowserTask();
                task.Uri = Browser.Source ?? new Uri(_url, UriKind.Absolute);
                task.Show();
            }
            catch (Exception ex)
            {
                AppLog.LogException("web", "external", ex);
            }
        }
    }
}