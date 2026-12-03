#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <imm.h>
#include <strsafe.h>

// The resident process has no managed runtime, renderer, polling loop or timer.
// Windows delivers hotkeys and tray events; the editor runs only while needed.
static constexpr wchar_t WindowClass[] = L"QingSnap.NativeHost.v1";
static constexpr UINT TrayMessage = WM_APP + 1;
static constexpr UINT Capture = 1, Home = 2, Settings = 3, Folder = 4, Quit = 5;
static constexpr UINT HotkeyId = 100;
static NOTIFYICONDATAW tray = {};
static UINT commandMessage, editorMessage, taskbarCreated;
static wchar_t editorPath[32768], configuration[MAX_PATH];
static UINT modifiers = MOD_CONTROL, shortcut = VK_SPACE;
static HANDLE editorProcess = nullptr;
static HWND hostWindow = nullptr;
static UINT activeHotkeyId = 0;

static BOOL NotifyShell(DWORD operation) {
    // The shell API is only needed while changing the tray icon/notification.
    // Keep its code and dependencies unloadable during indefinite background waits.
    HMODULE shell = LoadLibraryExW(L"shell32.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!shell) return FALSE;
    using NotifyFunction = BOOL(WINAPI*)(DWORD, PNOTIFYICONDATAW);
    const auto notify = reinterpret_cast<NotifyFunction>(GetProcAddress(shell, "Shell_NotifyIconW"));
    const BOOL result = notify ? notify(operation, &tray) : FALSE;
    FreeLibrary(shell);
    return result;
}

static void Balloon(const wchar_t* message) {
    tray.uFlags = NIF_INFO;
    StringCchCopyW(tray.szInfoTitle, ARRAYSIZE(tray.szInfoTitle), L"轻截");
    StringCchCopyW(tray.szInfo, ARRAYSIZE(tray.szInfo), message);
    tray.dwInfoFlags = NIIF_INFO;
    NotifyShell(NIM_MODIFY);
}

static bool ValidHotkey(UINT mods, UINT key) {
    return mods != 0 && (mods & ~15u) == 0 && key > 0 && key <= 254
        && key != VK_CONTROL && key != VK_SHIFT && key != VK_MENU && key != VK_LWIN && key != VK_RWIN && key != VK_ESCAPE && key != VK_PACKET;
}

static bool ChangeHotkey(UINT mods, UINT key) {
    if (!ValidHotkey(mods, key)) return false;
    if (mods == modifiers && key == shortcut && GetPropW(hostWindow, L"HotkeyReady")) return true;
    // Reserve a different ID first so failure leaves the old shortcut intact.
    const UINT candidate = activeHotkeyId == HotkeyId ? HotkeyId + 1 : HotkeyId;
    if (!RegisterHotKey(hostWindow, candidate, mods | MOD_NOREPEAT, key)) return false;
    if (activeHotkeyId) UnregisterHotKey(hostWindow, activeHotkeyId);
    activeHotkeyId = candidate; modifiers = mods; shortcut = key;
    SetPropW(hostWindow, L"HotkeyReady", reinterpret_cast<HANDLE>(1));
    wchar_t value[32];
    StringCchPrintfW(value, ARRAYSIZE(value), L"%u", mods); WritePrivateProfileStringW(L"Hotkey", L"Modifiers", value, configuration);
    StringCchPrintfW(value, ARRAYSIZE(value), L"%u", key); WritePrivateProfileStringW(L"Hotkey", L"Key", value, configuration);
    return true;
}

static HWND EditorWindow() {
    if (!editorProcess || WaitForSingleObject(editorProcess, 0) == WAIT_OBJECT_0) {
        if (editorProcess) { CloseHandle(editorProcess); editorProcess = nullptr; }
        return nullptr;
    }
    HWND found = FindWindowW(nullptr, L"QingSnap.Editor.Commands");
    DWORD processId = 0; if (found) GetWindowThreadProcessId(found, &processId);
    return found && processId == GetProcessId(editorProcess) ? found : nullptr;
}

static void LaunchEditor(UINT command) {
    if (HWND window = EditorWindow()) {
        AllowSetForegroundWindow(GetProcessId(editorProcess));
        PostMessageW(window, editorMessage, command, 0); return;
    }
    if (editorProcess) return; // Editor startup is already in progress.
    wchar_t line[32768];
    const wchar_t* argument = command == Capture ? L"--capture" : command == Settings ? L"--settings" : command == Folder ? L"--open-folder" : L"--home";
    if (FAILED(StringCchPrintfW(line, ARRAYSIZE(line), L"\"%s\" --hosted %s", editorPath, argument))) return;
    STARTUPINFOW startup = {}; startup.cb = sizeof(startup);
    PROCESS_INFORMATION process = {};
    if (!CreateProcessW(editorPath, line, nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &process)) {
        Balloon(L"无法打开截图编辑器。请完整解压程序，保留 QingSnap.Editor.exe 与主程序在同一文件夹。"); return;
    }
    editorProcess = process.hProcess; CloseHandle(process.hThread);
    AllowSetForegroundWindow(process.dwProcessId);
}

static void AddTray() {
    tray.cbSize = sizeof(tray); tray.hWnd = hostWindow; tray.uID = 1;
    tray.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP; tray.uCallbackMessage = TrayMessage;
    if (!tray.hIcon) tray.hIcon = LoadIconW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1));
    StringCchCopyW(tray.szTip, ARRAYSIZE(tray.szTip), L"轻截 · 随时截取好时刻");
    NotifyShell(NIM_ADD);
    tray.uVersion = NOTIFYICON_VERSION_4; NotifyShell(NIM_SETVERSION);
}

