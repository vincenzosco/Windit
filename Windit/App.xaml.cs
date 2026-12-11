using System;
using System.Windows;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Shell;
using Windit.Logging;
using Windit.Services;
using Windit.Themes;

namespace Windit
{
    /// <summary>
    /// Application shell. Responsibilities:
    ///  - open the isolated-storage log session (detailed logging),
    ///  - apply the saved Windit theme extracted from the Android app,
    ///  - host the PhoneApplicationFrame (the platform navigates to the
    ///    NavigationPage declared in WMAppManifest.xml = MainPage.xaml),
    ///  - log lifecycle and unhandled exceptions.
    /// </summary>
    public partial class App : Application
    {
        public static PhoneApplicationFrame RootFrame { get; private set; }

        private bool _phoneApplicationInitialized;

        public App()
        {
            // The log session is opened BEFORE the XAML is parsed so that any
            // parse failure in InitializeComponent leaves evidence in the
            // isolated storage instead of a silent startup crash.
            AppLog.Open();
            UnhandledException += Application_UnhandledException;
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[Windit] XAML PARSE FAILED: " + ex);
                AppLog.LogException("app", "xaml_parse_failed", ex);
                AppLog.Close("xaml parse failure");
                try { MessageBox.Show("XAML parse failed:\n" + ex, "Windit", MessageBoxButton.OK); }
                catch (Exception) { }
                throw;
            }

            // Language: follow the phone settings automatically (it/en/pl,
            // fallback en). The UI strings dictionary must be merged before any
            // page parses its {StaticResource str_*} references.
            try
            {
                string lang = "en";
                try { lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; }
                catch (Exception) { }
                if (lang != "it" && lang != "en" && lang != "pl") { lang = "en"; }
                Windit.Util.L10n.Language = lang;
                ResourceDictionary strings = LoadDictionary("Strings_" + lang + ".xaml");
                Resources.MergedDictionaries.Add(strings);
                AppLog.I("i18n", "language", "ui language: " + lang +
                    " (phone: " + System.Globalization.CultureInfo.CurrentUICulture.Name + ")");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[Windit] I18N LOAD FAILED: " + ex);
                AppLog.LogException("i18n", "language_failed", ex);
            }

            // Theme + icon dictionaries are loaded here (not in App.xaml) so a
            // resource failure is catchable, logged and visible instead of
            // crashing the app before any diagnostics exist.
            try
            {
                ResourceDictionary theme = LoadDictionary("Theme_alienblue.xaml");
                ResourceDictionary icons = LoadDictionary("WinditIcons.xaml");
                Resources.MergedDictionaries.Add(theme);
                Resources.MergedDictionaries.Add(icons);
                AppLog.I("app", "theme_bootstrap", "theme + icon dictionaries loaded");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[Windit] THEME BOOTSTRAP FAILED: " + ex);
                AppLog.LogException("app", "theme_bootstrap_failed", ex);
                try { MessageBox.Show("Resource bootstrap failed:\n" + ex, "Windit", MessageBoxButton.OK); }
                catch (Exception) { }
            }

            try
            {
                SettingsService.ApplyToRuntime();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[Windit] settings failed: " + ex);
            }
            AppLog.I("app", "boot", "application starting");

            ThemeManager.Current = (ThemeManager)Resources["ThemeManager"];
            ThemeManager.Current.ApplyTheme(SettingsService.Theme);
            ThemeManager.Current.FontScale = SettingsService.FontScale;

            Startup += InitializePhoneApplication;
            // native connectivity tracking (DeviceNetworkInformation)
            Microsoft.Phone.Net.NetworkInformation.DeviceNetworkInformation.NetworkAvailabilityChanged +=
                (s, ev) => AppLog.I("net", "net_availability", ev.NotificationType.ToString());
            // Launching/Activated/Deactivated/Closing are wired by the
            // PhoneApplicationService declared in App.xaml.
        }


        // ------------------------------------------------------------ frame

