// The lesson preview: the published player in a WebView2, served from two local folders. Nothing is read from
// a network, and the pages are given no way to call the editor.
#define NOMINMAX
#include <windows.h>
#include <wrl.h>
#include <WebView2.h>
#include <shlwapi.h>
#include <string>

using Microsoft::WRL::Callback;
using Microsoft::WRL::ComPtr;

namespace {
HWND parent;
ComPtr<ICoreWebView2Controller> controller;
ComPtr<ICoreWebView2> view;
int status;
ComPtr<ICoreWebView2Environment> environment;
ComPtr<ICoreWebView2Frame2> playerFrame;
// The last part clicked in the player, and whether a question about it is on its way.
std::wstring picked;
bool picking;
// The player's files, the originals of the open course's assets and the player code of its modules.
std::wstring playerRoot, assetRoot, moduleRoot;
// The call that shows the current course, kept until the page is there to take it.
std::wstring script;
bool loaded;
int step;
bool waiting;
bool initialized;
bool returning;
bool helpRequested;
bool probing;
bool shown;
int testDpi;
// Where the shell's canvas is, in window pixels.
RECT pane{};
// The second window, while the preview is detached. It holds the same WebView, so the learner session is one.
HWND away;

void Dock() {
    if (!away) return;
    auto window = away;
    away = nullptr;
    if (controller) {
        controller->put_ParentWindow(parent);
        controller->put_Bounds(pane);
    }
    DestroyWindow(window);
}

void FillAway() {
    RECT client{};
    if (away && controller && GetClientRect(away, &client)) controller->put_Bounds(client);
}

LRESULT CALLBACK AwayProc(HWND window, UINT message, WPARAM wide, LPARAM low) {
    switch (message) {
        case WM_SIZE:
            FillAway();
            return 0;
        case WM_MOVE:
            if (controller) controller->NotifyParentWindowPositionChanged();
            return 0;
        case WM_CLOSE:
            Dock();
            return 0;
        case WM_DISPLAYCHANGE:
            // A monitor that held the window may be gone.
            if (!IsIconic(window) && !MonitorFromWindow(window, MONITOR_DEFAULTTONULL)) {
                RECT work{};
                SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
                SetWindowPos(window, nullptr, work.left + 40, work.top + 40, (work.right - work.left) * 2 / 3,
                             (work.bottom - work.top) * 2 / 3, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            return 0;
    }
    return DefWindowProcW(window, message, wide, low);
}

// A monitor other than the editor's, if there is one.
BOOL CALLBACK OtherMonitor(HMONITOR monitor, HDC, LPRECT, LPARAM found) {
    if (monitor == MonitorFromWindow(parent, MONITOR_DEFAULTTONEAREST)) return TRUE;
    *reinterpret_cast<HMONITOR*>(found) = monitor;
    return FALSE;
}

void ReturnToOutline() {
    if (away && !probing) SetForegroundWindow(parent);
    SetFocus(parent);
    returning = true;
}

constexpr wchar_t PreviewOrigin[] = L"https://preview.enlight.invalid/";
constexpr wchar_t PlayerOrigin[] = L"https://player.enlight.invalid/";

bool Starts(const std::wstring& text, const std::wstring& start) { return text.rfind(start, 0) == 0; }
bool Ends(const std::wstring& text, const std::wstring& end) {
    return text.size() >= end.size() && text.compare(text.size() - end.size(), end.size(), end) == 0;
}

const wchar_t* TypeOf(const std::wstring& path) {
    static constexpr std::pair<const wchar_t*, const wchar_t*> types[] = {
        {L".html", L"text/html; charset=utf-8"}, {L".js", L"text/javascript; charset=utf-8"},
        {L".css", L"text/css; charset=utf-8"}, {L".json", L"application/json"}, {L".png", L"image/png"},
        {L".jpg", L"image/jpeg"}, {L".webp", L"image/webp"}, {L".mp3", L"audio/mpeg"}, {L".mp4", L"video/mp4"},
        {L".wav", L"audio/wav"}, {L".vtt", L"text/vtt; charset=utf-8"}, {L".txt", L"text/plain; charset=utf-8"}};
    for (auto& [extension, type] : types)
        if (Ends(path, extension)) return type;
    return L"application/octet-stream";
}

// The local file behind an address, or empty. The editor's own page is not served to the player's origin.
std::wstring FileFor(const std::wstring& uri, bool& local) {
    bool editor = Starts(uri, PreviewOrigin);
    local = editor || Starts(uri, PlayerOrigin);
    if (!local) return L"";
    auto path = uri.substr(wcslen(editor ? PreviewOrigin : PlayerOrigin));
    path = path.substr(0, path.find_first_of(L"?#"));
    if (path.empty() || path.find(L"..") != std::wstring::npos || path[0] == L'/') return L"";
    for (auto ch : path)
        if (!(iswascii(ch) && (iswalnum(ch) || ch == L'.' || ch == L'/' || ch == L'-' || ch == L'_'))) return L"";
    bool editorOnly = path == L"preview.html" || Starts(path, L"dist/preview/");
    if (editor ? !(editorOnly || path == L"dist/contract.js") : editorOnly) return L"";
    if (Starts(path, L"assets/")) {
        auto name = path.substr(7);
        return assetRoot.empty() || name.find(L'/') != std::wstring::npos ? L"" : assetRoot + L"\\" + name;
    }
    // Only what the editor verified and wrote for this course stands under modules/.
    if (Starts(path, L"modules/")) {
        auto name = path.substr(8);
        return moduleRoot.empty() || name.find(L'/') != std::wstring::npos ? L"" : moduleRoot + L"\\" + name;
    }
    return playerRoot + L"\\" + path;
}

HRESULT Serve(ICoreWebView2WebResourceRequestedEventArgs* args) {
    ComPtr<ICoreWebView2WebResourceRequest> request;
    LPWSTR uri = nullptr;
    if (FAILED(args->get_Request(&request)) || FAILED(request->get_Uri(&uri))) return E_FAIL;
    bool local = false;
    auto file = FileFor(uri, local);
    CoTaskMemFree(uri);
    ComPtr<IStream> stream;
    if (!file.empty() && FAILED(SHCreateStreamOnFileEx(file.c_str(), STGM_READ | STGM_SHARE_DENY_WRITE,
                                                       FILE_ATTRIBUTE_NORMAL, FALSE, nullptr, &stream)))
        stream.Reset();
    std::wstring headers = L"Cache-Control: no-store\r\nX-Content-Type-Options: nosniff";
    if (stream) headers += std::wstring(L"\r\nContent-Type: ") + TypeOf(file);
    ComPtr<ICoreWebView2WebResourceResponse> response;
    auto hr = environment->CreateWebResourceResponse(stream.Get(), stream ? 200 : local ? 404 : 403,
        stream ? L"OK" : local ? L"Not Found" : L"Offline", headers.c_str(), &response);
    return FAILED(hr) ? hr : args->put_Response(response.Get());
}

void Show() {
    if (view && loaded && !script.empty()) view->ExecuteScript(script.c_str(), nullptr);
}

// The probe drives its own hidden WebView through the real player. No OS key injection.
using Then = void (*)(const std::wstring&);

void Ask(HRESULT started) {
    if (FAILED(started)) status = started;
    else waiting = true;
}

void Run(bool inPlayer, const wchar_t* code, Then then) {
    auto done = Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
        [then](HRESULT hr, LPCWSTR result) {
            waiting = false;
            if (FAILED(hr) || !result) status = E_FAIL;
            else then(result);
            return S_OK;
        });
    Ask(inPlayer ? playerFrame->ExecuteScript(code, done.Get()) : view->ExecuteScript(code, done.Get()));
}

void Protocol(const wchar_t* method, const wchar_t* parameters, Then then) {
    Ask(view->CallDevToolsProtocolMethod(method, parameters,
        Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
            [then](HRESULT hr, LPCWSTR json) {
                waiting = false;
                if (FAILED(hr) || !json) status = E_FAIL;
                else then(json);
                return S_OK;
            }).Get()));
}

void Probe() {
    if (!probing || status != 0 || waiting || !loaded) return;
    switch (step) {
        case 0:
            Run(false, L"!!window.enlightPreview && window.enlightPreview.ready", [](const std::wstring& ready) {
                if (ready == L"true" && playerFrame) step = 1;
            });
            break;
        case 1:
            Protocol(L"Page.getFrameTree", L"{}", [](const std::wstring& json) {
                // Check the browser's accessible tree of the player's frame rather than inferring it from HTML.
                auto url = json.find(L"\"url\":\"https://player.enlight.invalid/");
                auto id = url == std::wstring::npos ? url : json.rfind(L"\"id\":\"", url);
                if (id == std::wstring::npos) { status = E_FAIL; return; }
                id += 6;
                auto parameters = L"{\"frameId\":\"" + json.substr(id, json.find(L'"', id) - id) + L"\"}";
                Protocol(L"Accessibility.getFullAXTree", parameters.c_str(), [](const std::wstring& tree) {
                    for (auto needed : {L"\"Safety equipment\"", L"\"What should I wear?\"", L"\"heading\"", L"\"expanded\""})
                        if (tree.find(needed) == std::wstring::npos) { status = E_FAIL; return; }
                    step = 2;
                });
            });
            break;
        case 2:
            Run(false, L"document.querySelector('iframe').focus()", [](const std::wstring&) { step = 3; });
            break;
        case 3:
            Run(true, LR"JS((()=>{const s=document.querySelector('.enl-disclosure');s.focus();
                return !navigator.onLine && document.activeElement===s && s.getAttribute('aria-expanded')==='false'})())JS",
                [](const std::wstring& focused) { if (focused == L"true") step = 4; else status = E_FAIL; });
            break;
        case 4:
            Protocol(L"Input.dispatchKeyEvent",
                LR"({"type":"keyDown","key":"Enter","code":"Enter","windowsVirtualKeyCode":13,"text":"\r"})",
                [](const std::wstring&) { step = 5; });
            break;
        case 5:
            Run(true, L"document.querySelector('.enl-disclosure').getAttribute('aria-expanded')==='true'",
                [](const std::wstring& open) { status = open == L"true" ? 1 : E_FAIL; });
            break;
    }
}