static void Menu() {
    HMENU menu = CreatePopupMenu();
    wchar_t key[96] = {}, label[160] = {};
    if (modifiers & MOD_CONTROL) StringCchCatW(key, ARRAYSIZE(key), L"Ctrl + ");
    if (modifiers & MOD_ALT) StringCchCatW(key, ARRAYSIZE(key), L"Alt + ");
    if (modifiers & MOD_SHIFT) StringCchCatW(key, ARRAYSIZE(key), L"Shift + ");
    if (modifiers & MOD_WIN) StringCchCatW(key, ARRAYSIZE(key), L"Win + ");
    wchar_t name[32] = {}; const UINT scan = MapVirtualKeyW(shortcut, MAPVK_VK_TO_VSC);
    if (shortcut == VK_SPACE) StringCchCopyW(name, ARRAYSIZE(name), L"空格");
    else if (!GetKeyNameTextW(scan << 16, name, ARRAYSIZE(name))) StringCchPrintfW(name, ARRAYSIZE(name), L"%u", shortcut);
    StringCchCatW(key, ARRAYSIZE(key), name); StringCchPrintfW(label, ARRAYSIZE(label), L"开始截图\t%s", key);
    AppendMenuW(menu, MF_STRING, Capture, label); AppendMenuW(menu, MF_STRING, Home, L"打开工作台");
    AppendMenuW(menu, MF_STRING, Settings, L"偏好设置"); AppendMenuW(menu, MF_STRING, Folder, L"打开截图文件夹");
    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr); AppendMenuW(menu, MF_STRING, Quit, L"退出轻截");
    SetMenuDefaultItem(menu, Capture, FALSE);
    POINT point; GetCursorPos(&point); SetForegroundWindow(hostWindow);
    const UINT command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, point.x, point.y, 0, hostWindow, nullptr);
    DestroyMenu(menu); PostMessageW(hostWindow, WM_NULL, 0, 0);
    if (command == Quit) DestroyWindow(hostWindow); else if (command) LaunchEditor(command);
}