        /// <summary>Loads a resource dictionary trying both URI forms the phone
        /// runtime accepts (absolute component URI first, then relative).</summary>
        private static ResourceDictionary LoadDictionary(string fileName)
        {
            Exception last = null;
            string[] uris = new string[]
            {
                "/Windit;component/Themes/" + fileName,
                "Themes/" + fileName
            };
            for (int i = 0; i < uris.Length; i++)
            {
                try
                {
                    var dictionary = new ResourceDictionary();
                    Application.LoadComponent(dictionary, new Uri(uris[i], UriKind.Relative));
                    System.Diagnostics.Debug.WriteLine("[Windit] loaded " + uris[i]);
                    return dictionary;
                }
                catch (Exception ex)
                {
                    last = ex;
                    System.Diagnostics.Debug.WriteLine("[Windit] load failed for " + uris[i] + ": " + ex.Message);
                }
            }
            throw last;
        }

        private void InitializePhoneApplication(object sender, StartupEventArgs e)
        {
            if (_phoneApplicationInitialized)
            {
                return;
            }
            RootFrame = new PhoneApplicationFrame();
            RootFrame.NavigationFailed += RootFrame_NavigationFailed;
            RootVisual = RootFrame;
            _phoneApplicationInitialized = true;
            AppLog.I("app", "frame", "phone application frame ready");
        }

        private void RootFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            AppLog.E("app", "navigation_failed", e.Uri == null ? "unknown" : e.Uri.ToString());
            if (e.Exception != null)
            {
                AppLog.LogException("app", "navigation_failed", e.Exception);
            }
            // tell the user: a silent failure looks like a dead button
            try
            {
                MessageBox.Show(Windit.Util.L10n.T("str_navigation_failed"),
                    "Windit", MessageBoxButton.OK);
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------ lifecycle

        private void Application_Launching(object sender, LaunchingEventArgs e)
        {
            AppLog.I("app", "launching", "application launching");
            RegisterContractHandler();
        }

        private void Application_Activated(object sender, ActivatedEventArgs e)
        {
            // warm launch after tombstoning: the log session is re-opened and a
            // marker records that this instance was restored
            AppLog.Open();
            AppLog.I("app", "activated", e.IsApplicationInstancePreserved ? "warm activation" : "cold activation (tombstoned)");
            if (!e.IsApplicationInstancePreserved)
            {
                int keys = Microsoft.Phone.Shell.PhoneApplicationService.Current.State.Count;
                AppLog.I("app", "tombstone_restore", "tombstoned instance restored, " + keys + " state values preserved");
            }
            SettingsService.ApplyToRuntime();
            RegisterContractHandler();
        }

        // The native file picker suspends the app and delivers the picked file
        // through this contract event (WP8.1 Silverlight continuation pattern:
        // Application_Activated never sees the picker result on Silverlight).
        private void RegisterContractHandler()
        {
            var service = Microsoft.Phone.Shell.PhoneApplicationService.Current;
            service.ContractActivated -= Application_ContractActivated;
            service.ContractActivated += Application_ContractActivated;
        }

        private void Application_ContractActivated(object sender,
            Windows.ApplicationModel.Activation.IActivatedEventArgs e)
        {
            var picked = e as Windows.ApplicationModel.Activation.FileOpenPickerContinuationEventArgs;
            if (picked != null)
            {
                Views.LoginPage.PendingPickerResult = picked;
                AppLog.I("app", "picker_continuation", "file picker result received");
            }
            else
            {
                AppLog.I("app", "picker_continuation", "contract activation ignored, kind=" + e.Kind);
            }
        }

        private void Application_Deactivated(object sender, DeactivatedEventArgs e)
        {
            var state = Microsoft.Phone.Shell.PhoneApplicationService.Current.State;
            state["windit.deactivated_at"] = DateTime.UtcNow.ToString("o");
            AppLog.I("app", "deactivated", "application deactivated, state bag saved (" + state.Count + " keys)");
            AppLog.Close("deactivated");
        }

        private void Application_Closing(object sender, ClosingEventArgs e)
        {
            AppLog.I("app", "closing", "application closing");
            AppLog.Close("closing");
        }

        private void Application_UnhandledException(object sender, ApplicationUnhandledExceptionEventArgs e)
        {
            AppLog.LogException("app", "unhandled", e.ExceptionObject);
            AppLog.Close("unhandled exception");
            if (System.Diagnostics.Debugger.IsAttached)
            {
                System.Diagnostics.Debugger.Break();
            }
            // keep the app alive for the user; the error is on record in the logs
            e.Handled = true;
        }
    }
}