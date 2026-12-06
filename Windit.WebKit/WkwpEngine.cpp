// Implementation of the Windit WebKit bridge. The engine (wkwp.dll) is loaded
// dynamically so no import library is required; every exported function is
// resolved once and stored in the table below.
#include "pch.h"
#include "WkwpEngine.h"
#include <new>

using namespace WinditWebKit;
using Platform::String;

// ---- native engine ABI (see the MetroSurf interop declarations) ----

// engine event callback: user, view, event id, numeric value, text
typedef void (__stdcall *WkwpEventCallback)(void* user, void* view, int ev, int value, const wchar_t* text);

typedef int (__stdcall *PFN_init)(const wchar_t* resourceDirectory, const wchar_t* dataDirectory,
    WkwpEventCallback callback, void* user);
typedef int (__stdcall *PFN_version)();
typedef void (__stdcall *PFN_set_memory_limit)(int megabytes);
typedef void (__stdcall *PFN_memory_warning)(int critical);
typedef void (__stdcall *PFN_restore_session)(int restore);
typedef void (__stdcall *PFN_clear_data)(unsigned int flags);
typedef void* (__stdcall *PFN_view_create)(int width, int height, float deviceScale);
typedef void (__stdcall *PFN_view_destroy)(void* view);
typedef void (__stdcall *PFN_view_resize)(void* view, int width, int height);
typedef void (__stdcall *PFN_view_suspend)(void* view);
typedef void (__stdcall *PFN_view_resume)(void* view);
typedef int (__stdcall *PFN_view_paint)(void* view, unsigned char* pixels,
    int width, int height, int stride);
typedef void (__stdcall *PFN_view_load_url)(void* view, const wchar_t* url);
typedef void (__stdcall *PFN_view_load_html)(void* view, const wchar_t* html, const wchar_t* baseUrl);
typedef void (__stdcall *PFN_view_stop)(void* view);
typedef void (__stdcall *PFN_view_reload)(void* view);
typedef void (__stdcall *PFN_view_go_back)(void* view);
typedef int (__stdcall *PFN_view_can_go_back)(void* view);
typedef void (__stdcall *PFN_view_go_forward)(void* view);
typedef void (__stdcall *PFN_view_set_user_agent)(void* view, const wchar_t* userAgent);
typedef int (__stdcall *PFN_view_run_script)(void* view, const wchar_t* script,
    wchar_t* result, int capacity);
typedef void (__stdcall *PFN_view_tap)(void* view, int x, int y);
typedef void (__stdcall *PFN_view_double_tap)(void* view, int x, int y);
typedef void (__stdcall *PFN_view_long_press)(void* view, int x, int y);
typedef void (__stdcall *PFN_view_touch)(void* view, int id, int x, int y, int phase);
typedef void (__stdcall *PFN_view_scroll_gesture)(void* view, int x, int y, int dx, int dy, int phase);
typedef void (__stdcall *PFN_view_zoom_gesture)(void* view, int x, int y, float scale, int phase);
typedef void (__stdcall *PFN_view_key)(void* view, int virtualKey);
typedef void (__stdcall *PFN_view_blur)(void* view);
typedef void (__stdcall *PFN_view_edit_text)(void* view, const wchar_t* text,
    int selectionStart, int selectionEnd, int sequence);

// resolved engine entry points
struct EngineTable
{
    HMODULE module;
    PFN_init init;
    PFN_version version;
    PFN_set_memory_limit set_memory_limit;
    PFN_memory_warning memory_warning;
    PFN_restore_session restore_session;
    PFN_clear_data clear_data;
    PFN_view_create view_create;
    PFN_view_destroy view_destroy;
    PFN_view_resize view_resize;
    PFN_view_suspend view_suspend;
    PFN_view_resume view_resume;
    PFN_view_paint view_paint;
    PFN_view_load_url view_load_url;
    PFN_view_load_html view_load_html;
    PFN_view_stop view_stop;
    PFN_view_reload view_reload;
    PFN_view_go_back view_go_back;
    PFN_view_can_go_back view_can_go_back;
    PFN_view_go_forward view_go_forward;
    PFN_view_set_user_agent view_set_user_agent;
    PFN_view_run_script view_run_script;
    PFN_view_tap view_tap;
    PFN_view_double_tap view_double_tap;
    PFN_view_long_press view_long_press;
    PFN_view_touch view_touch;
    PFN_view_scroll_gesture view_scroll_gesture;
    PFN_view_zoom_gesture view_zoom_gesture;
    PFN_view_key view_key;
    PFN_view_blur view_blur;
    PFN_view_edit_text view_edit_text;
};

