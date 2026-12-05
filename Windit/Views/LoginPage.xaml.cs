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
        private string _pendingRedirect;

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
            WebLoginButton.IsEnabled = false;
            ShowStatus(L10n.T("str_logging_in"));
            try
            {
                string error = await AuthService.LoginWithPasswordAsync(
                    (UsernameBox.Text ?? string.Empty).Trim(),
                    PasswordBox.Password);
                if (error == null)
                {
                    // Password login won the race: discard any queued web
                    // redirect so its stale code cannot switch the account.
                    _pendingRedirect = null;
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
                WebLoginButton.IsEnabled = true;
                DrainPendingRedirect();
            }
        }

        // ------------------------------------------------------------ web flow

        private void WebLogin_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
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
            if (string.IsNullOrEmpty(url))
            {
                return;
            }
            if (_busy)
            {
                // An auth request is in flight: never drop an OAuth redirect -
                // its authorization code is single-use and LoadFinished does
                // not re-fire for this URL. Queue it and process it when the
                // current request completes; ordinary navigations are ignorable.
                if (!string.IsNullOrEmpty(ExtractQueryValue(url, "code")))
                {
                    _pendingRedirect = url;
                }
                return;
            }
            try
            {
                // Never log the raw redirect URL: it carries the single-use
                // authorization code and state. Log the origin/path only.
                AppLog.D("auth", "browser_nav", url.Split('?')[0]);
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
                    // Do not log the received state value either.
                    AppLog.W("auth", "state_mismatch", "oauth state mismatch, ignoring code");
                    ShowStatus(L10n.Format("str_login_failed", "state"));
                    return;
                }

                _busy = true;
                LoginButton.IsEnabled = false;
                WebLoginButton.IsEnabled = false;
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
                LoginButton.IsEnabled = true;
                WebLoginButton.IsEnabled = true;
                DrainPendingRedirect();
            }
        }

        /// <summary>Processes a redirect that arrived while another auth
        /// request was in flight (see Browser_LoadFinished).</summary>
        private void DrainPendingRedirect()
        {
            string pending = _pendingRedirect;
            _pendingRedirect = null;
            if (!string.IsNullOrEmpty(pending))
            {
                Browser_LoadFinished(null, pending);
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