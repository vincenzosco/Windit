using System;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Phone.Controls;
using Windit.Logging;
using Windit.Net;
using Windit.Util;

namespace Windit.Views
{
    /// <summary>
    /// Sign-in page. The native form at the top takes username/email and
    /// password; the sign-in itself runs through reddit's real web login flow
    /// inside the in-app WebKit view (see WebLoginEngine): the real reCAPTCHA
    /// widget executes there and the form goes to the same endpoint the
    /// website uses. No OAuth app registration is involved.
    ///
    /// The in-page form (second button) lets the user type the credentials
    /// directly in the web view instead of the native form.
    /// </summary>
    public partial class LoginPage : PhoneApplicationPage
    {
        private bool _busy;
        private bool _injected;
        private bool _autoSubmit;
        private DispatcherTimer _poll;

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

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            StopPolling();
            base.OnNavigatedFrom(e);
        }

        // ------------------------------------------------------------ entries

        /// <summary>Sign in with the credentials typed into the native form.</summary>
        private void Login_Click(object sender, RoutedEventArgs e)
        {
            string user = (UsernameBox.Text ?? string.Empty).Trim();
            string pass = PasswordBox.Password;
            if (user.Length == 0 || pass.Length == 0)
            {
                ShowStatus(L10n.T("str_login_missing"));
                return;
            }
            StartWebLogin(user, pass);
        }

        /// <summary>Sign in typing directly on the web form inside the view.</summary>
        private void WebLogin_Click(object sender, RoutedEventArgs e)
        {
            StartWebLogin(null, null);
        }

        // ------------------------------------------------------------ flow

        private void StartWebLogin(string username, string password)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            _injected = false;
            _autoSubmit = username != null;
            LoginButton.IsEnabled = false;
            WebLoginButton.IsEnabled = false;
            BrowserPanel.Visibility = Visibility.Visible;
            ShowStatus(L10n.T("str_logging_in"));
            AppLog.I("auth", "web_login_start", _autoSubmit
                ? "web login with app form values"
                : "web login with in-page form");
            try
            {
                // Store the credentials for the post-load submit step.
                _pendingUser = username;
                _pendingPass = password;
                Browser.LoadUrl(WebLoginEngine.EntryUrl);
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_open", ex);
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        private string _pendingUser;
        private string _pendingPass;
        private int _pollCount;

        private void Browser_LoadFinished(object sender, string url)
        {
            if (!_busy || _injected || string.IsNullOrEmpty(url))
            {
                return;
            }
            _injected = true;
            AppLog.D("auth", "web_login_page", url.Split('?')[0]);
            try
            {
                // Every step is logged: if the renderer dies, the last entry
                // names the exact call that triggered it.
                string ready = Browser.RunScript("document.readyState || '?'");
                AppLog.D("auth", "web_login_ready", ready ?? "null");
                string boot = Browser.RunScript(WebLoginEngine.BuildBootstrapScript());
                AppLog.D("auth", "web_login_boot", "result=" + (boot ?? "null"));
                if (_autoSubmit)
                {
                    string sent = Browser.RunScript(WebLoginEngine.BuildSubmitScript(_pendingUser, _pendingPass));
                    AppLog.D("auth", "web_login_submit", "result=" + (sent ?? "null"));
                    _pendingUser = null;
                    _pendingPass = null;
                }
                StartPolling();
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_inject", ex);
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        private void Browser_LoadFailed(object sender, string message)
        {
            AppLog.W("auth", "web_login_load_failed", message ?? "unknown");
            if (_busy)
            {
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        private void Browser_PageCrashed(object sender, string message)
        {
            AppLog.E("auth", "web_login_crash", message ?? "renderer crashed");
            if (_busy)
            {
                StopPolling();
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        // ------------------------------------------------------------ polling

        private void StartPolling()
        {
            StopPolling();
            _pollCount = 0;
            _poll = new DispatcherTimer();
            _poll.Interval = TimeSpan.FromMilliseconds(1200);
            _poll.Tick += Poll_Tick;
            _poll.Start();
        }

        private void StopPolling()
        {
            if (_poll != null)
            {
                _poll.Stop();
                _poll = null;
            }
        }

        private void Poll_Tick(object sender, EventArgs e)
        {
            if (!_busy)
            {
                StopPolling();
                return;
            }
            string json;
            try
            {
                json = Browser.RunScript("window.__winditResult || ''");
            }
            catch (Exception)
            {
                // The engine can be briefly busy while loading the widget.
                return;
            }
            _pollCount++;
            if (_pollCount % 4 == 1)
            {
                // Sparse heartbeat: enough to see how far the page got.
                AppLog.D("auth", "web_login_poll", "n=" + _pollCount +
                    " result.len=" + (json == null ? -1 : json.Length));
            }
            WebLoginEngine.Result result = WebLoginEngine.ParseResult(json);
            if (result == null)
            {
                return;
            }
            StopPolling();
            if (result.Ok)
            {
                ShowStatus(L10n.T("str_logging_in"));
                bool ok = AuthService.AdoptWebLogin(
                    result.Token, result.Expires, result.Username);
                if (ok)
                {
                    string user = AuthService.Username ?? result.Username ?? "?";
                    AppLog.I("auth", "login_ok", "web login completed as u/" + user);
                    MessageBox.Show(L10n.Format("str_login_success", user),
                        L10n.T("str_sign_in"), MessageBoxButton.OK);
                    try
                    {
                        Browser.Stop();
                    }
                    catch (Exception)
                    {
                        // Nothing to stop: leaving the page releases the engine.
                    }
                    _busy = false;
                    if (NavigationService.CanGoBack)
                    {
                        NavigationService.GoBack();
                    }
                    return;
                }
                AppLog.W("auth", "login_failed", "token could not be stored");
                FinishLogin(L10n.Format("str_login_failed", "token"));
                return;
            }

            // Map the page error code to a localized message.
            string error = result.Error ?? "";
            AppLog.W("auth", "login_failed", "web login error " + error);
            if (error == "credentials")
            {
                FinishLogin(L10n.T("str_login_bad_credentials"));
            }
            else if (error == "missing")
            {
                FinishLogin(L10n.T("str_login_missing"));
            }
            else if (error == "captcha" || error == "captcha_load")
            {
                FinishLogin(L10n.Format("str_login_failed", "captcha"));
            }
            else
            {
                FinishLogin(L10n.Format("str_login_failed", error));
            }
        }

        private void FinishLogin(string message)
        {
            StopPolling();
            _busy = false;
            LoginButton.IsEnabled = true;
            WebLoginButton.IsEnabled = true;
            ShowStatus(message);
        }

        private void ShowStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}