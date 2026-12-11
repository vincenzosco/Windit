using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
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

        /// <summary>File the user picked in the native picker, handed over by
        /// Application_Activated when the app resumes (WP8.1 continuation).
        /// The picker suspends the app, so the result cannot come back as the
        /// return value of the call.</summary>
        public static Windows.ApplicationModel.Activation.FileOpenPickerContinuationEventArgs PendingPickerResult;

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
            TryConsumePickerResult();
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
            if (!string.IsNullOrEmpty(name) && AuthService.AdoptWebLogin(token, 3600, name))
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
                    AdoptCodeText(code, "dropped file");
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

        // ------------------------------------------------------------ paste evidence

        // The code box is a plain native TextBox: the phone's own paste
        // (long-press menu and the keyboard suggestion) works on it. These
        // handlers only record what actually lands in the box and what the
        // phone clipboard really contains, so pasting can be verified from
        // the logs instead of guessed at.
        private void Code_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            AppLog.I("auth", "code_box_changed", "code box text changed, len=" +
                (CodeBox.Text == null ? 0 : CodeBox.Text.Length));
        }

        private void Code_GotFocus(object sender, RoutedEventArgs e)
        {
            string probe;
            try
            {
                bool has = Clipboard.ContainsText();
                string text = null;
                string getText = "";
                try { text = Clipboard.GetText(); }
                catch (Exception ex) { getText = " gettext_threw=" + ex.Message; }
                probe = "contains=" + has +
                    (text == null ? "" : " gettext_len=" + text.Length) + getText;
            }
            catch (Exception ex)
            {
                probe = "probe_threw=" + ex.Message;
            }
            AppLog.I("auth", "code_box_focus", "clipboard probe: " + probe);
        }

        // ------------------------------------------------------------ code file

        /// <summary>Fills the code box (or adopts an access token) with a code
        /// string that arrived from a file, and seeds the phone clipboard so
        /// the keyboard's own paste carries it too.</summary>
        private void AdoptCodeText(string code, string source)
        {
            code = (code ?? "").Trim();
            AppLog.I("auth", "code_load", source + " code len=" + code.Length);
            if (code.Length == 0)
            {
                return;
            }
            if (WebLoginEngine.IsAccessToken(code))
            {
                // Already-exchanged API token: adopt it right away.
                _busy = true;
                LoginButton.IsEnabled = false;
                ShowStatus(L10n.T("str_logging_in"));
                AdoptTokenAsync(code).ContinueWith(t =>
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (t.IsFaulted)
                        {
                            AppLog.LogException("auth", "code_load",
                                t.Exception == null ? new Exception("unknown") : t.Exception);
                            FinishLogin(L10n.T("str_login_network"));
                        }
                    })));
            }
            else
            {
                // Widget token: it goes in the code box for the sign-in button.
                CodeBox.Text = code;
                try { Clipboard.SetText(code); }
                catch (Exception clipEx)
                {
                    AppLog.W("auth", "code_load", "clipboard seed failed: " + clipEx.Message);
                }
                FileListPanel.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>Opens the native file picker (starts in Downloads, .txt
        /// only). PickSingleFileAsync is unavailable on the phone, so the
        /// picker suspends the app and the result returns through the
        /// continuation args, consumed in TryConsumePickerResult. If the
        /// picker cannot even start, falls back to listing the .txt files the
        /// app can reach.</summary>
        private async void LoadFile_Click(object sender, RoutedEventArgs e)
        {
            Exception failure = null;
            try
            {
                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                picker.ViewMode = Windows.Storage.Pickers.PickerViewMode.List;
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
                picker.FileTypeFilter.Add(".txt");
                picker.PickSingleFileAndContinue();
                AppLog.I("auth", "code_file_picker", "native picker opened");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            if (failure != null)
            {
                AppLog.LogException("auth", "code_file_picker", failure);
                await ScanCodeFilesAsync();
            }
        }

        /// <summary>Consumes the file picked before the app was suspended by
        /// the native picker and fills the code box with it.</summary>
        private async void TryConsumePickerResult()
        {
            var result = PendingPickerResult;
            PendingPickerResult = null;
            if (result == null)
            {
                return;
            }
            try
            {
                var files = result.Files;
                if (files != null && files.Count > 0)
                {
                    Windows.Storage.StorageFile file = files[0];
                    string code = await Windows.Storage.FileIO.ReadTextAsync(file);
                    AdoptCodeText(code, "picked " + file.Name);
                }
                else
                {
                    AppLog.I("auth", "code_file_picker", "picker returned no file");
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "code_file_picker", ex);
                ShowStatus(L10n.T("str_login_no_file"));
            }
        }

        /// <summary>Fallback for when the native picker cannot run: lists the
        /// .txt files the app can reach (SD card and its own storage) so the
        /// user still picks the code file with one tap.</summary>
        private async System.Threading.Tasks.Task ScanCodeFilesAsync()
        {
            try
            {
                FileListPanel.Children.Clear();
                var roots = new List<Windows.Storage.StorageFolder>();
                try { roots.Add(Windows.Storage.KnownFolders.RemovableDevices); }
                catch (Exception ex) { AppLog.W("auth", "code_scan", "no removable storage: " + ex.Message); }
                try { roots.Add(Windows.Storage.ApplicationData.Current.LocalFolder); }
                catch (Exception ex) { AppLog.W("auth", "code_scan", "no local folder: " + ex.Message); }

                int found = 0;
                foreach (Windows.Storage.StorageFolder root in roots)
                {
                    var files = await root.GetFilesAsync();
                    foreach (Windows.Storage.StorageFile f in files)
                    {
                        if (!f.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        Windows.Storage.StorageFile file = f;
                        var button = new Button
                        {
                            Content = f.Name,
                            HorizontalAlignment = HorizontalAlignment.Stretch
                        };
                        button.Click += delegate { ReadCodeFileAsync(file); };
                        FileListPanel.Children.Add(button);
                        found++;
                    }
                }
                AppLog.I("auth", "code_scan", "fallback found " + found + " txt files");
                FileListPanel.Visibility = found > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (found == 0)
                {
                    ShowStatus(L10n.T("str_login_no_file"));
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "code_scan", ex);
                ShowStatus(L10n.T("str_login_no_file"));
            }
        }

        /// <summary>Reads a .txt file chosen from the fallback list.</summary>
        private async void ReadCodeFileAsync(Windows.Storage.StorageFile file)
        {
            try
            {
                string code = await Windows.Storage.FileIO.ReadTextAsync(file);
                AdoptCodeText(code, "scan " + file.Name);
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "code_read", ex);
                ShowStatus(L10n.T("str_login_no_file"));
            }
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
