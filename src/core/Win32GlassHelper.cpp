#include "Win32GlassHelper.hpp"
#include <algorithm>
#include <cmath>
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <dwmapi.h>
#include <psapi.h>
#include <commdlg.h>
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

void applyWin11Accent(HWND hwnd, bool enableGlass, double blurLevel) {
    HMODULE hUser = GetModuleHandleW(L"user32.dll");
    if (!hUser) return;
    auto setWca = reinterpret_cast<SetWcaFn>(GetProcAddress(hUser, "SetWindowCompositionAttribute"));
    if (!setWca) return;

    // Reset DWMWA_SYSTEMBACKDROP_TYPE to 0 (Auto) so DWM never conflicts with SetWindowCompositionAttribute
    DWORD autoBackdrop = 0;
    DwmSetWindowAttribute(hwnd, 38, &autoBackdrop, sizeof(autoBackdrop));

    AccentPolicy acc{};
    if (!enableGlass) {
        // Material 3 Expressive: 100% Opaque — disable ALL acrylic/blur behind window!
        acc.accentState = 0; // ACCENT_DISABLED
        acc.accentFlags = 0;
        acc.gradientColor = 0;
    } else {
        double bl = std::clamp(blurLevel, 0.0, 1.0);
        // EXACT SyncFrame v0.5.1 Acrylic Glass look: translucent deep obsidian with real Win11 Acrylic blur!
        // Alpha scales smoothly from crystal-clear (0x24) to deep frosted obsidian (0x9E) as blur slider increases
        int alpha = std::clamp(static_cast<int>(std::lround(34.0 + bl * 116.0)), 28, 165);
        int r = 10, g = 14, b = 24;
        int abgr = (alpha << 24) | (b << 16) | (g << 8) | r;
        acc.accentState = (bl <= 0.03) ? 2 /* ACCENT_ENABLE_TRANSPARENTGRADIENT */ : 4 /* ACCENT_ENABLE_ACRYLICBLURBEHIND */;
        acc.accentFlags = 2; // Draw all borders cleanly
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

    // Allow Windows Explorer Drag & Drop across UIPI boundaries!
    ChangeWindowMessageFilterEx(hwnd, 0x0233 /* WM_DROPFILES */, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x004A /* WM_COPYDATA */, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x0049 /* WM_COPYGLOBALDATA */, MSGFLT_ALLOW, nullptr);

    applyWin11Accent(hwnd, enableGlass, blurLevel);
#else
    Q_UNUSED(window); Q_UNUSED(enableGlass); Q_UNUSED(blurLevel);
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