static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wp, LPARAM lp) {
    if (message == commandMessage) {
        if (wp == 1) return ChangeHotkey((static_cast<UINT>(lp) >> 16) & 15, static_cast<UINT>(lp) & 0xFFFF) ? 1 : 0;
        if (wp == 2) return GetPropW(window, L"HotkeyReady") ? (modifiers << 16) | shortcut : 0;
        if (wp == 3) { LaunchEditor(static_cast<UINT>(lp)); return 1; }
        if (wp == 4) { DestroyWindow(window); return 1; }
    }
    if (message == taskbarCreated) { AddTray(); return 0; }
    switch (message) {
    case WM_HOTKEY: LaunchEditor(Capture); return 0;
    case TrayMessage:
        if (LOWORD(lp) == WM_CONTEXTMENU || LOWORD(lp) == WM_RBUTTONUP) Menu();
        else if (LOWORD(lp) == NIN_SELECT || LOWORD(lp) == NIN_KEYSELECT || LOWORD(lp) == WM_LBUTTONDBLCLK) LaunchEditor(Home);
        return 0;
    case WM_COPYDATA: {
        const auto* data = reinterpret_cast<COPYDATASTRUCT*>(lp);
        if (data && data->dwData == 2 && data->lpData && data->cbData >= sizeof(wchar_t) && data->cbData <= 2048 && data->cbData % sizeof(wchar_t) == 0) {
            wchar_t text[1024] = {}; const size_t count = min(static_cast<size_t>(data->cbData / sizeof(wchar_t)), ARRAYSIZE(text) - 1);
            CopyMemory(text, data->lpData, count * sizeof(wchar_t)); text[count] = 0; Balloon(text); return TRUE;
        }
        return FALSE;
    }
    case WM_CLOSE: DestroyWindow(window); return 0;
    case WM_DESTROY:
        if (HWND editor = EditorWindow()) PostMessageW(editor, editorMessage, Quit, 0);
        if (editorProcess) { CloseHandle(editorProcess); editorProcess = nullptr; }
        tray.uFlags = 0; NotifyShell(NIM_DELETE); RemovePropW(window, L"HotkeyReady");
        PostQuitMessage(0); return 0;
    default: return DefWindowProcW(window, message, wp, lp);
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR arguments, int) {
    // The resident process has no text input; do not create input-method contexts for its hidden window.
    ImmDisableIME(static_cast<DWORD>(-1));
    // Let Windows reclaim this usually-idle process's cold pages before foreground apps.
    // The editor keeps normal memory/CPU priority for responsive capture.
    MEMORY_PRIORITY_INFORMATION memoryPriority = { MEMORY_PRIORITY_LOW };
    SetProcessInformation(GetCurrentProcess(), ProcessMemoryPriority, &memoryPriority, sizeof(memoryPriority));
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    commandMessage = RegisterWindowMessageW(L"QingSnap.Host.Command.v1");
    editorMessage = RegisterWindowMessageW(L"QingSnap.Desktop.Show.v1");
    taskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");
    const bool exiting = wcsstr(arguments, L"--exit") != nullptr;
    const bool silent = wcsstr(arguments, L"--startup") != nullptr;
    HANDLE mutex = CreateMutexW(nullptr, TRUE, L"Local\\QingSnap.NativeHost.v1");
    if (!mutex) return 1;
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        if (HWND previous = FindWindowW(WindowClass, nullptr)) {
            if (exiting) PostMessageW(previous, commandMessage, 4, 0);
            else if (!silent) PostMessageW(previous, commandMessage, 3, Home);
        }
        CloseHandle(mutex); return 0;
    }
    if (exiting) { CloseHandle(mutex); return 0; }
    GetModuleFileNameW(nullptr, editorPath, ARRAYSIZE(editorPath));
    wchar_t* slash = wcsrchr(editorPath, L'\\');
    if (!slash) { CloseHandle(mutex); return 1; }
    *(slash + 1) = 0; StringCchCatW(editorPath, ARRAYSIZE(editorPath), L"QingSnap.Editor.exe");
    wchar_t directory[MAX_PATH] = {};
    const DWORD directoryLength = GetEnvironmentVariableW(L"LOCALAPPDATA", directory, ARRAYSIZE(directory));
    if (!directoryLength || directoryLength >= ARRAYSIZE(directory) - 20) { CloseHandle(mutex); return 1; }
    StringCchCatW(directory, ARRAYSIZE(directory), L"\\QingSnap"); CreateDirectoryW(directory, nullptr);
    StringCchPrintfW(configuration, ARRAYSIZE(configuration), L"%s\\host.ini", directory);
    const UINT mods = GetPrivateProfileIntW(L"Hotkey", L"Modifiers", MOD_CONTROL, configuration);
    const UINT key = GetPrivateProfileIntW(L"Hotkey", L"Key", VK_SPACE, configuration);
    WNDCLASSW cls = {}; cls.lpfnWndProc = WindowProc; cls.hInstance = instance; cls.lpszClassName = WindowClass;
    RegisterClassW(&cls); hostWindow = CreateWindowExW(0, WindowClass, L"轻截 · 托盘待命", WS_OVERLAPPED, 0, 0, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!hostWindow) { CloseHandle(mutex); return 1; }
    AddTray();
    if (!ChangeHotkey(mods, key)) {
        if (ChangeHotkey(MOD_CONTROL | MOD_SHIFT, 'A')) Balloon(L"原快捷键被其他应用占用，已改用 Ctrl + Shift + A。可在偏好设置中更改。");
        else Balloon(L"快捷键被占用。请从托盘打开偏好设置，选择其他组合键。");
    }
    if (!silent) LaunchEditor(Home);
    MSG message = {};
    bool running = true;
    while (running) {
        // Wait on process exit and input together. No polling, timer or extra worker thread.
        const DWORD count = editorProcess ? 1 : 0;
        const DWORD result = MsgWaitForMultipleObjectsEx(count, count ? &editorProcess : nullptr, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
        if (result == WAIT_FAILED) break;
        if (count && result == WAIT_OBJECT_0) { CloseHandle(editorProcess); editorProcess = nullptr; }
        while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
            if (message.message == WM_QUIT) { running = false; break; }
            TranslateMessage(&message); DispatchMessageW(&message);
        }
    }
    CloseHandle(mutex); return 0;
}
