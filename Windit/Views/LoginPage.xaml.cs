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
    /// Sign-in page. The native form takes username/email and password; the
    /// web view below is a CAPTCHA-ONLY view: it hosts Google's real reCAPTCHA
    /// widget (mounted in its own box, challenges solved right there) and
    /// nothing else. When the user taps sign-in, the app asks the widget for a
    /// fresh token and posts the credentials itself over its own HTTP stack -
    /// the same endpoint the website uses (see WebLoginEngine). No OAuth app
    /// registration is involved and no credential ever enters JavaScript.
    /// </summary>
    public partial class LoginPage : PhoneApplicationPage
    {
        private bool _busy;
        private bool _injected;
        private bool _prepDone;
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
            // Prepare the captcha view right away so the widget is mounted and
            // warmed up by the time the user taps sign-in.
            if (!_prepDone && !_injected)
            {
                try
                {
                    Browser.Navigate(new Uri(WebLoginEngine.StartUrl, UriKind.Absolute));
                }
                catch (Exception ex)
                {
                    AppLog.LogException("auth", "web_login_open", ex);
                }
            }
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
            if (_busy)
            {
                return;
            }
            string user = (UsernameBox.Text ?? string.Empty).Trim();
            string pass = PasswordBox.Password;
            if (user.Length == 0 || pass.Length == 0)
            {
                ShowStatus(L10n.T("str_login_missing"));
                return;
            }
            if (!_prepDone)
            {
                // The captcha view is still coming up; try again when ready.
                ShowStatus(L10n.T("str_loading"));
                return;
            }
            _busy = true;
            _pendingUser = user;
            _pendingPass = pass;
            LoginButton.IsEnabled = false;
            ShowStatus(L10n.T("str_logging_in"));
            AppLog.I("auth", "web_login_token", "requesting a fresh widget token");
            // One page call: the widget executes and reports the token back
            // through window.__winditResult (a challenge, if any, is solved by
            // the user inside the captcha view before the call resolves).
            string start = TryScript("web_login_token", WebLoginEngine.BuildTokenScript());
            if (start == null || start != "ok")
            {
                AppLog.W("auth", "login_failed", "widget not ready (" + (start ?? "null") + ")");
                FinishLogin(L10n.Format("str_login_failed", "engine"));
                return;
            }
            StartPolling();
        }

        // ------------------------------------------------------------ view

        /// <summary>The captcha view holds a document on the reddit origin:
        /// replace it with the captcha page and mount the widget.</summary>
        private void Browser_Navigated(object sender, NavigationEventArgs e)
        {
            if (_injected)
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
                string boot = TryScript("web_login_boot", WebLoginEngine.BuildBootstrapScript());
                _prepDone = boot == "ok";
                AppLog.D("auth", "web_login_ready", "widget boot " + (boot ?? "null"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_inject", ex);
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
            if (_busy)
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
            _poll.Interval = TimeSpan.FromMilliseconds(900);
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

        private int _pollCount;
        private string _pendingUser;
        private string _pendingPass;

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
                // The view can be briefly busy while the widget runs.
                return;
            }
            _pollCount++;
            if (_pollCount % 6 == 1)
            {
                // Sparse heartbeat: enough to see how far the widget got.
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
                string user = _pendingUser;
                string pass = _pendingPass;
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
            ShowStatus(message);
        }

        private void ShowStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}
