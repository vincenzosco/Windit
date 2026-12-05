using System;
using System.Windows;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;
using Windit.Logging;
using Windit.Net;
using Windit.Util;

namespace Windit.Views
{
    /// <summary>
    /// Sign-in page. Primary flow: username/email + password against reddit's
    /// auth servers (password grant — requires a "script" app client configured
    /// in settings; reddit rejects password auth for any other client type).
    /// Fallback flow: OAuth web login in the in-app browser (user types on
    /// reddit's own login page). Both end with a clear success/error feedback.
    /// </summary>
    public partial class LoginPage : PhoneApplicationPage
    {
        private string _state;
        private bool _busy;

        public LoginPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("LoginPage", NavigationService.CurrentSource.ToString());
        }

        // ------------------------------------------------------------ password

        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            LoginButton.IsEnabled = false;
            ShowStatus(L10n.T("str_logging_in"));
            try
            {
                string error = await AuthService.LoginWithPasswordAsync(
                    (UsernameBox.Text ?? string.Empty).Trim(),
                    PasswordBox.Password);
                if (error == null)
                {
                    string user = AuthService.Username ?? "?";
                    AppLog.I("auth", "login_ok", "password login completed as u/" + user);
                    MessageBox.Show(L10n.Format("str_login_success", user),
                        L10n.T("str_sign_in"), MessageBoxButton.OK);
                    if (NavigationService.CanGoBack)
                    {
                        NavigationService.GoBack();
                    }
                    return;
                }
                AppLog.W("auth", "login_failed", error);
                ShowStatus(error);
                MessageBox.Show(error, L10n.T("str_sign_in"), MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login_ui", ex);
                ShowStatus(L10n.T("str_login_network"));
            }
            finally
            {
                _busy = false;
                LoginButton.IsEnabled = true;
            }
        }

        // ------------------------------------------------------------ web flow

        private void WebLogin_Click(object sender, RoutedEventArgs e)
        {
            _state = Guid.NewGuid().ToString("N");
            BrowserPanel.Visibility = Visibility.Visible;
            string url = AuthService.BuildAuthorizeUrl(_state);
            AppLog.I("auth", "authorize", "opening windit authorize page");
            try
            {
                Browser.LoadUrl(url);
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "authorize_open", ex);
                ShowStatus(L10n.T("str_login_network"));
            }
        }

        private async void Browser_LoadFinished(object sender, string url)
        {
            if (_busy || string.IsNullOrEmpty(url))
            {
                return;
            }
            try
            {
                AppLog.D("auth", "browser_nav", url);
                string code = ExtractQueryValue(url, "code");
                if (string.IsNullOrEmpty(code))
                {
                    return;
                }

                // STRICT state binding: the redirect must carry the exact state
                // this page generated; a missing or different state is rejected
                string state = ExtractQueryValue(url, "state");
                if (string.IsNullOrEmpty(state) || state != _state)
                {
                    AppLog.W("auth", "state_mismatch", "oauth state mismatch (got '" + (state ?? "<none>") + "'), ignoring code");
                    ShowStatus(L10n.Format("str_login_failed", "state"));
                    return;
                }

                _busy = true;
                ShowStatus(L10n.T("str_logging_in"));
                bool ok = await AuthService.ExchangeCodeAsync(code);
                if (ok)
                {
                    string user = AuthService.Username ?? "?";
                    AppLog.I("auth", "login_ok", "login completed as u/" + user);
                    MessageBox.Show(L10n.Format("str_login_success", user),
                        L10n.T("str_sign_in"), MessageBoxButton.OK);
                    if (NavigationService.CanGoBack)
                    {
                        NavigationService.GoBack();
                    }
                }
                else
                {
                    AppLog.W("auth", "login_failed", "code exchange failed");
                    ShowStatus(L10n.Format("str_login_failed", "code"));
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login", ex);
                ShowStatus(L10n.T("str_login_network"));
            }
            finally
            {
                _busy = false;
            }
        }

        private void Browser_LoadFailed(object sender, string message)
        {
            AppLog.W("auth", "browser_load_failed", message ?? "unknown");
        }

        private static string ExtractQueryValue(string uri, string name)
        {
            int question = uri.IndexOf('?');
            if (question < 0)
            {
                return null;
            }
            string query = uri.Substring(question + 1);
            string[] parts = query.Split('&', '#');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq > 0 && parts[i].Substring(0, eq) == name)
                {
                    return Uri.UnescapeDataString(parts[i].Substring(eq + 1));
                }
            }
            return null;
        }

        private void ShowStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}