HRESULT Ready(HRESULT hr, ICoreWebView2Controller* created) {
    if (!parent) return S_OK;
    if (FAILED(hr) || !created) { status = FAILED(hr) ? hr : E_FAIL; return S_OK; }
    controller = created;
    hr = controller->get_CoreWebView2(&view);
    if (FAILED(hr)) { status = hr; return S_OK; }
    EventRegistrationToken token{};
    ComPtr<ICoreWebView2_22> sources;
    ComPtr<ICoreWebView2_4> framed;
    ComPtr<ICoreWebView2Settings> settings;
    hr = view.As(&sources);
    if (SUCCEEDED(hr)) hr = view.As(&framed);
    if (SUCCEEDED(hr)) hr = view->get_Settings(&settings);
    // No page in the preview can post to the editor or reach an object of it.
    if (SUCCEEDED(hr)) hr = settings->put_IsWebMessageEnabled(FALSE);
    if (SUCCEEDED(hr)) hr = settings->put_AreHostObjectsAllowed(FALSE);
    // Every request, the frames' included, is answered here: a local file or a refusal.
    if (SUCCEEDED(hr)) hr = sources->AddWebResourceRequestedFilterWithRequestSourceKinds(L"*",
        COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL, COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS_ALL);
    if (SUCCEEDED(hr)) hr = view->add_WebResourceRequested(
        Callback<ICoreWebView2WebResourceRequestedEventHandler>(
            [](ICoreWebView2*, ICoreWebView2WebResourceRequestedEventArgs* args) { return Serve(args); }).Get(), &token);
    if (SUCCEEDED(hr)) hr = framed->add_FrameCreated(Callback<ICoreWebView2FrameCreatedEventHandler>(
        [](ICoreWebView2*, ICoreWebView2FrameCreatedEventArgs* args) {
            ComPtr<ICoreWebView2Frame> frame;
            if (SUCCEEDED(args->get_Frame(&frame))) frame.As(&playerFrame);
            picking = false;
            return S_OK;
        }).Get(), &token);
    if (SUCCEEDED(hr)) hr = view->add_NewWindowRequested(Callback<ICoreWebView2NewWindowRequestedEventHandler>(
        [](ICoreWebView2*, ICoreWebView2NewWindowRequestedEventArgs* args) { return args->put_Handled(TRUE); }).Get(), &token);
    if (SUCCEEDED(hr)) hr = view->add_NavigationStarting(Callback<ICoreWebView2NavigationStartingEventHandler>(
        [](ICoreWebView2*, ICoreWebView2NavigationStartingEventArgs* args) {
            LPWSTR uri = nullptr;
            if (FAILED(args->get_Uri(&uri))) return E_FAIL;
            bool allowed = Starts(uri, PreviewOrigin);
            CoTaskMemFree(uri);
            return args->put_Cancel(!allowed);
        }).Get(), &token);
    if (FAILED(hr)) { status = hr; return S_OK; }
    view->add_NavigationCompleted(Callback<ICoreWebView2NavigationCompletedEventHandler>(
        [](ICoreWebView2*, ICoreWebView2NavigationCompletedEventArgs* args) {
            BOOL ok = FALSE;
            args->get_IsSuccess(&ok);
            if (!ok) { status = E_FAIL; return S_OK; }
            loaded = true;
            Show();
            if (!probing) status = 1;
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
            if ((key == VK_F6 || key == VK_F1) && kind == COREWEBVIEW2_KEY_EVENT_KIND_KEY_DOWN) {
                helpRequested = key == VK_F1;
                args->put_Handled(TRUE);
                ReturnToOutline();
            }
            return S_OK;
        }).Get(), &token);
    controller->put_Bounds(pane);
    controller->put_IsVisible(shown);
    auto open = [] {
        auto hr = view->Navigate((std::wstring(PreviewOrigin) + L"preview.html").c_str());
        if (FAILED(hr)) status = hr;
    };
    if (!probing) open();
    else {
        auto request = view->CallDevToolsProtocolMethod(L"Network.emulateNetworkConditions",
            LR"({"offline":true,"latency":0,"downloadThroughput":-1,"uploadThroughput":-1})",
            Callback<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>(
                [open](HRESULT result, LPCWSTR) {
                    if (FAILED(result)) status = result;
                    else open();
                    return S_OK;
                }).Get());
        if (FAILED(request)) status = request;
    }
    return S_OK;
}
}