static EngineTable g_engine = { nullptr };
static EngineEventHandler^ g_callback;

// upper bound for RunScript results: longer results are truncated by the
// engine and reported to the caller as failures (see RunScript)
static const int kScriptResultCapacity = 64 * 1024;

// Resolves every engine export once. Returns false when the engine DLL cannot
// be loaded (it must be present in the app package root).
static bool EnsureEngine()
{
    if (g_engine.module != nullptr)
    {
        return true;
    }
    // app-container apps load package DLLs with LoadPackagedLibrary
    HMODULE module = LoadPackagedLibrary(L"wkwp.dll", 0);
    if (module == nullptr)
    {
        return false;
    }

#define RESOLVE(field, name) \
    g_engine.field = reinterpret_cast<PFN_##field>(GetProcAddress(module, name))

    RESOLVE(init, "wkwp_init");
    RESOLVE(version, "wkwp_version");
    RESOLVE(set_memory_limit, "wkwp_set_memory_limit");
    RESOLVE(memory_warning, "wkwp_memory_warning");
    RESOLVE(restore_session, "wkwp_restore_session");
    RESOLVE(clear_data, "wkwp_clear_data");
    RESOLVE(view_create, "wkwp_view_create");
    RESOLVE(view_destroy, "wkwp_view_destroy");
    RESOLVE(view_resize, "wkwp_view_resize");
    RESOLVE(view_suspend, "wkwp_view_suspend");
    RESOLVE(view_resume, "wkwp_view_resume");
    RESOLVE(view_paint, "wkwp_view_paint");
    RESOLVE(view_load_url, "wkwp_view_load_url");
    RESOLVE(view_load_html, "wkwp_view_load_html");
    RESOLVE(view_stop, "wkwp_view_stop");
    RESOLVE(view_reload, "wkwp_view_reload");
    RESOLVE(view_go_back, "wkwp_view_go_back");
    RESOLVE(view_can_go_back, "wkwp_view_can_go_back");
    RESOLVE(view_go_forward, "wkwp_view_go_forward");
    RESOLVE(view_set_user_agent, "wkwp_view_set_user_agent");
    RESOLVE(view_run_script, "wkwp_view_run_script");
    RESOLVE(view_tap, "wkwp_view_tap");
    RESOLVE(view_double_tap, "wkwp_view_double_tap");
    RESOLVE(view_long_press, "wkwp_view_long_press");
    RESOLVE(view_touch, "wkwp_view_touch");
    RESOLVE(view_scroll_gesture, "wkwp_view_scroll_gesture");
    RESOLVE(view_zoom_gesture, "wkwp_view_zoom_gesture");
    RESOLVE(view_key, "wkwp_view_key");
    RESOLVE(view_blur, "wkwp_view_blur");
    RESOLVE(view_edit_text, "wkwp_view_edit_text");
#undef RESOLVE

    // Cache the module only after the bootstrap exports resolved: a partially
    // resolved table must never be treated as success, or the next call would
    // take the cached-module fast path and invoke a null function pointer.
    // Optional exports stay individually guarded at each call site.
    if (g_engine.init == nullptr || g_engine.view_create == nullptr)
    {
        // clear the dangling pointers and unload so a later call retries cleanly
        ZeroMemory(&g_engine, sizeof(g_engine));
        FreeLibrary(module);
        return false;
    }
    g_engine.module = module;
    return true;
}

// Native event thunk: forwards engine events to the WinRT callback.
static void __stdcall NativeEvent(void* user, void* view, int ev, int value, const wchar_t* text)
{
    EngineEventHandler^ callback = g_callback;
    if (callback == nullptr)
    {
        return;
    }
    String^ message = text != nullptr ? ref new String(text) : nullptr;
    callback(reinterpret_cast<int64>(view), ev, value, message);
}

// ------------------------------------------------------------ public surface

