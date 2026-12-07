using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Phone.Controls;
using Windit.Json;
using Windit.Logging;
using Windit.Net;
using Windit.Util;

namespace Windit.Views
{
    /// <summary>
    /// Sign-in page. The user types username/email and password into the
    /// native form and pastes a captcha code generated on a PC (see
    /// tools/pc-login): the code is a real reCAPTCHA token minted in a real
    /// browser on the reddit origin, which no phone browser engine can do.
    /// The token is bound to the origin, not to a device, so the app posts
    /// the login itself over its own HTTP stack (WebLoginEngine) - the same
    /// endpoint the website uses. No OAuth app registration is involved and
    /// no credential ever leaves the phone.
    ///
    /// A code can also arrive as a file (pc_login.txt in the isolated
    /// storage root, dropped over USB with ISETool): widget tokens fill the
    /// box, already-exchanged access tokens are adopted directly.
    /// </summary>
    public partial class LoginPage : PhoneApplicationPage
    {
        /// <summary>Isolated-storage file the PC companion can drop the code
        /// into (over USB) instead of the user pasting it.</summary>
        private const string DropFileName = "pc_login.txt";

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
            TryAdoptDroppedCode();
        }

        // ------------------------------------------------------------ entries

        /// <summary>Sign in with the native form plus the pasted code.</summary>
        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            string user = (UsernameBox.Text ?? string.Empty).Trim();
            string pass = PasswordBox.Password;
            string code = (CodeBox.Text ?? string.Empty).Trim();
            if (user.Length == 0 || pass.Length == 0)
            {
                ShowStatus(L10n.T("str_login_missing"));
                return;
            }
            if (code.Length == 0)
            {
                ShowStatus(L10n.T("str_login_code_missing"));
                return;
            }

            _busy = true;
            LoginButton.IsEnabled = false;
            ShowStatus(L10n.T("str_logging_in"));
            try
            {
                if (WebLoginEngine.IsAccessToken(code))
                {
                    // The PC companion did the whole login and handed over the
                    // API token: just adopt it and learn the account name.
                    await AdoptTokenAsync(code);
                }
                else
                {
                    // The code is a widget token: the app performs the real web
                    // login itself, credentials included.
                    AppLog.I("auth", "web_login_start", "login with a PC-minted widget token");
                    WebLoginEngine.LoginOutcome outcome =
                        await WebLoginEngine.PostLoginAsync(user, pass, code);
                    if (outcome.Ok)
                    {
                        FinishAsSignedIn(outcome.Username);
                        return;
                    }
                    AppLog.W("auth", "login_failed", "web login error " + outcome.Error);
                    FinishLogin(MessageFor(outcome.Error));
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login_click", ex);
                FinishLogin(L10n.T("str_login_network"));
            }
        }

        /// <summary>Adopts an already-exchanged API token, resolving the
        /// account name from the API when needed.</summary>
        private async System.Threading.Tasks.Task AdoptTokenAsync(string token)
        {
            AppLog.I("auth", "login_token_adopt", "adopting a PC-exchanged access token");
            string name = await FetchMeAsync(token);
            if (AuthService.AdoptWebLogin(token, 3600, name))
            {
                FinishAsSignedIn(name ?? AuthService.Username);
                return;
            }
            AppLog.W("auth", "login_failed", "token rejected by the app");
            FinishLogin(L10n.Format("str_login_failed", "token"));
        }

        /// <summary>Best-effort account name for a bearer token.</summary>
        private async System.Threading.Tasks.Task<string> FetchMeAsync(string token)
        {
            try
            {
                var headers = new Dictionary<string, string>();
                headers["Authorization"] = "bearer " + token;
                HttpResult result = await HttpService.GetAsync(
                    "https://oauth.reddit.com/api/v1/me", headers);
                if (result != null && result.Body != null)
                {
                    object parsed = MiniJson.Parse(result.Body);
                    var map = parsed as Dictionary<string, object>;
                    object name;
                    if (map != null && map.TryGetValue("name", out name))
                    {
                        return name as string;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "login_me", ex);
            }
            return null;
        }

        // ------------------------------------------------------------ dropped code

        /// <summary>Adopts a code dropped into the isolated storage root over
        /// USB (ISETool). Access tokens are adopted directly, widget tokens
        /// fill the code box for the sign-in button.</summary>
        private void TryAdoptDroppedCode()
        {
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.FileExists(DropFileName))
                    {
                        return;
                    }
                    string code;
                    using (var reader = new StreamReader(
                        new IsolatedStorageFileStream(DropFileName, FileMode.Open, FileAccess.Read, store)))
                    {
                        code = (reader.ReadToEnd() ?? "").Trim();
                    }
                    store.DeleteFile(DropFileName);
                    AppLog.I("auth", "pc_code_file", "dropped code len=" + code.Length);
                    if (code.Length == 0)
                    {
                        return;
                    }
                    if (WebLoginEngine.IsAccessToken(code))
                    {
                        _busy = true;
                        LoginButton.IsEnabled = false;
                        ShowStatus(L10n.T("str_logging_in"));
                        AdoptTokenAsync(code).ContinueWith(t =>
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (t.IsFaulted)
                                {
                                    AppLog.LogException("auth", "pc_code_adopt",
                                        t.Exception == null ? new Exception("unknown") : t.Exception);
                                    FinishLogin(L10n.T("str_login_network"));
                                }
                            })));
                    }
                    else
                    {
                        CodeBox.Text = code;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "pc_code_file", ex);
            }
        }

        // ------------------------------------------------------------ result

        private void FinishAsSignedIn(string name)
        {
            string who = name ?? AuthService.Username ?? "?";
            AppLog.I("auth", "login_ok", "signed in as u/" + who);
            MessageBox.Show(L10n.Format("str_login_success", who),
                L10n.T("str_sign_in"), MessageBoxButton.OK);
            _busy = false;
            if (NavigationService.CanGoBack)
            {
                NavigationService.GoBack();
            }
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

        // Fills the code box with the clipboard text. On WP8.1 the clipboard
        // is often still owned by the on-screen keyboard at the moment the
        // button is tapped, so the read is retried a few times over the next
        // couple of seconds instead of failing once and giving up.
        private DispatcherTimer _pasteRetry;
        private int _pasteTries;

        private void Paste_Click(object sender, RoutedEventArgs e)
        {
            // Leave the text boxes so the on-screen keyboard dismisses and
            // releases the clipboard.
            try { PasteButton.Focus(); } catch { }
            _pasteTries = 0;
            TryPasteFromClipboard();
        }

        private void TryPasteFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string text = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(text))
                    {
                        CodeBox.Text = text.Trim();
                        AppLog.I("auth", "login_paste", "clipboard pasted into the code box");
                        StopPasteRetry();
                        return;
                    }
                }
                AppLog.W("auth", "login_paste", "clipboard has no text (try " + (_pasteTries + 1) + ")");
            }
            catch (Exception ex)
            {
                AppLog.W("auth", "login_paste", "clipboard read failed (try " + (_pasteTries + 1) + "): " + ex.Message);
            }

            _pasteTries++;
            if (_pasteTries < 4)
            {
                if (_pasteRetry == null)
                {
                    _pasteRetry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    _pasteRetry.Tick += (s, a) => TryPasteFromClipboard();
                }
                _pasteRetry.Start();
            }
            else
            {
                StopPasteRetry();
                ShowStatus(L10n.T("str_login_clipboard_empty"));
            }
        }

        private void StopPasteRetry()
        {
            if (_pasteRetry != null) { _pasteRetry.Stop(); }
        }

        private void FinishLogin(string message)
        {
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
