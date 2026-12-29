// Query only this application's window. Run on a worker thread while Goo services WM_GETOBJECT.
#define NOMINMAX
#include <windows.h>
#include <uiautomation.h>
#include <wrl.h>
#pragma comment(lib, "oleaut32.lib")
using Microsoft::WRL::ComPtr;

static int ReadOutline(HWND window) {
    ComPtr<IUIAutomation> client;
    if (FAILED(CoCreateInstance(__uuidof(CUIAutomation), nullptr, CLSCTX_INPROC_SERVER,
                                IID_PPV_ARGS(&client)))) return -1;
    ComPtr<IUIAutomationElement> root;
    if (FAILED(client->ElementFromHandle(window, &root)) || !root) return -2;
    ComPtr<IUIAutomationCondition> any;
    if (FAILED(client->CreateTrueCondition(&any))) return -3;
    ComPtr<IUIAutomationElementArray> elements;
    if (FAILED(root->FindAll(TreeScope_Descendants, any.Get(), &elements)) || !elements) return -4;
    int count = 0;
    elements->get_Length(&count);
    int mask = 0;
    for (int i = 0; i < count; ++i) {
        ComPtr<IUIAutomationElement> element;
        if (FAILED(elements->GetElement(i, &element)) || !element) continue;
        CONTROLTYPEID type{};
        BSTR name = nullptr;
        element->get_CurrentControlType(&type);
        if (FAILED(element->get_CurrentName(&name)) || !name) continue;
        if (type == UIA_ButtonControlTypeId) {
            if (!wcscmp(name, L"Lesson 1, Safety equipment")) {
                mask |= 1;
                ComPtr<IUIAutomationTogglePattern> toggle;
                ToggleState state{};
                if (SUCCEEDED(element->GetCurrentPatternAs(UIA_TogglePatternId, IID_PPV_ARGS(&toggle))) &&
                    toggle && SUCCEEDED(toggle->get_CurrentToggleState(&state)) && state == ToggleState_On)
                    mask |= 16;
            }
            if (!wcscmp(name, L"Lesson 2, Marked walkways")) mask |= 2;
            if (!wcscmp(name, L"Focus preview (F6)")) mask |= 4;
            if (!wcscmp(name, L"What should I wear?")) {
                ComPtr<IUIAutomationExpandCollapsePattern> disclosure;
                ExpandCollapseState state{};
                if (SUCCEEDED(element->GetCurrentPatternAs(UIA_ExpandCollapsePatternId, IID_PPV_ARGS(&disclosure))) &&
                    disclosure && SUCCEEDED(disclosure->get_CurrentExpandCollapseState(&state)) &&
                    state == ExpandCollapseState_Expanded) mask |= 32;
            }
        }
        if (type == UIA_EditControlTypeId && !wcscmp(name, L"Lesson title")) mask |= 8;
        SysFreeString(name);
    }
    return mask;
}

extern "C" __declspec(dllexport) int ProbeAccessibility(HWND window) {
    auto hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(hr)) return -5;
    int result = ReadOutline(window);
    CoUninitialize();
    return result;
}
