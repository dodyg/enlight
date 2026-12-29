// F04 feasibility surface. Only the two built-in fixtures can be loaded.
#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <wrl.h>
#include <WebView2.h>
#include <string>

using Microsoft::WRL::Callback;
using Microsoft::WRL::ComPtr;

namespace {
HWND parent;
ComPtr<ICoreWebView2Controller> controller;
ComPtr<ICoreWebView2> view;
int status;
// The shell supplies the text of the selected lesson. All of it is escaped before it is shown.
std::wstring eyebrow, heading, body, summary, detail;
bool initialized;
bool returning;
bool probing;
bool shown;
int testDpi;

void ReturnToOutline() {
    SetFocus(parent);
    returning = true;
}

RECT PaneBounds() {
    RECT bounds{};
    GetClientRect(parent, &bounds);
    bounds.left = MulDiv(280, testDpi ? testDpi : GetDpiForWindow(parent), 96);
    return bounds;
}

void Layout() {
    if (!controller) return;
    controller->put_Bounds(PaneBounds());
}

LRESULT CALLBACK Subclass(HWND window, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR) {
    auto result = DefSubclassProc(window, message, w, l);
    if (message == WM_SIZE || message == WM_DPICHANGED) Layout();
    return result;
}

std::wstring Escape(const std::wstring& text) {
    std::wstring html;
    for (auto ch : text) {
        switch (ch) {
            case L'&': html += L"&amp;"; break;
            case L'<': html += L"&lt;"; break;
            case L'>': html += L"&gt;"; break;
            default: html += ch;
        }
    }
    return html;
}

void Render() {
    if (!view) return;
    status = 0;
    std::wstring html = LR"html(<!doctype html><html lang="en"><meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<title>Lesson preview</title>
<style>
body{font:18px/1.6 system-ui;color:#173b39;background:#f2f6f4;margin:0}
main{max-width:36em;padding:10% 8%} small{color:#24675c;letter-spacing:.13em;font-weight:bold}
h1{font-size:clamp(2rem,5vw,3rem);line-height:1.12} p{white-space:pre-wrap}
details{background:white;padding:1.2em;border-left:4px solid #16806e;margin-top:2em}
summary{cursor:pointer;font-weight:600}summary:focus-visible{outline:3px solid #126455}
</style><main>)html";
    html += L"<small>" + Escape(eyebrow) + L"</small><h1>" + Escape(heading) + L"</h1><p>" + Escape(body) + L"</p>";
    if (!summary.empty())
        html += L"<details><summary>" + Escape(summary) + L"</summary>" + Escape(detail) + L"</details>";
    html += L"<p><small>F6 returns to the course outline.</small></p></main></html>";
    auto hr = view->NavigateToString(html.c_str());
    if (FAILED(hr)) status = hr;
}

// Drive the disclosure in this probe's own hidden WebView. No OS key injection.
void ProbeDisclosure() {
    auto run = view->ExecuteScript(
        LR"JS((()=>{const s=document.querySelector('summary');s.focus();
            return !navigator.onLine && document.activeElement===s && !s.parentElement.open})())JS",
        Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
            [](HRESULT hr, LPCWSTR result) {
                if (FAILED(hr) || !result || wcscmp(result, L"true")) { status = E_FAIL; return S_OK; }
                auto key = view->CallDevToolsProtocolMethod(L"Input.dispatchKeyEvent",
                    LR"({"type":"keyDown","key":"Enter","code":"Enter","windowsVirtualKeyCode":13,"text":"\r"})",
                    Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
                        [](HRESULT code, LPCWSTR) {
                            if (FAILED(code)) { status = code; return S_OK; }
                            auto check = view->ExecuteScript(L"document.querySelector('details').open",
                                Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
                                    [](HRESULT r, LPCWSTR open) {
                                        status = SUCCEEDED(r) && open && wcscmp(open, L"true") == 0 ? 1 : E_FAIL;
                                        return S_OK;
                                    }).Get());
                            if (FAILED(check)) status = check;
                            return S_OK;
                        }).Get());
                if (FAILED(key)) status = key;
                return S_OK;
            }).Get());
    if (FAILED(run)) status = run;
}

