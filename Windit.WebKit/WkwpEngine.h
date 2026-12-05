// Windit WebKit bridge: a Windows Phone Runtime Component that exposes the
// MetroSurf WebKit engine (wkwp.dll) to the Silverlight app.
//
// Silverlight apps cannot P/Invoke native DLLs directly, so this component
// loads wkwp.dll and forwards every call and engine event across the WinRT
// boundary.
#pragma once

#include "pch.h"

namespace WinditWebKit
{
    /// <summary>
    /// Engine event sink. Runs on an engine thread; the caller must marshal
    /// to the UI thread before touching any control.
    /// </summary>
    public delegate void EngineEventHandler(int64 view, int ev, int value, Platform::String^ text);

    /// <summary>Static facade over the WebKit engine (wkwp.dll).</summary>
    public ref class WkwpEngine sealed
    {
    public:
        /// <summary>Event sink assigned by the app before Init.</summary>
        static property EngineEventHandler^ Callback;

        /// <summary>Loads wkwp.dll and starts the engine. Returns 0 on success.</summary>
        static int Init(Platform::String^ resourceDirectory, Platform::String^ dataDirectory);

        /// <summary>Engine version, or -1 when the engine is unavailable.</summary>
        static property int Version
        {
            int get();
        }

        static void SetMemoryLimit(int megabytes);
        static void MemoryWarning(int critical);
        static void RestoreSession(bool restore);
        static void ClearData(unsigned int flags);

        /// <summary>Creates a software-rendered view of the given DIP size.</summary>
        static int64 CreateView(int width, int height, float deviceScale);
        static void DestroyView(int64 view);
        static void Resize(int64 view, int width, int height);
        static void Suspend(int64 view);
        static void Resume(int64 view);

        /// <summary>Renders the page into a 32-bit BGRA pixel buffer.
        /// Returns true when the engine drew new pixels.</summary>
        static bool Paint(int64 view, const Platform::Array<uint8>^ pixels,
            int width, int height, int stride);

        static void LoadUrl(int64 view, Platform::String^ url);
        static void LoadHtml(int64 view, Platform::String^ html, Platform::String^ baseUrl);
        static void Stop(int64 view);
        static void Reload(int64 view);
        static void GoBack(int64 view);
        static bool CanGoBack(int64 view);
        static void GoForward(int64 view);

        /// <summary>Runs a JavaScript snippet and returns its string result.
        /// Results longer than the internal 64K-char buffer are truncated by
        /// the engine, so truncation and script/engine failure both return
        /// nullptr instead of a silently corrupted string.</summary>
        static Platform::String^ RunScript(int64 view, Platform::String^ script);
        static void SetUserAgent(int64 view, Platform::String^ userAgent);

        static void Tap(int64 view, int x, int y);
        static void DoubleTap(int64 view, int x, int y);
        static void LongPress(int64 view, int x, int y);
        static void Touch(int64 view, int id, int x, int y, int phase);
        static void ScrollGesture(int64 view, int x, int y, int dx, int dy, int phase);
        static void ZoomGesture(int64 view, int x, int y, float scale, int phase);
        static void Key(int64 view, int virtualKey);
        static void Blur(int64 view);
        static void EditText(int64 view, Platform::String^ text,
            int selectionStart, int selectionEnd, int sequence);
    };
}