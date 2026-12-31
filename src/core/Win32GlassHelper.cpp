#include "Win32GlassHelper.hpp"
#include <algorithm>
#include <cmath>
#include <cstring>
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <dwmapi.h>
#include <psapi.h>
#include <commdlg.h>
#include <shellapi.h>
#endif

namespace syncframe::core {

#ifdef _WIN32
namespace {
struct AccentPolicy {
    int accentState;
    int accentFlags;
    int gradientColor;
    int animationId;
};
struct WindowCompositionAttributeData {
    int attribute;
    void* data;
    size_t sizeOfData;
};
using SetWcaFn = BOOL(WINAPI*)(HWND, WindowCompositionAttributeData*);

HWND gNotifyHwnd = nullptr;
bool gTrayAdded = false;
constexpr UINT kTrayIconId = 2026;

void applyWin11Accent(HWND hwnd, bool enableGlass, double blurLevel) {
    HMODULE hUser = GetModuleHandleW(L"user32.dll");
    if (!hUser) return;
    auto setWca = reinterpret_cast<SetWcaFn>(GetProcAddress(hUser, "SetWindowCompositionAttribute"));
    if (!setWca) return;

    DWORD autoBackdrop = 0;
    DwmSetWindowAttribute(hwnd, 38, &autoBackdrop, sizeof(autoBackdrop));

    AccentPolicy acc{};
    if (!enableGlass) {
        // Material 3 Expressive: 100% Opaque — disable Acrylic completely!
        acc.accentState = 0; // ACCENT_DISABLED
        acc.accentFlags = 0;
        acc.gradientColor = 0;
    } else {
        double bl = std::clamp(blurLevel, 0.0, 1.0);
        // Authentic Windows 11 Frosted Glass (matching Win11 Taskbar / Start Menu):
        // Subtle luminous dark tint (alpha 22..108) so desktop wallpaper colors glow vividly through blur!
        int alpha = std::clamp(static_cast<int>(std::lround(22.0 + bl * 86.0)), 18, 114);
        int r = 12, g = 16, b = 26;
        int abgr = (alpha << 24) | (b << 16) | (g << 8) | r;
        acc.accentState = (bl <= 0.03) ? 2 /* ACCENT_ENABLE_TRANSPARENTGRADIENT */ : 4 /* ACCENT_ENABLE_ACRYLICBLURBEHIND */;
        acc.accentFlags = 2;
        acc.gradientColor = abgr;
    }

    WindowCompositionAttributeData data{19 /* WCA_ACCENT_POLICY */, &acc, sizeof(acc)};
    setWca(hwnd, &data);
}
} // namespace
#endif

void Win32GlassHelper::applyNativeWindowStyle(QWindow* window, bool enableGlass, double blurLevel) {
    if (!window) return;
#ifdef _WIN32
    HWND hwnd = reinterpret_cast<HWND>(window->winId());
    if (!hwnd) return;

    BOOL darkMode = TRUE;
    DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, &darkMode, sizeof(darkMode));

    DWORD cornerPref = 2; // DWMWCP_ROUND
    DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, &cornerPref, sizeof(cornerPref));

    MARGINS margins = {-1, -1, -1, -1};
    DwmExtendFrameIntoClientArea(hwnd, &margins);

    ChangeWindowMessageFilterEx(hwnd, 0x0233 /* WM_DROPFILES */, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x004A /* WM_COPYDATA */, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x0049 /* WM_COPYGLOBALDATA */, MSGFLT_ALLOW, nullptr);

    applyWin11Accent(hwnd, enableGlass, blurLevel);
#else
    Q_UNUSED(window); Q_UNUSED(enableGlass); Q_UNUSED(blurLevel);
#endif
}

