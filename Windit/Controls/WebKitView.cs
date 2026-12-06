using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Windit.Logging;
using Windit.Net;

namespace Windit.Controls
{
    /// <summary>
    /// A web view backed by the WebKit engine (MetroSurf's wkwp.dll/webkit.dll).
    ///
    /// The engine renders every frame into a 32-bit pixel buffer; this control
    /// blits the buffer into a WriteableBitmap and forwards touch, gesture and
    /// keyboard input back to the engine. Full modern JavaScript runs, so the
    /// reddit web login works here (the built-in IE Mobile browser cannot run
    /// it).
    /// </summary>
    public sealed class WebKitView : UserControl
    {
        /// <summary>Bound on automatic engine startup retries after a failure.</summary>
        private const int MaxEngineInitAttempts = 3;

        private static bool _engineReady;
        private static int _engineInitAttempts;

        /// <summary>Engine event routing: which control owns which native view handle.</summary>
        private static readonly Dictionary<long, WebKitView> LiveViews = new Dictionary<long, WebKitView>();

        private IntPtr _view = IntPtr.Zero;
        private readonly Image _surface;
        private readonly TextBox _editBox;
        private readonly PasswordBox _editPassword;
        private WriteableBitmap _bitmap;
        private byte[] _pixels;
        private int _bufferW;
        private int _bufferH;
        private float _scale = 1.0f;
        private int _editSequence;
        private bool _editing;
        private bool _paintQueued;
        private bool _engineErrorRaised;

        /// <summary>Raised when a page finished loading. Argument: the page URL.</summary>
        public event EventHandler<string> LoadFinished;
        /// <summary>Raised when a page started loading. Argument: the page URL.</summary>
        public event EventHandler<string> LoadStarted;
        /// <summary>Raised on load errors. Argument: the error description.</summary>
        public event EventHandler<string> LoadFailed;
        /// <summary>The renderer process crashed (the view is unusable).</summary>
        public event EventHandler<string> PageCrashed;
        /// <summary>Raised when the document title changes.</summary>
        public event EventHandler<string> TitleChanged;

        public WebKitView()
        {
            _surface = new Image
            {
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _editBox = new TextBox
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(6),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            _editBox.TextChanged += Edit_Changed;
            _editBox.KeyDown += Edit_KeyDown;

            _editPassword = new PasswordBox
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(6),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            _editPassword.PasswordChanged += Edit_Changed;
            _editPassword.KeyDown += Edit_KeyDown;

            Grid root = new Grid();
            root.Children.Add(_surface);
            root.Children.Add(_editBox);
            root.Children.Add(_editPassword);
            Content = root;

            SizeChanged += WebKitView_SizeChanged;
            Tap += WebKitView_Tap;
            DoubleTap += WebKitView_DoubleTap;
            Hold += WebKitView_Hold;
            ManipulationStarted += WebKitView_ManipulationStarted;
            ManipulationDelta += WebKitView_ManipulationDelta;
            ManipulationCompleted += WebKitView_ManipulationCompleted;
            Unloaded += WebKitView_Unloaded;
        }

        // ------------------------------------------------------------ engine

        /// <summary>
        /// Starts the WebKit engine once for the whole app. Returns false while
        /// the engine is not ready; startup failures are logged and retried on
        /// later calls, up to MaxEngineInitAttempts times.
        /// </summary>
        private static bool EnsureEngine()
        {
            if (_engineReady)
            {
                return true;
            }
            if (_engineInitAttempts >= MaxEngineInitAttempts)
            {
                return false; // already failed for good, do not hammer the native engine
            }
            _engineInitAttempts++;
            // resources (icudt77l.dat, cacert.pem) ship at the package root,
            // profile data goes to the app local folder
            string resources = GetInstallPath();
            string data = GetLocalPath();
            if (resources.Length == 0 || data.Length == 0)
            {
                // empty paths make the native init fail without a usable error
                AppLog.E("net", "webkit_init", "engine paths unavailable, resources='" + resources + "' data='" + data + "'");
                return false;
            }
            // wkwp_init returns 0 on success: only then may the engine be
            // marked ready, so a startup failure is logged and retryable
            // instead of silent and permanent
            int rc = Wkwp.wkwp_init(resources, data, OnEngineEvent);
            if (rc != 0)
            {
                AppLog.E("net", "webkit_init_failed", "wkwp_init returned " + rc);
                return false;
            }
            Wkwp.wkwp_set_memory_limit(120);
            _engineReady = true;
            AppLog.I("net", "webkit_init", "webkit engine started, resources=" + resources);
            return true;
        }

        /// <summary>Install folder physical path (engine data files).</summary>
        private static string GetInstallPath()
        {
            try
            {
                return Windows.ApplicationModel.Package.Current.InstalledLocation.Path;
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "webkit_respath", ex);
                return "";
            }
        }

