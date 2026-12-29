// osshot.exe: the small resident part. Owns the tray icon and hotkeys, freezes the screen, and starts osshot.UI.exe on demand.
#include <windows.h>
#include <shellapi.h>
#include <dwmapi.h>
#include <string>
#pragma comment(lib, "user32")
#pragma comment(lib, "gdi32")
#pragma comment(lib, "shell32")
#pragma comment(lib, "dwmapi")
#pragma comment(lib, "advapi32")

// Shared with src/Agent.cs
enum { WM_TRAY = WM_APP + 1, WM_KEYS, WM_CMD, WM_READY, WM_RECENT_CLOSED };
enum { CMD_CAPTURE = 1, CMD_RECENT, CMD_FOLDER, CMD_SETTINGS, CMD_EXIT };
struct Frame { LONG x, y, w, h, down, up, cancel, dx, dy, ux, uy, pad[5]; }; // 64 bytes, then top-down BGR32 pixels

const wchar_t *Class = L"osshot.Agent", *OverlayTitle = L"osshot seçim", *ToastTitle = L"osshot bildirim", *RecentTitle = L"osshot: son görüntüler";
HINSTANCE inst; HWND wnd, dim, shield; HANDLE map; Frame* frame; UINT taskbarCreated; ULONGLONG recentClosed;

DWORD Key(const wchar_t* name, DWORD fallback) {
    DWORD v = 0, n = sizeof v;
    return RegGetValueW(HKEY_CURRENT_USER, L"Software\\osshot", name, RRF_RT_REG_DWORD, nullptr, &v, &n) == ERROR_SUCCESS ? v : fallback;
}
const wchar_t* T(const wchar_t* tr, const wchar_t* en) { // same rule as src/Lang.cs, read each time so a change in the settings shows at once
    DWORD l = Key(L"Language", 0);
    return (l == 1 || l == 2 ? l == 1 : PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_TURKISH) ? tr : en;
}
DWORD CaptureKey() { return Key(L"CaptureKey", (MOD_CONTROL | MOD_ALT) << 16 | 'S'); }
DWORD RecentKey() { return Key(L"RecentKey", (MOD_CONTROL | MOD_ALT) << 16 | 'D'); }

void DropKeys() { UnregisterHotKey(wnd, CMD_CAPTURE); UnregisterHotKey(wnd, CMD_RECENT); }
int TakeKeys() { // returns a bit per hotkey that another program owns
    DropKeys(); KillTimer(wnd, 2);
    DWORD c = CaptureKey(), r = RecentKey(); int failed = 0;
    if (!RegisterHotKey(wnd, CMD_CAPTURE, c >> 16 | MOD_NOREPEAT, c & 0xFFFF)) failed |= 1;
    if (!RegisterHotKey(wnd, CMD_RECENT, r >> 16 | MOD_NOREPEAT, r & 0xFFFF)) failed |= 2;
    return failed;
}

std::wstring KeyText(DWORD k) {
    std::wstring s; UINT m = k >> 16, vk = k & 0xFFFF;
    if (m & MOD_CONTROL) s += L"Ctrl+"; if (m & MOD_ALT) s += L"Alt+"; if (m & MOD_SHIFT) s += L"Shift+"; if (m & MOD_WIN) s += L"Win+";
    if ((vk >= '0' && vk <= '9') || (vk >= 'A' && vk <= 'Z')) return s + (wchar_t)vk;
    wchar_t n[40] = L""; GetKeyNameTextW(MapVirtualKeyW(vk, MAPVK_VK_TO_VSC) << 16, n, 40);
    return s + n;
}

void Tray(DWORD op, const wchar_t* title = nullptr, const wchar_t* text = nullptr) {
    NOTIFYICONDATAW n{ sizeof n }; n.hWnd = wnd; n.uID = 1; n.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP; n.uCallbackMessage = WM_TRAY;
    n.hIcon = (HICON)LoadImageW(inst, MAKEINTRESOURCEW(1), IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_SHARED);
    lstrcpynW(n.szTip, L"osshot", 128);
    if (text) { n.uFlags |= NIF_INFO; n.dwInfoFlags = NIIF_WARNING; lstrcpynW(n.szInfoTitle, title, 64); lstrcpynW(n.szInfo, text, 256); }
    Shell_NotifyIconW(op, &n);
}

