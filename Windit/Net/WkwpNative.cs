using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Windit.Net
{
    /// <summary>
    /// P/Invoke bindings for the WebKit engine shipped with the MetroSurf
    /// project (https://github.com/MetroSurf/MetroSurf).
    ///
    /// The engine is two native libraries: wkwp.dll (the window/bridge layer)
    /// and webkit.dll (the WebKit renderer). Pages are rendered into a 32-bit
    /// pixel buffer that the app blits to the screen, and page events (load
    /// state, title, text editing, repaint requests) arrive through a single
    /// callback.
    ///
    /// The signatures below were taken from the MetroSurf application's own
    /// interop declarations and its engine protocol constants.
    /// </summary>
    public static class Wkwp
    {
        /// <summary>Native library name; the DLL must be at the package root.</summary>
        public const string Dll = "wkwp.dll";

        // ---- engine events (parameter "ev" of EventCallback) ----
        /// <summary>A page load started. value/text unused.</summary>
        public const int EventLoadStarted = 1;
        /// <summary>First response arrived; the page exists. text = current URL.</summary>
        public const int EventLoadCommitted = 2;
        /// <summary>Page fully loaded. text = current URL.</summary>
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
        /// <summary>Document size changed. text = size description.</summary>
        public const int EventContentsSize = 11;
        /// <summary>Text input focused. value = keyboard type, text = field text.</summary>
        public const int EventEditingStarted = 12;
        /// <summary>Text input lost focus.</summary>
        public const int EventEditingEnded = 13;
        /// <summary>Field text changed in the page. text = new text.</summary>
        public const int EventEditingChanged = 14;
        /// <summary>Selection inside a field changed. text = selection info.</summary>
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

        // ---- flags for wkwp_clear_data ----
        public const uint ClearCookies = 0x1;
        public const uint ClearLocalStorage = 0x2;
        public const uint ClearIndexedDB = 0x4;
        public const uint ClearCache = 0x8;
        public const uint ClearCacheStorage = 0x10;

        /// <summary>
        /// Engine event sink. Runs on an engine thread: marshal to the UI
        /// thread before touching any control.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public delegate void EventCallback(IntPtr user, IntPtr view, int ev, int value, IntPtr text);

        // ---- engine lifecycle ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int wkwp_init(string resourceDirectory, string dataDirectory,
            EventCallback callback, IntPtr user);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_set_memory_limit(int megabytes);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_memory_warning(int critical);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_restore_session(int restore);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_clear_data(uint flags);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int wkwp_add_user_script(string source, int atDocumentStart, int allFrames);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_remove_user_script(int id);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int wkwp_version();

        // ---- views ----
        /// <summary>Creates a software-rendered view of the given DIP size.
        /// The paint buffer must be (width*deviceScale) x (height*deviceScale).</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr wkwp_view_create(int width, int height, float deviceScale);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_destroy(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_resize(IntPtr view, int width, int height);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_suspend(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_resume(IntPtr view);

        /// <summary>Renders the page into pixels (32-bit BGRA, stride in bytes).
        /// Returns non-zero when new pixels were drawn.</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int wkwp_view_paint(IntPtr view, byte[] pixels,
            int width, int height, int stride);

        // ---- navigation ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_view_load_url(IntPtr view, string url);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_view_load_html(IntPtr view, string html, string baseUrl);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_stop(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_reload(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_go_back(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int wkwp_view_can_go_back(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_go_forward(IntPtr view);

        // ---- scripts and user agent ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_view_set_user_agent(IntPtr view, string userAgent);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int wkwp_view_get_user_agent(IntPtr view, StringBuilder result, int capacity);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int wkwp_view_run_script(IntPtr view, string script,
            StringBuilder result, int capacity);

        // ---- input ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_tap(IntPtr view, int x, int y);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_double_tap(IntPtr view, int x, int y);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_long_press(IntPtr view, int x, int y);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_touch(IntPtr view, int id, int x, int y, int phase);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_scroll_gesture(IntPtr view,
            int x, int y, int dx, int dy, int phase);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_zoom_gesture(IntPtr view,
            int x, int y, float scale, int phase);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_scroll_by(IntPtr view, int dx, int dy);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_key(IntPtr view, int virtualKey);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_blur(IntPtr view);

        // ---- text editing ----
        /// <summary>Sends the text of the on-screen editor to the focused field.</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_view_edit_text(IntPtr view, string text,
            int selectionStart, int selectionEnd, int sequence);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_select_all(IntPtr view);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_view_clear_selection(IntPtr view);

        // ---- file input ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_view_choose_files(IntPtr view, string paths);

        // ---- downloads ----
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern void wkwp_set_download_directory(string path);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_download_accept(int id);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void wkwp_download_cancel(int id);
    }
}