int WkwpEngine::Init(String^ resourceDirectory, String^ dataDirectory)
{
    if (!EnsureEngine() || g_engine.init == nullptr)
    {
        return -1;
    }
    const wchar_t* resources = resourceDirectory == nullptr ? L"" : resourceDirectory->Data();
    const wchar_t* data = dataDirectory == nullptr ? L"" : dataDirectory->Data();
    // The event thunk runs on engine threads and reads g_callback: publish
    // the Callback property's sink there BEFORE the engine can emit its
    // first event, otherwise every event is silently dropped.
    g_callback = Callback;
    return g_engine.init(resources, data, NativeEvent, nullptr);
}

int WkwpEngine::Version::get()
{
    if (!EnsureEngine() || g_engine.version == nullptr)
    {
        return -1;
    }
    return g_engine.version();
}

void WkwpEngine::SetMemoryLimit(int megabytes)
{
    if (EnsureEngine() && g_engine.set_memory_limit != nullptr)
    {
        g_engine.set_memory_limit(megabytes);
    }
}

void WkwpEngine::MemoryWarning(int critical)
{
    if (EnsureEngine() && g_engine.memory_warning != nullptr)
    {
        g_engine.memory_warning(critical);
    }
}

void WkwpEngine::RestoreSession(bool restore)
{
    if (EnsureEngine() && g_engine.restore_session != nullptr)
    {
        g_engine.restore_session(restore ? 1 : 0);
    }
}

void WkwpEngine::ClearData(unsigned int flags)
{
    if (EnsureEngine() && g_engine.clear_data != nullptr)
    {
        g_engine.clear_data(flags);
    }
}

int64 WkwpEngine::CreateView(int width, int height, float deviceScale)
{
    if (!EnsureEngine() || g_engine.view_create == nullptr)
    {
        return 0;
    }
    void* view = g_engine.view_create(width, height, deviceScale);
    return reinterpret_cast<int64>(view);
}

void WkwpEngine::DestroyView(int64 view)
{
    if (EnsureEngine() && g_engine.view_destroy != nullptr)
    {
        g_engine.view_destroy(reinterpret_cast<void*>(view));
    }
}

void WkwpEngine::Resize(int64 view, int width, int height)
{
    if (EnsureEngine() && g_engine.view_resize != nullptr)
    {
        g_engine.view_resize(reinterpret_cast<void*>(view), width, height);
    }
}

void WkwpEngine::Suspend(int64 view)
{
    if (EnsureEngine() && g_engine.view_suspend != nullptr)
    {
        g_engine.view_suspend(reinterpret_cast<void*>(view));
    }
}

void WkwpEngine::Resume(int64 view)
{
    if (EnsureEngine() && g_engine.view_resume != nullptr)
    {
        g_engine.view_resume(reinterpret_cast<void*>(view));
    }
}

bool WkwpEngine::Paint(int64 view, const Platform::Array<uint8>^ pixels,
    int width, int height, int stride)
{
    if (!EnsureEngine() || pixels == nullptr || g_engine.view_paint == nullptr)
    {
        return false;
    }
    return g_engine.view_paint(reinterpret_cast<void*>(view),
        pixels->Data, width, height, stride) != 0;
}

void WkwpEngine::LoadUrl(int64 view, String^ url)
{
    if (EnsureEngine() && g_engine.view_load_url != nullptr)
    {
        g_engine.view_load_url(reinterpret_cast<void*>(view), url == nullptr ? L"" : url->Data());
    }
}

void WkwpEngine::LoadHtml(int64 view, String^ html, String^ baseUrl)
{
    if (EnsureEngine() && g_engine.view_load_html != nullptr)
    {
        g_engine.view_load_html(reinterpret_cast<void*>(view),
            html == nullptr ? L"" : html->Data(),
            baseUrl == nullptr ? L"" : baseUrl->Data());
    }
}

void WkwpEngine::Stop(int64 view)
{
    if (EnsureEngine() && g_engine.view_stop != nullptr)
    {
        g_engine.view_stop(reinterpret_cast<void*>(view));
    }
}

void WkwpEngine::Reload(int64 view)
{
    if (EnsureEngine() && g_engine.view_reload != nullptr)
    {
        g_engine.view_reload(reinterpret_cast<void*>(view));
    }
}

void WkwpEngine::GoBack(int64 view)
{
    if (EnsureEngine() && g_engine.view_go_back != nullptr)
    {
        g_engine.view_go_back(reinterpret_cast<void*>(view));
    }
}

