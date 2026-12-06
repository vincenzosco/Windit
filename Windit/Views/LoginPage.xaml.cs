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
    /// (see WebLoginEngine): a synthetic page in the in-app WebKit view runs
    /// the real reCAPTCHA widget, and the login form goes to the same endpoint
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
        private bool _crashHandled;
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
            _crashHandled = false;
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
                // A synthetic page on a reddit origin: the engine never
                // downloads reddit's own HTML (its anti-bot layer answers
                // this browser with a JS challenge that crashes it).
                Browser.LoadHtml(WebLoginEngine.BuildPageHtml(), WebLoginEngine.PageOrigin);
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
                // Every step is isolated and logged: the last entry before a
                // failure names the exact call that caused it.
                TryScript("web_login_ready", "document.readyState || '?'");
                TryScript("web_login_cookies",
                    WebLoginEngine.BuildCookieScript(WebSession.SnapshotCookies()));
                TryScript("web_login_boot", WebLoginEngine.BuildBootstrapScript());
                if (_autoSubmit)
                {
                    // Fill the page form with the typed credentials and press
                    // its button with a real tap: the widget sees genuine user
                    // interaction, which its token must carry.
                    TryScript("web_login_fill",
                        WebLoginEngine.BuildSubmitScript(_pendingUser, _pendingPass));
                    TapSignInButton();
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
                string result = Browser.RunScript(script);
                AppLog.D("auth", tag, "result=" + (result ?? "null"));
                return result;
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", tag, ex);
                return null;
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
            if (_crashHandled)
            {
                return; // one crash, one report: the engine cascades otherwise
            }
            _crashHandled = true;
            if (_busy)
            {
                StopPolling();
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        /// <summary>Presses the page's sign-in button with a real touch tap,
        /// resolved through the button's own rectangle.</summary>
        private void TapSignInButton()
        {
            try
            {
                string rect = Browser.RunScript(
                    "(function(){var b=document.getElementById('windit_go');" +
                    "if(!b){return '';}" +
                    "var r=b.getBoundingClientRect();" +
                    "return Math.round(r.left+r.width/2)+','+Math.round(r.top+r.height/2);})()");
                int comma = (rect ?? "").IndexOf(',');
                int x;
                int y;
                if (comma > 0 &&
                    int.TryParse(rect.Substring(0, comma), out x) &&
                    int.TryParse(rect.Substring(comma + 1), out y))
                {
                    Browser.TapPage(x, y);
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "web_login_tap", ex);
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
                // Credentials: those typed into the native form, or - for the
                // in-page path - those the page holds.
                string user = _pendingUser;
                string pass = _pendingPass;
                if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
                {
                    user = Browser.RunScript("window.__winditValue ? window.__winditValue('windit_user') : ''");
                    pass = Browser.RunScript("window.__winditValue ? window.__winditValue('windit_pass') : ''");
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