#define API extern "C" __declspec(dllexport)
API HRESULT OpenPreview(HWND window, const wchar_t* profile, const wchar_t* player, int probe) {
    probing = probe != 0;
    playerRoot = player;
    auto hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(hr)) return hr;
    initialized = true;
    parent = window;
    return CreateCoreWebView2EnvironmentWithOptions(nullptr, profile, nullptr,
        Callback<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>(
            [](HRESULT result, ICoreWebView2Environment* env) {
                if (!parent) return S_OK;
                if (FAILED(result) || !env) { status = FAILED(result) ? result : E_FAIL; return S_OK; }
                environment = env;
                auto start = env->CreateCoreWebView2Controller(parent,
                    Callback<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>(Ready).Get());
                if (FAILED(start)) status = start;
                return S_OK;
            }).Get());
}
API int PreviewStatus() {
    Probe();
    return status;
}
API int TakeFocusReturn() {
    if (!returning) return 0;
    returning = false;
    const int action = helpRequested ? 2 : 1;
    helpRequested = false;
    return action;
}
// Hands over what the last question found, then asks again. code returns a part's ID or null.
API int TakePick(const wchar_t* code, wchar_t* id, int length) {
    int taken = 0;
    if (id && !picked.empty() && static_cast<int>(picked.size()) < length) {
        wcscpy_s(id, length, picked.c_str());
        taken = 1;
    }
    picked.clear();
    if (code && playerFrame && shown && !picking) {
        auto done = Callback<ICoreWebView2ExecuteScriptCompletedHandler>([](HRESULT hr, LPCWSTR result) {
            picking = false;
            // A string comes back as JSON, in quotes.
            std::wstring text = SUCCEEDED(hr) && result ? result : L"";
            if (text.size() > 2 && text.front() == L'"') picked = text.substr(1, text.size() - 2);
            return S_OK;
        });
        picking = SUCCEEDED(playerFrame->ExecuteScript(code, done.Get()));
    }
    return taken;
}
// Lets the probe click inside the player.
API int ProbeClick(const wchar_t* code) {
    return probing && code && playerFrame && SUCCEEDED(playerFrame->ExecuteScript(code, nullptr));
}
API void SetPane(int left, int top, int width, int height) {
    pane = { left, top, left + width, top + height };
    if (controller && !away) controller->put_Bounds(pane);
}
// Returns 1 while the preview is in its own window.
API int DetachPreview(int detach) {
    if (!detach) Dock();
    if (!detach || away || !controller) return away != nullptr;
    WNDCLASSW kind{};
    kind.lpfnWndProc = AwayProc;
    kind.hInstance = GetModuleHandleW(nullptr);
    kind.hCursor = LoadCursorW(nullptr, MAKEINTRESOURCEW(32512));
    kind.lpszClassName = L"EnlightPreview";
    RegisterClassW(&kind);
    HMONITOR monitor = nullptr;
    EnumDisplayMonitors(nullptr, nullptr, OtherMonitor, reinterpret_cast<LPARAM>(&monitor));
    if (!monitor) monitor = MonitorFromWindow(parent, MONITOR_DEFAULTTONEAREST);
    MONITORINFO info{ sizeof(info) };
    GetMonitorInfoW(monitor, &info);
    const auto width = info.rcWork.right - info.rcWork.left, height = info.rcWork.bottom - info.rcWork.top;
    // The probe's window stays off the screen and is never activated.
    away = CreateWindowExW(0, kind.lpszClassName, L"Enlight preview", WS_OVERLAPPEDWINDOW,
        probing ? -24000 : info.rcWork.left + width / 8, probing ? -24000 : info.rcWork.top + height / 8,
        width * 3 / 4, height * 3 / 4, nullptr, nullptr, kind.hInstance, nullptr);
    if (!away) return 0;
    if (FAILED(controller->put_ParentWindow(away))) {
        DestroyWindow(away);
        away = nullptr;
        return 0;
    }
    FillAway();
    controller->put_IsVisible(TRUE);
    ShowWindow(away, probing ? SW_SHOWNOACTIVATE : SW_SHOW);
    return 1;
}
API int PreviewDetached() { return away != nullptr; }
// Closes the detached window as its title bar would.
API int ProbeCloseDetached() { return probing && away && PostMessageW(away, WM_CLOSE, 0, 0); }
// The preview must sit exactly on the canvas, inside the window, at the requested scale.
API int ProbeScale(int dpi) {
    if (!probing || !controller) return 0;
    ComPtr<ICoreWebView2Controller3> scaling;
    if (FAILED(controller.As(&scaling))) return 0;
    if (dpi != testDpi) {
        if (FAILED(scaling->put_ShouldDetectMonitorScaleChanges(FALSE)) ||
            FAILED(scaling->put_RasterizationScale(dpi / 96.0))) return 0;
        testDpi = dpi;
    }
    double actualScale = 0;
    if (FAILED(scaling->get_RasterizationScale(&actualScale)) || actualScale != dpi / 96.0) return 0;
    RECT actual{}, client{};
    GetClientRect(parent, &client);
    return SUCCEEDED(controller->get_Bounds(&actual)) && EqualRect(&actual, &pane) &&
        actual.left > 0 && actual.right > actual.left && actual.right < client.right && actual.bottom <= client.bottom;
}
// SDL 3.4.22 keyboard layout. Events stay on Goo's process-local queue.
API int ProbeKey(int scan, int modifiers) {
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
        // Enter and letters are named by character, the arrows and function keys by position.
        e.key = scan == 40 ? 13 : scan == 41 ? 27 : scan == 29 ? 'z' : scan == 22 ? 's' : 0x40000000u | scan;
        e.modifiers = static_cast<USHORT>(modifiers);
        e.down = type == 0x300;
        if (!push(&e)) return 0;
    }
    return 1;
}
// assets is the folder with the course's asset originals, modules the one with its modules' player code, or
// empty; code is one call into the preview page.
API void ShowCourse(const wchar_t* assets, const wchar_t* modules, const wchar_t* code) {
    if (!assets || !modules || !code) return;
    assetRoot = assets;
    moduleRoot = modules;
    script = code;
    Show();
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
    if (!controller) return E_UNEXPECTED;
    if (away && !probing) SetForegroundWindow(away);
    auto hr = controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_NEXT);
    // F6 is an explicit transfer. If WebView2 rejects directional entry, ask for
    // programmatic focus instead. Propagate failures so the probe still checks the handoff.
    return hr == E_INVALIDARG
        ? controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC)
        : hr;
}
API void ClosePreview() {
    Dock();
    parent = nullptr;
    if (controller) controller->Close();
    playerFrame.Reset();
    view.Reset();
    controller.Reset();
    environment.Reset();
    if (initialized) CoUninitialize();
    initialized = false;
}