        /// <summary>Local folder physical path (profile/cookies for the engine).</summary>
        private static string GetLocalPath()
        {
            try
            {
                // Windows.Storage is available to Silverlight 8.1 apps
                return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "webkit_datapath", ex);
                return "";
            }
        }

        /// <summary>
        /// Engine event sink. It runs on an engine thread, so every event is
        /// marshalled to the UI thread before it touches any control.
        /// </summary>
        private static void OnEngineEvent(long view, int ev, int value, string message)
        {
            // Route each event to the control that owns the originating view
            // handle: with several views alive the old "last active" shortcut
            // delivered events to the wrong instance.
            WebKitView self;
            lock (LiveViews)
            {
                LiveViews.TryGetValue(view, out self);
            }
            if (self == null)
            {
                return;
            }
            self.Dispatcher.BeginInvoke(new Action(() => self.HandleEvent(ev, value, message)));
        }

        private void HandleEvent(int ev, int value, string message)
        {
            if (_view == IntPtr.Zero)
            {
                return; // view already destroyed: drop the stale marshalled event
            }
            switch (ev)
            {
                case Wkwp.EventNeedsDisplay:
                    PaintNow();
                    break;

                case Wkwp.EventLoadStarted:
                    if (LoadStarted != null)
                    {
                        LoadStarted(this, message ?? GetUrl());
                    }
                    break;

                case Wkwp.EventLoadCommitted:
                    // first response arrived, page still loading: repaint only
                    // and raise LoadFinished for the fully loaded page alone
                    PaintNow();
                    break;

                case Wkwp.EventLoadFinished:
                    PaintNow();
                    if (LoadFinished != null)
                    {
                        LoadFinished(this, message ?? GetUrl());
                    }
                    break;

                case Wkwp.EventLoadFailed:
                    PaintNow();
                    if (LoadFailed != null)
                    {
                        LoadFailed(this, message ?? "load failed");
                    }
                    break;

                case Wkwp.EventTitleChanged:
                    if (TitleChanged != null)
                    {
                        TitleChanged(this, message);
                    }
                    break;

                case Wkwp.EventEditingStarted:
                    ShowEditor(value, message);
                    break;

                case Wkwp.EventEditingChanged:
                    if (_editing && message != null)
                    {
                        if (_editBox.Visibility == Visibility.Visible)
                        {
                            if (_editBox.Text != message)
                            {
                                _editBox.Text = message;
                            }
                        }
                        else if (_editPassword.Visibility == Visibility.Visible)
                        {
                            if (_editPassword.Password != message)
                            {
                                _editPassword.Password = message;
                            }
                        }
                    }
                    break;

                case Wkwp.EventEditingEnded:
                    HideEditor();
                    break;

                case Wkwp.EventAlert:
                    if (!string.IsNullOrEmpty(message))
                    {
                        MessageBox.Show(message);
                    }
                    break;

                case Wkwp.EventPageCrashed:
                    AppLog.E("net", "webkit_crash", "web engine process crashed");
                    if (PageCrashed != null)
                    {
                        PageCrashed(this, message ?? "renderer crashed");
                    }
                    // The engine respawns and crashes again in a tight loop:
                    // dropping the view ends the cascade at the first crash.
                    DestroyView();
                    break;
            }
        }

        // ------------------------------------------------------------ painting