HRESULT Ready(HRESULT hr, ICoreWebView2Controller* created) {
    if (!parent) return S_OK;
    if (FAILED(hr) || !created) { status = FAILED(hr) ? hr : E_FAIL; return S_OK; }
    controller = created;
    hr = controller->get_CoreWebView2(&view);
    if (FAILED(hr)) { status = hr; return S_OK; }
    EventRegistrationToken token{};
    // The feasibility activity is entirely local. Deny external requests even if a
    // future fixture accidentally adds a remote reference.
    hr = view->AddWebResourceRequestedFilter(L"https://*", COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL);
    if (SUCCEEDED(hr)) hr = view->AddWebResourceRequestedFilter(L"http://*", COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL);
    if (SUCCEEDED(hr)) hr = view->add_WebResourceRequested(
        Callback<ICoreWebView2WebResourceRequestedEventHandler>(
            [](ICoreWebView2*, ICoreWebView2WebResourceRequestedEventArgs* args) {
                ComPtr<ICoreWebView2Environment> env;
                ComPtr<ICoreWebView2_2> extended;
                ComPtr<ICoreWebView2WebResourceResponse> forbidden;
                if (FAILED(view.As(&extended)) || FAILED(extended->get_Environment(&env))) return E_FAIL;
                auto code = env->CreateWebResourceResponse(nullptr, 403, L"Offline", L"", &forbidden);
                if (FAILED(code)) return code;
                return args->put_Response(forbidden.Get());
            }).Get(), &token);
    if (FAILED(hr)) { status = hr; return S_OK; }
    view->add_NavigationCompleted(Callback<ICoreWebView2NavigationCompletedEventHandler>(
        [](ICoreWebView2*, ICoreWebView2NavigationCompletedEventArgs* args) {
            BOOL ok = FALSE;
            args->get_IsSuccess(&ok);
            if (!ok || !probing) { status = ok ? 1 : E_FAIL; return S_OK; }
            // Check the browser's accessible tree rather than inferring semantics from HTML.
            auto request = view->CallDevToolsProtocolMethod(L"Accessibility.getFullAXTree", L"{}",
                Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
                    [](HRESULT result, LPCWSTR json) {
                        if (SUCCEEDED(result) && json && wcsstr(json, heading.c_str()) &&
                            wcsstr(json, summary.c_str()) && wcsstr(json, L"\"heading\"") &&
                            wcsstr(json, L"\"expanded\"")) ProbeDisclosure();
                        else status = E_FAIL;
                        return S_OK;
                    }).Get());
            if (FAILED(request)) status = request;
            return S_OK;
        }).Get(), &token);
    controller->add_MoveFocusRequested(Callback<ICoreWebView2MoveFocusRequestedEventHandler>(
        [](ICoreWebView2Controller*, ICoreWebView2MoveFocusRequestedEventArgs* args) {
            ReturnToOutline();
            args->put_Handled(TRUE);
            return S_OK;
        }).Get(), &token);
    controller->add_AcceleratorKeyPressed(Callback<ICoreWebView2AcceleratorKeyPressedEventHandler>(
        [](ICoreWebView2Controller*, ICoreWebView2AcceleratorKeyPressedEventArgs* args) {
            UINT key{};
            COREWEBVIEW2_KEY_EVENT_KIND kind{};
            args->get_VirtualKey(&key);
            args->get_KeyEventKind(&kind);
            if (key == VK_F6 && kind == COREWEBVIEW2_KEY_EVENT_KIND_KEY_DOWN) {
                args->put_Handled(TRUE);
                ReturnToOutline();
            }
            return S_OK;
        }).Get(), &token);
    Layout();
    controller->put_IsVisible(shown);
    if (!probing) Render();
    else {
        auto request = view->CallDevToolsProtocolMethod(L"Network.emulateNetworkConditions",
            LR"({"offline":true,"latency":0,"downloadThroughput":-1,"uploadThroughput":-1})",
            Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
                [](HRESULT result, LPCWSTR) {
                    if (FAILED(result)) status = result;
                    else Render();
                    return S_OK;
                }).Get());
        if (FAILED(request)) status = request;
    }
    return S_OK;
}
}

