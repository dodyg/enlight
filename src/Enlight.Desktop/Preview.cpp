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
int page;
bool initialized;

void Layout() {
    if (!controller) return;
    RECT bounds{};
    GetClientRect(parent, &bounds);
    bounds.left = MulDiv(280, GetDpiForWindow(parent), 96);
    controller->put_Bounds(bounds);
}

LRESULT CALLBACK Subclass(HWND window, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR) {
    if (message == WM_SIZE || message == WM_DPICHANGED) Layout();
    return DefSubclassProc(window, message, w, l);
}

void Render() {
    if (!view) return;
    status = 0;
    std::wstring html = LR"html(<!doctype html><html lang="en"><meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<title>Warehouse induction</title>
<style>
body{font:18px/1.6 system-ui;color:#173b39;background:#f2f6f4;margin:0}
main{max-width:36em;padding:10% 8%} small{color:#24675c;letter-spacing:.13em;font-weight:bold}
h1{font-size:clamp(2rem,5vw,3rem);line-height:1.12}
details{background:white;padding:1.2em;border-left:4px solid #16806e;margin-top:2em}
summary{cursor:pointer;font-weight:600}summary:focus-visible{outline:3px solid #126455}
</style><main>)html";
    html += page == 0 ?
        L"<small>LESSON 01 / 02</small><h1>Safety equipment</h1><p>Check the signs at the warehouse entrance before you step onto the floor.</p><details><summary>What should I wear?</summary>Wear safety footwear and a high-visibility vest. Follow the posted requirements for each zone.</details>" :
        L"<small>LESSON 02 / 02</small><h1>Marked walkways</h1><p>Stay inside the marked pedestrian route when moving between work areas.</p><details><summary>What if the route is blocked?</summary>Stop and report the obstruction. Use a designated alternative route.</details>";
    html += L"</main></html>";
    auto hr = view->NavigateToString(html.c_str());
    if (FAILED(hr)) status = hr;
}

HRESULT Ready(HRESULT hr, ICoreWebView2Controller* created) {
    if (!parent) return S_OK;
    if (FAILED(hr) || !created) { status = FAILED(hr) ? hr : E_FAIL; return S_OK; }
    controller = created;
    hr = controller->get_CoreWebView2(&view);
    if (FAILED(hr)) { status = hr; return S_OK; }
    EventRegistrationToken token{};
    view->add_NavigationCompleted(Callback<ICoreWebView2NavigationCompletedEventHandler>(
        [](ICoreWebView2*, ICoreWebView2NavigationCompletedEventArgs* args) {
            BOOL ok = FALSE;
            args->get_IsSuccess(&ok);
            status = ok ? 1 : E_FAIL;
            return S_OK;
        }).Get(), &token);
    controller->add_MoveFocusRequested(Callback<ICoreWebView2MoveFocusRequestedEventHandler>(
        [](ICoreWebView2Controller*, ICoreWebView2MoveFocusRequestedEventArgs* args) {
            SetFocus(parent);
            args->put_Handled(TRUE);
            return S_OK;
        }).Get(), &token);
    Layout();
    controller->put_IsVisible(TRUE);
    Render();
    return S_OK;
}
}

#define API extern "C" __declspec(dllexport)
API HRESULT OpenPreview(HWND window, const wchar_t* profile) {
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
API void SelectPage(int index) { page = index; Render(); }
API void FocusPreview() { if (controller) controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC); }
API void ClosePreview() {
    if (parent) RemoveWindowSubclass(parent, Subclass, 1);
    parent = nullptr;
    if (controller) controller->Close();
    view.Reset();
    controller.Reset();
    if (initialized) CoUninitialize();
    initialized = false;
}