void Win32GlassHelper::showWindowsNotification(QWindow* anchorWindow, const QString& title, const QString& body) {
#ifdef _WIN32
    HWND hwnd = anchorWindow ? reinterpret_cast<HWND>(anchorWindow->winId()) : gNotifyHwnd;
    if (!hwnd) return;
    gNotifyHwnd = hwnd;

    NOTIFYICONDATAW nid{};
    nid.cbSize = sizeof(nid);
    nid.hWnd = hwnd;
    nid.uID = kTrayIconId;

    if (!gTrayAdded) {
        nid.uFlags = NIF_ICON | NIF_TIP;
        nid.hIcon = LoadIconW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1));
        if (!nid.hIcon) nid.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        wcsncpy_s(nid.szTip, L"SyncFrame 2.0", _TRUNCATE);
        Shell_NotifyIconW(NIM_ADD, &nid);
        gTrayAdded = true;
    }

    nid.uFlags = NIF_INFO;
    nid.dwInfoFlags = NIIF_INFO | NIIF_NOSOUND;
    std::wstring wTitle = title.toStdWString();
    std::wstring wBody = body.toStdWString();
    wcsncpy_s(nid.szInfoTitle, wTitle.c_str(), _TRUNCATE);
    wcsncpy_s(nid.szInfo, wBody.c_str(), _TRUNCATE);
    Shell_NotifyIconW(NIM_MODIFY, &nid);
#else
    Q_UNUSED(anchorWindow); Q_UNUSED(title); Q_UNUSED(body);
#endif
}

void Win32GlassHelper::cleanupTrayNotification() {
#ifdef _WIN32
    if (gTrayAdded && gNotifyHwnd) {
        NOTIFYICONDATAW nid{};
        nid.cbSize = sizeof(nid);
        nid.hWnd = gNotifyHwnd;
        nid.uID = kTrayIconId;
        Shell_NotifyIconW(NIM_DELETE, &nid);
        gTrayAdded = false;
    }
#endif
}

double Win32GlassHelper::queryProcessRamMb() {
#ifdef _WIN32
    PROCESS_MEMORY_COUNTERS_EX pmc{};
    pmc.cb = sizeof(pmc);
    if (GetProcessMemoryInfo(GetCurrentProcess(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&pmc), sizeof(pmc))) {
        return static_cast<double>(pmc.WorkingSetSize) / (1024.0 * 1024.0);
    }
#endif
    return 0.0;
}

QString Win32GlassHelper::openWallpaperFileDialog(QWindow* parentWindow) {
#ifdef _WIN32
    wchar_t fileBuf[4096] = {};
    OPENFILENAMEW ofn{};
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = parentWindow ? reinterpret_cast<HWND>(parentWindow->winId()) : nullptr;
    ofn.lpstrFilter = L"SyncFrame Crystal & Images (*.sfwall;*.png;*.jpg;*.jpeg;*.webp)\0*.sfwall;*.png;*.jpg;*.jpeg;*.webp\0All Files (*.*)\0*.*\0";
    ofn.lpstrFile = fileBuf;
    ofn.nMaxFile = static_cast<DWORD>(sizeof(fileBuf) / sizeof(wchar_t));
    ofn.Flags = OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR;
    if (GetOpenFileNameW(&ofn)) return QString::fromWCharArray(fileBuf);
#else
    Q_UNUSED(parentWindow);
#endif
    return QString();
}

QString Win32GlassHelper::openAnyFileDialog(QWindow* parentWindow) {
#ifdef _WIN32
    wchar_t fileBuf[4096] = {};
    OPENFILENAMEW ofn{};
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = parentWindow ? reinterpret_cast<HWND>(parentWindow->winId()) : nullptr;
    ofn.lpstrFilter = L"All Files (*.*)\0*.*\0Images & Media (*.png;*.jpg;*.mp4;*.flac;*.mp3;*.pdf)\0*.png;*.jpg;*.mp4;*.flac;*.mp3;*.pdf\0";
    ofn.lpstrFile = fileBuf;
    ofn.nMaxFile = static_cast<DWORD>(sizeof(fileBuf) / sizeof(wchar_t));
    ofn.Flags = OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR;
    if (GetOpenFileNameW(&ofn)) return QString::fromWCharArray(fileBuf);
#else
    Q_UNUSED(parentWindow);
#endif
    return QString();
}

} // namespace syncframe::core