#define API extern "C" __declspec(dllexport)
API HRESULT OpenPreview(HWND window, const wchar_t* profile, int probe) {
    probing = probe != 0;
    auto hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(hr)) return hr;
    initialized = true;
    parent = window;
    if (!SetWindowSubclass(parent, Subclass, 1, 0)) return E_FAIL;
    return CreateCoreWebView2EnvironmentWithOptions(nullptr, profile, nullptr,
        Callback<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>(
            [](HRESULT result, ICoreWebView2Environment* env) {
                if (!parent) return S_OK;
                if (FAILED(result) || !env) { status = FAILED(result) ? result : E_FAIL; return S_OK; }
                auto start = env->CreateCoreWebView2Controller(parent,
                    Callback<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>(Ready).Get());
                if (FAILED(start)) status = start;
                return S_OK;
            }).Get());
}
API int PreviewStatus() { return status; }
API int TakeFocusReturn() { bool requested = returning; returning = false; return requested; }
API int ProbeScale(int dpi, int expectedLeft) {
    if (!probing || !controller) return 0;
    ComPtr<ICoreWebView2Controller3> scaling;
    if (FAILED(controller.As(&scaling))) return 0;
    if (dpi != testDpi) {
        if (FAILED(scaling->put_ShouldDetectMonitorScaleChanges(FALSE)) ||
            FAILED(scaling->put_RasterizationScale(dpi / 96.0))) return 0;
        testDpi = dpi;
        Layout();
    }
    double actualScale = 0;
    if (FAILED(scaling->get_RasterizationScale(&actualScale)) || actualScale != dpi / 96.0) return 0;
    RECT actual{}, client{};
    GetClientRect(parent, &client);
    return SUCCEEDED(controller->get_Bounds(&actual)) &&
        abs(actual.left - expectedLeft) <= 1 &&
        actual.right == client.right && actual.bottom == client.bottom && actual.right > actual.left;
}
// SDL 3.4.22 keyboard layout. Events stay on Goo's process-local queue.
API int ProbeKey(int scan) {
    if (!probing || !parent) return 0;
    auto sdl = GetModuleHandleW(L"SDL3.dll");
    if (!sdl) return 0;
    auto list = reinterpret_cast<void** (*)(int*)>(GetProcAddress(sdl, "SDL_GetWindows"));
    auto id = reinterpret_cast<UINT (*)(void*)>(GetProcAddress(sdl, "SDL_GetWindowID"));
    auto release = reinterpret_cast<void (*)(void*)>(GetProcAddress(sdl, "SDL_free"));
    auto push = reinterpret_cast<bool (*)(void*)>(GetProcAddress(sdl, "SDL_PushEvent"));
    if (!list || !id || !release || !push) return 0;
    int count = 0;
    void** windows = list(&count);
    if (!windows) return 0;
    UINT target = count == 1 ? id(windows[0]) : 0;
    release(windows);
    if (!target) return 0;
    struct KeyEvent {
        UINT type, reserved;
        UINT64 timestamp;
        UINT window, keyboard, scancode, key;
        USHORT modifiers, raw;
        bool down, repeat;
        BYTE unused[90];
    };
    static_assert(sizeof(KeyEvent) == 128);
    for (UINT type : {0x300u, 0x301u}) {
        KeyEvent e{};
        e.type = type;
        e.window = target;
        e.scancode = scan;
        e.key = scan == 40 ? 13 : 0x40000000u | scan;
        e.down = type == 0x300;
        if (!push(&e)) return 0;
    }
    return 1;
}
API void SelectPage(const wchar_t* label, const wchar_t* title, const wchar_t* text,
                    const wchar_t* question, const wchar_t* answer) {
    if (!label || !title || !text || !question || !answer) return;
    eyebrow = label;
    heading = title;
    body = text;
    summary = question;
    detail = answer;
    Render();
}
// The start screen covers the whole window, so the activity is hidden while it is up.
API void ShowPreview(int visible) {
    shown = visible != 0;
    if (controller) controller->put_IsVisible(shown);
}
API HRESULT ProbeTab() {
    if (!probing || !view) return E_UNEXPECTED;
    return view->CallDevToolsProtocolMethod(L"Input.dispatchKeyEvent",
        LR"({"type":"rawKeyDown","key":"Tab","code":"Tab","windowsVirtualKeyCode":9})",
        Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
            [](HRESULT hr, LPCWSTR) {
                if (FAILED(hr)) status = hr;
                return S_OK;
            }).Get());
}
API HRESULT FocusPreview() {
    return controller ? controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_NEXT) : E_UNEXPECTED;
}
API void ClosePreview() {
    if (parent) RemoveWindowSubclass(parent, Subclass, 1);
    parent = nullptr;
    if (controller) controller->Close();
    view.Reset();
    controller.Reset();
    if (initialized) CoUninitialize();
    initialized = false;
}
