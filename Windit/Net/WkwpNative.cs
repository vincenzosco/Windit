using System;
using System.Text;

namespace Windit.Net
{
    /// <summary>
    /// Managed facade over the WebKit engine shipped with the MetroSurf
    /// project (https://github.com/MetroSurf/MetroSurf).
    ///
    /// The engine is two native libraries: wkwp.dll (bridge layer) and
    /// webkit.dll (the WebKit renderer). The Windows Phone Silverlight
    /// runtime cannot P/Invoke native DLLs, so all calls go through the
    /// Windit.WebKit native WinRT component, which loads wkwp.dll and
    /// forwards the engine events back here.
    ///
    /// Signatures follow the MetroSurf application's own interop
    /// declarations and engine protocol constants.
    /// </summary>
    public static class Wkwp
    {
        // ---- engine events (parameter "ev" of the engine callback) ----
        /// <summary>A page load started.</summary>
        public const int EventLoadStarted = 1;
        /// <summary>First response arrived; the page exists.</summary>
        public const int EventLoadCommitted = 2;
        /// <summary>Page fully loaded.</summary>
        public const int EventLoadFinished = 3;
        /// <summary>Load failed. text = error description.</summary>
        public const int EventLoadFailed = 4;
        /// <summary>Document title changed. text = new title.</summary>
        public const int EventTitleChanged = 5;
        /// <summary>The page needs a repaint (call wkwp_view_paint).</summary>
        public const int EventNeedsDisplay = 6;
        /// <summary>console.log from the page. text = message.</summary>
        public const int EventConsole = 7;
        /// <summary>window.alert. text = message.</summary>
        public const int EventAlert = 8;
        /// <summary>Load progress. value = percent (0-100).</summary>
        public const int EventProgress = 9;
        /// <summary>Document size changed.</summary>
        public const int EventContentsSize = 11;
        /// <summary>Text input focused. value = keyboard type, text = field text.</summary>
        public const int EventEditingStarted = 12;
        /// <summary>Text input lost focus.</summary>
        public const int EventEditingEnded = 13;
        /// <summary>Field text changed in the page. text = new text.</summary>
        public const int EventEditingChanged = 14;
        /// <summary>Selection inside a field changed.</summary>
        public const int EventSelectionChanged = 15;
        /// <summary>The web process crashed.</summary>
        public const int EventPageCrashed = 16;
        /// <summary>Full screen state changed. value = on/off.</summary>
        public const int EventFullscreenChanged = 24;

        // ---- gesture phases (parameter "phase" of scroll/zoom/touch) ----
        public const int PhaseBegan = 1;
        public const int PhaseChanged = 2;
        public const int PhaseEnded = 3;
        public const int PhaseCancelled = 4;

        // ---- touch phases (parameter "phase" of wkwp_view_touch) ----
        public const int TouchDown = 1;
        public const int TouchMove = 2;
        public const int TouchUp = 3;
        public const int TouchCancel = 4;

        // ---- keyboard types (parameter "value" of EventEditingStarted) ----
        public const int KeyboardText = 0;
        public const int KeyboardUrl = 1;
        public const int KeyboardEmail = 2;
        public const int KeyboardNumber = 3;
        public const int KeyboardPhone = 4;
        public const int KeyboardPassword = 5;
        public const int KeyboardSearch = 6;
        public const int KeyboardMultiline = 7;
        /// <summary>Flag: the keyboard was requested by a user gesture.</summary>
        public const int KeyboardUserGesture = 0x100;

        // ---- flags for ClearData ----
        public const uint ClearCookies = 0x1;
        public const uint ClearLocalStorage = 0x2;
        public const uint ClearIndexedDB = 0x4;
        public const uint ClearCache = 0x8;
        public const uint ClearCacheStorage = 0x10;

        /// <summary>
        /// Engine event sink. It runs on an engine thread: the caller must
        /// marshal to the UI thread before touching any control.
        /// </summary>
        public delegate void EventCallback(long view, int ev, int value, string text);

        private static EventCallback _callback;

        // ---- engine lifecycle ----

        /// <summary>Starts the engine. Returns 0 on success.</summary>
        public static int wkwp_init(string resourceDirectory, string dataDirectory,
            EventCallback callback)
        {
            _callback = callback;
            WinditWebKit.WkwpEngine.Callback = OnEngineEvent;
            return WinditWebKit.WkwpEngine.Init(resourceDirectory, dataDirectory);
        }

        private static void OnEngineEvent(long view, int ev, int value, string text)
        {
            EventCallback callback = _callback;
            if (callback != null)
            {
                callback(view, ev, value, text);
            }
        }

        public static int wkwp_version()
        {
            return WinditWebKit.WkwpEngine.Version;
        }

        public static void wkwp_set_memory_limit(int megabytes)
        {
            WinditWebKit.WkwpEngine.SetMemoryLimit(megabytes);
        }

        public static void wkwp_memory_warning(int critical)
        {
            WinditWebKit.WkwpEngine.MemoryWarning(critical);
        }

        public static void wkwp_restore_session(int restore)
        {
            WinditWebKit.WkwpEngine.RestoreSession(restore != 0);
        }