bool StartUi(const wchar_t* args) {
    wchar_t dir[MAX_PATH]; GetModuleFileNameW(nullptr, dir, MAX_PATH); *(wcsrchr(dir, L'\\') + 1) = 0;
    std::wstring exe = std::wstring(dir) + L"osshot.UI.exe", cmd = L"\"" + exe + L"\" " + args;
    STARTUPINFOW si{ sizeof si }; PROCESS_INFORMATION pi;
    if (!CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, FALSE, 0, nullptr, dir, &si, &pi)) {
        Tray(NIM_MODIFY, T(L"osshot açılamadı", L"osshot could not open"), T(L"osshot.UI.exe başlatılamadı. osshot'u yeniden kurmayı dene.", L"osshot.UI.exe did not start. Try installing osshot again.")); return false;
    }
    AllowSetForegroundWindow(pi.dwProcessId);
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return true;
}

void EndFreeze() {
    KillTimer(wnd, 1);
    if (dim) { HWND d = dim; dim = nullptr; DestroyWindow(d); }
    if (shield) { DestroyWindow(shield); shield = nullptr; }
    if (frame) { UnmapViewOfFile(frame); frame = nullptr; }
    if (map) { CloseHandle(map); map = nullptr; }
}

const COLORREF HoleColor = RGB(255, 0, 254);
RECT Selection() { // same rule as OverlayWindow.Span: both end pixels included
    if (!frame || !frame->down) return RECT{};
    return RECT{ min(frame->dx, frame->ux), min(frame->dy, frame->uy), max(frame->dx, frame->ux) + 1, max(frame->dy, frame->uy) + 1 };
}
void Track(LPARAM l) {
    RECT a = Selection(); frame->ux = (short)LOWORD(l); frame->uy = (short)HIWORD(l);
    RECT b = Selection(), u; UnionRect(&u, &a, &b); InflateRect(&u, 3, 3); InvalidateRect(dim, &u, FALSE); UpdateWindow(dim);
}

// Our own toast or panel must never end up in a shot.
BOOL CALLBACK HideOwn(HWND h, LPARAM hidden) {
    wchar_t t[64];
    if (IsWindowVisible(h) && GetWindowTextW(h, t, 64) && (!lstrcmpW(t, ToastTitle) || !lstrcmpW(t, RecentTitle))) { ShowWindow(h, SW_HIDE); *(bool*)hidden = true; }
    return TRUE;
}

void Capture() {
    if (dim) return;
    if (HWND open = FindWindowW(nullptr, OverlayTitle)) { SetForegroundWindow(open); return; }
    bool hidden = false; EnumWindows(HideOwn, (LPARAM)&hidden);
    if (hidden) { DwmFlush(); Sleep(30); DwmFlush(); }

    int x = GetSystemMetrics(SM_XVIRTUALSCREEN), y = GetSystemMetrics(SM_YVIRTUALSCREEN), w = GetSystemMetrics(SM_CXVIRTUALSCREEN), h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
    map = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, sizeof(Frame) + (DWORD)w * h * 4, L"Local\\osshot.Frame");
    if (map && GetLastError() == ERROR_ALREADY_EXISTS) { CloseHandle(map); map = nullptr; return; } // a previous overlay is still starting
    if (!map) return;
    frame = (Frame*)MapViewOfFile(map, FILE_MAP_WRITE, 0, 0, sizeof(Frame));
    BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), w, -h, 1, 32, BI_RGB } }; void* bits;
    HDC screen = GetDC(nullptr), mem = CreateCompatibleDC(screen);
    HBITMAP bmp = CreateDIBSection(screen, &bi, DIB_RGB_COLORS, &bits, map, sizeof(Frame));
    bool ok = frame && bmp;
    if (ok) { HGDIOBJ old = SelectObject(mem, bmp); ok = BitBlt(mem, 0, 0, w, h, screen, x, y, SRCCOPY); GdiFlush(); SelectObject(mem, old); }
    if (bmp) DeleteObject(bmp);
    DeleteDC(mem); ReleaseDC(nullptr, screen);
    if (!ok) { EndFreeze(); return; }
    *frame = Frame{ x, y, w, h };

    // Dim at once, so the key press feels instant while the UI process loads behind it.
    // The selection is a color-keyed hole that mouse clicks fall through, so an invisible shield sits behind it.
    shield = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, L"osshot.Dim", L"", WS_POPUP, x, y, w, h, nullptr, nullptr, inst, nullptr);
    SetLayeredWindowAttributes(shield, 0, 1, LWA_ALPHA);
    ShowWindow(shield, SW_SHOWNOACTIVATE);
    dim = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW, L"osshot.Dim", L"", WS_POPUP, x, y, w, h, nullptr, nullptr, inst, nullptr);
    SetLayeredWindowAttributes(dim, HoleColor, 0x8F, LWA_ALPHA | LWA_COLORKEY);
    ShowWindow(dim, SW_SHOW); SetForegroundWindow(dim); UpdateWindow(dim);
    SetTimer(wnd, 1, 8000, nullptr); // never leave the screen dimmed if the UI fails
    if (!StartUi(L"--frame")) EndFreeze();
}