bool WkwpEngine::CanGoBack(int64 view)
{
    return EnsureEngine() && g_engine.view_can_go_back != nullptr &&
        g_engine.view_can_go_back(reinterpret_cast<void*>(view)) != 0;
}

void WkwpEngine::GoForward(int64 view)
{
    if (EnsureEngine() && g_engine.view_go_forward != nullptr)
    {
        g_engine.view_go_forward(reinterpret_cast<void*>(view));
    }
}

String^ WkwpEngine::RunScript(int64 view, String^ script)
{
    if (!EnsureEngine() || g_engine.view_run_script == nullptr)
    {
        return nullptr;
    }
    wchar_t* buffer = new (std::nothrow) wchar_t[kScriptResultCapacity];
    if (buffer == nullptr)
    {
        return nullptr;
    }
    buffer[0] = L'\0';
    buffer[kScriptResultCapacity - 1] = L'\0'; // truncation sentinel
    int rc = g_engine.view_run_script(reinterpret_cast<void*>(view),
        script == nullptr ? L"" : script->Data(), buffer, kScriptResultCapacity);
    // A full buffer means the engine cut the result short; an empty buffer with
    // a zero status is a failed evaluation, not a script that produced an
    // empty string. Both are reported as nullptr instead of corrupted output.
    if (buffer[kScriptResultCapacity - 1] != L'\0' ||
        buffer[kScriptResultCapacity - 2] != L'\0' ||
        (rc == 0 && buffer[0] == L'\0'))
    {
        delete[] buffer;
        return nullptr;
    }
    String^ result = ref new String(buffer);
    delete[] buffer;
    return result;
}

void WkwpEngine::SetUserAgent(int64 view, String^ userAgent)
{
    if (EnsureEngine() && g_engine.view_set_user_agent != nullptr)
    {
        g_engine.view_set_user_agent(reinterpret_cast<void*>(view),
            userAgent == nullptr ? L"" : userAgent->Data());
    }
}

void WkwpEngine::Tap(int64 view, int x, int y)
{
    if (EnsureEngine() && g_engine.view_tap != nullptr)
    {
        g_engine.view_tap(reinterpret_cast<void*>(view), x, y);
    }
}

void WkwpEngine::DoubleTap(int64 view, int x, int y)
{
    if (EnsureEngine() && g_engine.view_double_tap != nullptr)
    {
        g_engine.view_double_tap(reinterpret_cast<void*>(view), x, y);
    }
}

void WkwpEngine::LongPress(int64 view, int x, int y)
{
    if (EnsureEngine() && g_engine.view_long_press != nullptr)
    {
        g_engine.view_long_press(reinterpret_cast<void*>(view), x, y);
    }
}

void WkwpEngine::Touch(int64 view, int id, int x, int y, int phase)
{
    if (EnsureEngine() && g_engine.view_touch != nullptr)
    {
        g_engine.view_touch(reinterpret_cast<void*>(view), id, x, y, phase);
    }
}

void WkwpEngine::ScrollGesture(int64 view, int x, int y, int dx, int dy, int phase)
{
    if (EnsureEngine() && g_engine.view_scroll_gesture != nullptr)
    {
        g_engine.view_scroll_gesture(reinterpret_cast<void*>(view), x, y, dx, dy, phase);
    }
}

void WkwpEngine::ZoomGesture(int64 view, int x, int y, float scale, int phase)
{
    if (EnsureEngine() && g_engine.view_zoom_gesture != nullptr)
    {
        g_engine.view_zoom_gesture(reinterpret_cast<void*>(view), x, y, scale, phase);
    }
}

void WkwpEngine::Key(int64 view, int virtualKey)
{
    if (EnsureEngine() && g_engine.view_key != nullptr)
    {
        g_engine.view_key(reinterpret_cast<void*>(view), virtualKey);
    }
}

void WkwpEngine::Blur(int64 view)
{
    if (EnsureEngine() && g_engine.view_blur != nullptr)
    {
        g_engine.view_blur(reinterpret_cast<void*>(view));
    }
}

void WkwpEngine::EditText(int64 view, String^ text,
    int selectionStart, int selectionEnd, int sequence)
{
    if (EnsureEngine() && g_engine.view_edit_text != nullptr)
    {
        g_engine.view_edit_text(reinterpret_cast<void*>(view),
            text == nullptr ? L"" : text->Data(), selectionStart, selectionEnd, sequence);
    }
}