        public static void wkwp_clear_data(uint flags)
        {
            WinditWebKit.WkwpEngine.ClearData(flags);
        }

        // ---- views ----

        /// <summary>Creates a software-rendered view of the given DIP size.</summary>
        public static IntPtr wkwp_view_create(int width, int height, float deviceScale)
        {
            return new IntPtr(WinditWebKit.WkwpEngine.CreateView(width, height, deviceScale));
        }

        public static void wkwp_view_destroy(IntPtr view)
        {
            WinditWebKit.WkwpEngine.DestroyView(view.ToInt64());
        }

        public static void wkwp_view_resize(IntPtr view, int width, int height)
        {
            WinditWebKit.WkwpEngine.Resize(view.ToInt64(), width, height);
        }

        public static void wkwp_view_suspend(IntPtr view)
        {
            WinditWebKit.WkwpEngine.Suspend(view.ToInt64());
        }

        public static void wkwp_view_resume(IntPtr view)
        {
            WinditWebKit.WkwpEngine.Resume(view.ToInt64());
        }

        /// <summary>Renders the page into pixels (32-bit BGRA, stride in bytes).</summary>
        public static int wkwp_view_paint(IntPtr view, byte[] pixels,
            int width, int height, int stride)
        {
            return WinditWebKit.WkwpEngine.Paint(view.ToInt64(), pixels, width, height, stride)
                ? 1 : 0;
        }

        // ---- navigation ----

        public static void wkwp_view_load_url(IntPtr view, string url)
        {
            WinditWebKit.WkwpEngine.LoadUrl(view.ToInt64(), url);
        }

        public static void wkwp_view_load_html(IntPtr view, string html, string baseUrl)
        {
            WinditWebKit.WkwpEngine.LoadHtml(view.ToInt64(), html, baseUrl);
        }

        public static void wkwp_view_stop(IntPtr view)
        {
            WinditWebKit.WkwpEngine.Stop(view.ToInt64());
        }

        public static void wkwp_view_reload(IntPtr view)
        {
            WinditWebKit.WkwpEngine.Reload(view.ToInt64());
        }

        public static void wkwp_view_go_back(IntPtr view)
        {
            WinditWebKit.WkwpEngine.GoBack(view.ToInt64());
        }

        public static int wkwp_view_can_go_back(IntPtr view)
        {
            return WinditWebKit.WkwpEngine.CanGoBack(view.ToInt64()) ? 1 : 0;
        }

        public static void wkwp_view_go_forward(IntPtr view)
        {
            WinditWebKit.WkwpEngine.GoForward(view.ToInt64());
        }

        // ---- scripts and user agent ----

        public static void wkwp_view_set_user_agent(IntPtr view, string userAgent)
        {
            WinditWebKit.WkwpEngine.SetUserAgent(view.ToInt64(), userAgent);
        }

        /// <summary>Runs a JavaScript snippet; the string result is appended
        /// to <paramref name="result"/>.</summary>
        public static int wkwp_view_run_script(IntPtr view, string script,
            StringBuilder result, int capacity)
        {
            string value = WinditWebKit.WkwpEngine.RunScript(view.ToInt64(), script);
            if (result != null && value != null)
            {
                result.Length = 0;
                result.Append(value);
            }
            return value == null ? 0 : 1;
        }

        // ---- input ----

        public static void wkwp_view_tap(IntPtr view, int x, int y)
        {
            WinditWebKit.WkwpEngine.Tap(view.ToInt64(), x, y);
        }

        public static void wkwp_view_double_tap(IntPtr view, int x, int y)
        {
            WinditWebKit.WkwpEngine.DoubleTap(view.ToInt64(), x, y);
        }

        public static void wkwp_view_long_press(IntPtr view, int x, int y)
        {
            WinditWebKit.WkwpEngine.LongPress(view.ToInt64(), x, y);
        }

        public static void wkwp_view_touch(IntPtr view, int id, int x, int y, int phase)
        {
            WinditWebKit.WkwpEngine.Touch(view.ToInt64(), id, x, y, phase);
        }

        public static void wkwp_view_scroll_gesture(IntPtr view,
            int x, int y, int dx, int dy, int phase)
        {
            WinditWebKit.WkwpEngine.ScrollGesture(view.ToInt64(), x, y, dx, dy, phase);
        }

        public static void wkwp_view_zoom_gesture(IntPtr view,
            int x, int y, float scale, int phase)
        {
            WinditWebKit.WkwpEngine.ZoomGesture(view.ToInt64(), x, y, scale, phase);
        }

        public static void wkwp_view_key(IntPtr view, int virtualKey)
        {
            WinditWebKit.WkwpEngine.Key(view.ToInt64(), virtualKey);
        }

        public static void wkwp_view_blur(IntPtr view)
        {
            WinditWebKit.WkwpEngine.Blur(view.ToInt64());
        }

        // ---- text editing ----

        /// <summary>Sends the text of the on-screen editor to the focused field.</summary>
        public static void wkwp_view_edit_text(IntPtr view, string text,
            int selectionStart, int selectionEnd, int sequence)
        {
            WinditWebKit.WkwpEngine.EditText(view.ToInt64(), text,
                selectionStart, selectionEnd, sequence);
        }
    }
}