        private void WebKitView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            EnsureView();
            if (_view != IntPtr.Zero)
            {
                int dipW = Math.Max(1, (int)Math.Round(ActualWidth));
                int dipH = Math.Max(1, (int)Math.Round(ActualHeight));
                Wkwp.wkwp_view_resize(_view, dipW, dipH);
                _bitmap = null;
                _pixels = null;
                QueuePaint();
            }
        }

        private void EnsureView()
        {
            if (_view != IntPtr.Zero)
            {
                return;
            }
            int dipW = Math.Max(1, (int)Math.Round(ActualWidth));
            int dipH = Math.Max(1, (int)Math.Round(ActualHeight));
            if (dipW <= 1 || dipH <= 1)
            {
                return; // not laid out yet, retry on first size change
            }
            if (!EnsureEngine())
            {
                // surface the engine failure to the host page (once per
                // instance) instead of silently rendering a black surface
                if (!_engineErrorRaised)
                {
                    _engineErrorRaised = true;
                    if (LoadFailed != null)
                    {
                        LoadFailed(this, "web engine failed to start");
                    }
                }
                return;
            }
            _scale = (float)(Application.Current.Host.Content.ScaleFactor / 100.0);
            _view = Wkwp.wkwp_view_create(dipW, dipH, _scale);
            if (_view == IntPtr.Zero)
            {
                AppLog.E("net", "webkit_view", "wkwp_view_create failed for " + dipW + "x" + dipH);
                return;
            }
            lock (LiveViews)
            {
                LiveViews[_view.ToInt64()] = this;
            }
            AppLog.I("net", "webkit_view", "view " + dipW + "x" + dipH +
                " scale " + _scale.ToString("0.##") + " handle " + _view);
        }

        private void QueuePaint()
        {
            if (_paintQueued || _view == IntPtr.Zero)
            {
                return;
            }
            _paintQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _paintQueued = false;
                PaintNow();
            }));
        }

        private void PaintNow()
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            int bufferW = Math.Max(1, (int)Math.Round(ActualWidth * _scale));
            int bufferH = Math.Max(1, (int)Math.Round(ActualHeight * _scale));
            if (_pixels == null || _bufferW != bufferW || _bufferH != bufferH)
            {
                _bufferW = bufferW;
                _bufferH = bufferH;
                _pixels = new byte[bufferW * bufferH * 4];
                _bitmap = new WriteableBitmap(bufferW, bufferH);
                _surface.Source = _bitmap;
            }
            try
            {
                Wkwp.wkwp_view_paint(_view, _pixels, bufferW, bufferH, bufferW * 4);
                Buffer.BlockCopy(_pixels, 0, _bitmap.Pixels, 0, _pixels.Length);
                _bitmap.Invalidate();
            }
            catch (Exception ex)
            {
                AppLog.LogException("net", "webkit_paint", ex);
            }
        }

        // ------------------------------------------------------------ public API

        /// <summary>Navigates the view to a URL.</summary>
        public void LoadUrl(string url)
        {
            EnsureView();
            if (_view == IntPtr.Zero)
            {
                // not laid out yet; retry after the first layout pass
                Dispatcher.BeginInvoke(new Action(() => LoadUrl(url)));
                return;
            }
            AppLog.D("net", "webkit_load", url);
            Wkwp.wkwp_view_load_url(_view, url);
            QueuePaint();
        }

        /// <summary>Loads a page from an HTML string. The base URL becomes the
        /// document's origin: the sign-in page uses a reddit URL so the
        /// reCAPTCHA widget issues reddit-bound tokens without the engine ever
        /// downloading reddit's own HTML (its anti-bot layer answers old
        /// browsers with a JS challenge that crashes this engine).</summary>
        public void LoadHtml(string html, string baseUrl)
        {
            EnsureView();
            if (_view == IntPtr.Zero)
            {
                Dispatcher.BeginInvoke(new Action(() => LoadHtml(html, baseUrl)));
                return;
            }
            AppLog.D("net", "webkit_load_html", baseUrl ?? "");
            Wkwp.wkwp_view_load_html(_view, html ?? "", baseUrl ?? "about:blank");
            QueuePaint();
        }

        /// <summary>Sends text into the page's focused field through the
        /// engine's own input pipeline, so the page sees real input events.</summary>
        public void EditText(string text)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            string value = text ?? "";
            int caret = value.Length;
            Wkwp.wkwp_view_edit_text(_view, value, caret, caret, ++_editSequence);
            QueuePaint();
        }

        /// <summary>Sends a real touch tap at page (CSS pixel) coordinates.</summary>
        public void TapPage(int pageX, int pageY)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Wkwp.wkwp_view_tap(_view,
                (int)Math.Round(pageX * _scale), (int)Math.Round(pageY * _scale));
            QueuePaint();
        }

        /// <summary>Runs a JavaScript snippet and returns its string result.</summary>
        public string RunScript(string script)
        {
            if (_view == IntPtr.Zero)
            {
                return null;
            }
            StringBuilder result = new StringBuilder(2048);
            Wkwp.wkwp_view_run_script(_view, script, result, result.Capacity);
            return result.ToString();
        }

        /// <summary>Returns the current page URL (empty while loading).</summary>
        public string GetUrl()
        {
            string url = RunScript("location.href");
            return string.IsNullOrEmpty(url) ? "" : url;
        }

        /// <summary>Goes back one page when possible.</summary>
        public bool GoBack()
        {
            if (_view != IntPtr.Zero && Wkwp.wkwp_view_can_go_back(_view) != 0)
            {
                Wkwp.wkwp_view_go_back(_view);
                return true;
            }
            return false;
        }

        /// <summary>Reloads the current page.</summary>
        public void Reload()
        {
            if (_view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_reload(_view);
            }
        }

        /// <summary>Stops loading the current page.</summary>
        public void Stop()
        {
            if (_view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_stop(_view);
            }
        }

        /// <summary>Releases the engine view when the control goes away.</summary>
        public void DestroyView()
        {
            if (_view != IntPtr.Zero)
            {
                lock (LiveViews)
                {
                    LiveViews.Remove(_view.ToInt64());
                }
                Wkwp.wkwp_view_destroy(_view);
                _view = IntPtr.Zero;
            }
        }

        private void WebKitView_Unloaded(object sender, RoutedEventArgs e)
        {
            // stop pending loads and release the native view: pages are
            // instantiated per navigation, so keeping the view alive here
            // leaks one native renderer per login flow. The engine keeps its
            // profile (cookies, session) in the data folder and survives the
            // view, so the web-login state is preserved for the next view.
            if (_view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_stop(_view);
            }
            DestroyView();
        }

        /// <summary>Called when the app is deactivated (tombstoning).</summary>
        public void Suspend()
        {
            if (_view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_suspend(_view);
            }
        }

        /// <summary>Called when the app is reactivated.</summary>
        public void Resume()
        {
            if (_view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_resume(_view);
                QueuePaint();
            }
        }

        // ------------------------------------------------------------ input

        private void WebKitView_Tap(object sender, GestureEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.GetPosition(_surface);
            Wkwp.wkwp_view_tap(_view, ToBufferX(p), ToBufferY(p));
            QueuePaint();
        }

        private void WebKitView_DoubleTap(object sender, GestureEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.GetPosition(_surface);
            Wkwp.wkwp_view_double_tap(_view, ToBufferX(p), ToBufferY(p));
            QueuePaint();
        }

        private void WebKitView_Hold(object sender, GestureEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.GetPosition(_surface);
            Wkwp.wkwp_view_long_press(_view, ToBufferX(p), ToBufferY(p));
            QueuePaint();
        }

        private void WebKitView_ManipulationStarted(object sender, ManipulationStartedEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.ManipulationOrigin;
            Wkwp.wkwp_view_scroll_gesture(_view, ToBufferX(p), ToBufferY(p), 0, 0, Wkwp.PhaseBegan);
        }

        private void WebKitView_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.ManipulationOrigin;
            int dx = (int)Math.Round(e.DeltaManipulation.Translation.X * _scale);
            int dy = (int)Math.Round(e.DeltaManipulation.Translation.Y * _scale);
            Wkwp.wkwp_view_scroll_gesture(_view, ToBufferX(p), ToBufferY(p), dx, dy, Wkwp.PhaseChanged);
            // Handled: no ancestor may pan on these deltas too.
            e.Handled = true;
            QueuePaint();
        }

        private void WebKitView_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            Point p = e.ManipulationOrigin;
            Wkwp.wkwp_view_scroll_gesture(_view, ToBufferX(p), ToBufferY(p), 0, 0, Wkwp.PhaseEnded);
            QueuePaint();
        }

        private int ToBufferX(Point p)
        {
            return (int)Math.Round(p.X * _scale);
        }

        private int ToBufferY(Point p)
        {
            return (int)Math.Round(p.Y * _scale);
        }

        // ------------------------------------------------------------ text editing

        /// <summary>
        /// Shows the on-screen editor for a focused field. The keyboard type
        /// selects the input scope (password fields use a password box).
        /// </summary>
        private void ShowEditor(int keyboardType, string currentText)
        {
            int type = keyboardType & 0xFF;
            bool password = type == Wkwp.KeyboardPassword;

            _editBox.Visibility = password ? Visibility.Collapsed : Visibility.Visible;
            _editPassword.Visibility = password ? Visibility.Visible : Visibility.Collapsed;
            _editing = true;

            if (password)
            {
                if (_editPassword.Password != (currentText ?? ""))
                {
                    _editPassword.Password = currentText ?? "";
                }
                _editPassword.Focus();
            }
            else
            {
                _editBox.InputScope = BuildInputScope(type);
                if (_editBox.Text != (currentText ?? ""))
                {
                    _editBox.Text = currentText ?? "";
                }
                _editBox.SelectionStart = _editBox.Text.Length;
                _editBox.Focus();
            }
        }

        private void HideEditor()
        {
            _editing = false;
            _editBox.Visibility = Visibility.Collapsed;
            _editPassword.Visibility = Visibility.Collapsed;
            Wkwp.wkwp_view_blur(_view);
        }

        private void Edit_Changed(object sender, RoutedEventArgs e)
        {
            if (!_editing || _view == IntPtr.Zero)
            {
                return;
            }
            string text = _editBox.Visibility == Visibility.Visible
                ? _editBox.Text
                : _editPassword.Password;
            int caret = text.Length;
            Wkwp.wkwp_view_edit_text(_view, text, caret, caret, ++_editSequence);
            QueuePaint();
        }

        private void Edit_KeyDown(object sender, KeyEventArgs e)
        {
            if (_view == IntPtr.Zero)
            {
                return;
            }
            if (e.Key == Key.Enter)
            {
                // Enter submits forms (for example the login form)
                Wkwp.wkwp_view_key(_view, 13);
                QueuePaint();
            }
            else if (e.Key == Key.Back && _view != IntPtr.Zero)
            {
                Wkwp.wkwp_view_key(_view, 8);
            }
        }

        private static InputScope BuildInputScope(int type)
        {
            InputScope scope = new InputScope();
            InputScopeName name = new InputScopeName();
            switch (type)
            {
                case Wkwp.KeyboardUrl:
                    name.NameValue = InputScopeNameValue.Url;
                    break;
                case Wkwp.KeyboardEmail:
                    name.NameValue = InputScopeNameValue.EmailSmtpAddress;
                    break;
                case Wkwp.KeyboardNumber:
                    name.NameValue = InputScopeNameValue.Number;
                    break;
                case Wkwp.KeyboardPhone:
                    name.NameValue = InputScopeNameValue.TelephoneNumber;
                    break;
                case Wkwp.KeyboardPassword:
                    name.NameValue = InputScopeNameValue.Password;
                    break;
                case Wkwp.KeyboardSearch:
                    name.NameValue = InputScopeNameValue.Search;
                    break;
                default:
                    name.NameValue = InputScopeNameValue.Default;
                    break;
            }
            scope.Names.Add(name);
            return scope;
        }
    }
}