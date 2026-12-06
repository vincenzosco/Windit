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
    /// (see WebLoginEngine): a sign-in page in the in-app web view runs the
    /// real reCAPTCHA widget, and the login form goes to the same endpoint
    /// the website uses, over the app's own HTTP stack. No OAuth app
    /// registration is involved.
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
                // Store the credentials for the fill + login steps.
                _pendingUser = username;
                _pendingPass = password;
                // Opening a reddit page first gives the document a real reddit
                // origin and cookies; the document itself is replaced below,
                // so whatever reddit serves (including any anti-bot challenge)
                // is thrown away.
                Browser.Navigate(new Uri(WebLoginEngine.PageOrigin, UriKind.Absolute));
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

        /// <summary>The web view holds a document on the reddit origin:
        /// replace it with the sign-in page and start the widget.</summary>
        private void Browser_Navigated(object sender, NavigationEventArgs e)
        {
            if (!_busy || _injected)
            {
                return;
            }
            _injected = true;
            AppLog.D("auth", "web_login_page",
                e.Uri == null ? "?" : e.Uri.ToString().Split('?')[0]);
            try
            {
                // Every step is isolated and logged: the last entry before a
                // failure names the exact call that caused it.
                TryScript("web_login_write", WebLoginEngine.BuildWriteScript());
                TryScript("web_login_cookies",
                    WebLoginEngine.BuildCookieScript(WebSession.SnapshotCookies()));
                TryScript("web_login_boot", WebLoginEngine.BuildBootstrapScript());
                if (_autoSubmit)
                {
                    // Fill the page form with the typed credentials and press
                    // its button: the widget sees user interaction.
                    TryScript("web_login_fill",
                        WebLoginEngine.BuildSubmitScript(_pendingUser, _pendingPass));
                }
                StartPolling();
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_inject", ex);
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        /// <summary>Runs one page script, logging its result or its failure.
        /// Returns the script result (null on failure).</summary>
        private string TryScript(string tag, string script)
        {
            try
            {
                string result = Browser.InvokeScript("eval", script) as string;
                AppLog.D("auth", tag, "result=" + (result ?? "null"));
                return result;
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", tag, ex);
                return null;
            }
        }

        private void Browser_NavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            AppLog.W("auth", "web_login_load_failed",
                e.Uri == null ? "unknown" : e.Uri.ToString());
            if (_busy && !_injected)
            {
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

        private async void Poll_Tick(object sender, EventArgs e)
        {
            if (!_busy)
            {
                StopPolling();
                return;
            }
            string json;
            try
            {
                json = Browser.InvokeScript("eval", "window.__winditResult || ''") as string;
            }
            catch (Exception)
            {
                // The view can be briefly busy while loading the widget.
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
                // Credentials: those typed into the native form, or - for the
                // in-page path - those the page holds.
                string user = _pendingUser;
                string pass = _pendingPass;
                if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
                {
                    // Typed inside the page: read the values the page holds.
                    // Deliberately not logged - a password belongs nowhere.
                    try
                    {
                        user = Browser.InvokeScript("eval",
                            "window.__winditValue ? window.__winditValue('windit_user') : ''") as string;
                        pass = Browser.InvokeScript("eval",
                            "window.__winditValue ? window.__winditValue('windit_pass') : ''") as string;
                    }
                    catch (Exception ex)
                    {
                        AppLog.LogException("auth", "web_login_read_creds", ex);
                    }
                }
                _pendingUser = null;
                _pendingPass = null;
                WebLoginEngine.LoginOutcome outcome =
                    await WebLoginEngine.PostLoginAsync(user, pass, result.Token);
                if (outcome.Ok)
                {
                    string name = AuthService.Username ?? outcome.Username ?? "?";
                    AppLog.I("auth", "login_ok", "web login completed as u/" + name);
                    MessageBox.Show(L10n.Format("str_login_success", name),
                        L10n.T("str_sign_in"), MessageBoxButton.OK);
                    _busy = false;
                    if (NavigationService.CanGoBack)
                    {
                        NavigationService.GoBack();
                    }
                    return;
                }
                AppLog.W("auth", "login_failed", "web login error " + outcome.Error);
                FinishLogin(MessageFor(outcome.Error));
                return;
            }

            // The widget reported a problem: map it to a localized message.
            string error = result.Error ?? "";
            AppLog.W("auth", "login_failed", "web login error " + error);
            FinishLogin(MessageFor(error));
        }

        /// <summary>Localized message for a machine error code.</summary>
        private static string MessageFor(string code)
        {
            if (code == "credentials")
            {
                return L10n.T("str_login_bad_credentials");
            }
            if (code == "2fa")
            {
                return L10n.T("str_login_2fa");
            }
            if (code == "missing")
            {
                return L10n.T("str_login_missing");
            }
            if (code == "network")
            {
                return L10n.T("str_login_network");
            }
            return L10n.Format("str_login_failed", code ?? "?");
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