void Recent() {
    if (dim || FindWindowW(nullptr, OverlayTitle)) return;
    if (HWND open = FindWindowW(nullptr, RecentTitle)) { PostMessageW(open, WM_CLOSE, 0, 0); return; }
    if (GetTickCount64() - recentClosed < 300) return; // this very click just closed it
    StartUi(L"--recent");
}

void Menu() {
    HMENU m = CreatePopupMenu();
    AppendMenuW(m, 0, CMD_CAPTURE, (T(L"Görüntü al", L"Take a shot") + (L"\t" + KeyText(CaptureKey()))).c_str());
    AppendMenuW(m, 0, CMD_RECENT, (T(L"Son görüntüler", L"Recent shots") + (L"\t" + KeyText(RecentKey()))).c_str());
    AppendMenuW(m, 0, CMD_FOLDER, T(L"Kayıt klasörü", L"Save folder"));
    AppendMenuW(m, 0, CMD_SETTINGS, T(L"Ayarlar", L"Settings"));
    AppendMenuW(m, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(m, 0, CMD_EXIT, T(L"Çıkış", L"Exit"));
    POINT p; GetCursorPos(&p);
    SetForegroundWindow(wnd); // lets an outside click close the menu
    int c = TrackPopupMenu(m, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.x, p.y, 0, wnd, nullptr);
    DestroyMenu(m); PostMessageW(wnd, WM_NULL, 0, 0);
    if (c == CMD_CAPTURE) { Sleep(200); Capture(); }
    else if (c == CMD_RECENT) Recent();
    else if (c == CMD_FOLDER) StartUi(L"--folder");
    else if (c == CMD_SETTINGS) StartUi(L"--settings");
    else if (c == CMD_EXIT) DestroyWindow(wnd);
}

LRESULT CALLBACK DimProc(HWND h, UINT m, WPARAM w, LPARAM l) {
    if (frame && h == dim) switch (m) { // positions are relative to the virtual screen, as the UI expects
    case WM_LBUTTONDOWN: if (!frame->down) { SetCapture(h); frame->dx = frame->ux = (short)LOWORD(l); frame->dy = frame->uy = (short)HIWORD(l); frame->down = 1; Track(l); } return 0;
    case WM_MOUSEMOVE: if (frame->down && !frame->up) Track(l); return 0;
    case WM_LBUTTONUP: if (frame->down && !frame->up) { Track(l); frame->up = 1; ReleaseCapture(); } return 0;
    case WM_ERASEBKGND: return 1;
    case WM_PAINT: {
        PAINTSTRUCT ps; HDC dc = BeginPaint(h, &ps); RECT s = Selection(), all; GetClientRect(h, &all);
        if (!IsRectEmpty(&s)) {
            HBRUSH hole = CreateSolidBrush(HoleColor), edge = CreateSolidBrush(RGB(255, 138, 61)); RECT o = s; InflateRect(&o, 2, 2);
            FillRect(dc, &s, hole); ExcludeClipRect(dc, s.left, s.top, s.right, s.bottom);
            FillRect(dc, &o, edge); ExcludeClipRect(dc, o.left, o.top, o.right, o.bottom);
            DeleteObject(hole); DeleteObject(edge);
        }
        FillRect(dc, &all, (HBRUSH)GetClassLongPtrW(h, GCLP_HBRBACKGROUND)); EndPaint(h, &ps); return 0;
    }
    case WM_KEYDOWN: if (w == VK_ESCAPE) { frame->cancel = 1; EndFreeze(); } return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

LRESULT CALLBACK Proc(HWND h, UINT m, WPARAM w, LPARAM l) {
    if (m == taskbarCreated && m) { Tray(NIM_ADD); return 0; } // Explorer restarted
    switch (m) {
    case WM_HOTKEY: if (w == CMD_CAPTURE) Capture(); else Recent(); return 0;
    case WM_CMD: if (w == CMD_CAPTURE) Capture(); else if (w == CMD_RECENT) Recent(); else if (w == CMD_EXIT) DestroyWindow(h); return 0;
    case WM_KEYS:
        if (!w) return TakeKeys();
        DropKeys(); SetTimer(h, 2, 60000, nullptr); // come back even if the settings window dies
        return 0;
    case WM_READY: EndFreeze(); return 1;
    case WM_RECENT_CLOSED: recentClosed = GetTickCount64(); return 0;
    case WM_TIMER: if (w == 1) EndFreeze(); else TakeKeys(); return 0;
    case WM_TRAY: if (LOWORD(l) == WM_LBUTTONUP) Recent(); else if (LOWORD(l) == WM_RBUTTONUP) Menu(); return 0;
    case WM_DESTROY: EndFreeze(); DropKeys(); Tray(NIM_DELETE); PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

int WINAPI wWinMain(HINSTANCE i, HINSTANCE, PWSTR args, int) {
    inst = i;
    if (wcsstr(args, L"--from-menu")) Sleep(250); // let the context menu fade out first
    WPARAM cmd = wcsstr(args, L"--capture") ? CMD_CAPTURE : wcsstr(args, L"--background") ? 0 : CMD_RECENT;
    CreateMutexW(nullptr, TRUE, L"Local\\osshot.Agent.Instance");
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        HWND other = nullptr;
        for (int n = 0; n < 40 && !(other = FindWindowW(Class, nullptr)); n++) Sleep(25);
        if (other && cmd) { AllowSetForegroundWindow(ASFW_ANY); PostMessageW(other, WM_CMD, cmd, 0); }
        return 0;
    }
    // Dark native menus (undocumented but stable since Windows 10 1903: SetPreferredAppMode(AllowDark)).
    if (HMODULE ux = LoadLibraryExW(L"uxtheme.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32))
        if (auto mode = (int(WINAPI*)(int))GetProcAddress(ux, MAKEINTRESOURCEA(135))) mode(1);

    WNDCLASSW c{}; c.lpfnWndProc = Proc; c.hInstance = i; c.lpszClassName = Class; RegisterClassW(&c);
    c.lpfnWndProc = DimProc; c.lpszClassName = L"osshot.Dim"; c.hCursor = LoadCursorW(nullptr, IDC_CROSS); c.hbrBackground = CreateSolidBrush(RGB(7, 9, 13)); RegisterClassW(&c);
    taskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");
    wnd = CreateWindowExW(WS_EX_TOOLWINDOW, Class, L"", WS_POPUP, 0, 0, 0, 0, nullptr, nullptr, i, nullptr);
    Tray(NIM_ADD);
    if (int f = TakeKeys()) {
        std::wstring t = (f & 1 ? KeyText(CaptureKey()) : KeyText(RecentKey())) + T(L" başka bir program tarafından kullanılıyor. Ayarlardan farklı bir kısayol seç.", L" is used by another program. Choose a different shortcut in the settings.");
        Tray(NIM_MODIFY, T(L"Kısayol kullanılamıyor", L"Shortcut unavailable"), t.c_str());
    }
    if (cmd) PostMessageW(wnd, WM_CMD, cmd, 0);
    MSG m;
    while (GetMessageW(&m, nullptr, 0, 0) > 0) { TranslateMessage(&m); DispatchMessageW(&m); }
    return 0;
}
