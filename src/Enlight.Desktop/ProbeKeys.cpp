// Key presses for the probes, put on Goo's own queue. Nothing is injected into the system.
#define NOMINMAX
#include <windows.h>

// SDL 3.4.22 keyboard layout. Events stay on Goo's process-local queue.
extern "C" __declspec(dllexport) int ProbeKey(int scan, int modifiers) {
    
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
