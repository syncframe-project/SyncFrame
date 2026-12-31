#include "Win32GlassHelper.hpp"
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <dwmapi.h>
#include <psapi.h>
#include <commdlg.h>
#include <uxtheme.h>
#endif

namespace syncframe::core {

void Win32GlassHelper::applyNativeWindowStyle(QWindow* window, bool enableAcrylic) {
    if (!window) return;
#ifdef _WIN32
    HWND hwnd = reinterpret_cast<HWND>(window->winId());
    if (!hwnd) return;

    // 1. Dark immersive titlebar/backdrop mode
    BOOL darkMode = TRUE;
    DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, &darkMode, sizeof(darkMode));

    // 2. Native Windows 11 rounded corners (DWMWCP_ROUND = 2)
    DWORD cornerPref = 2;
    DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, &cornerPref, sizeof(cornerPref));

    // 3. Extend DWM glass sheet across entire client area so Win11 Acrylic composites behind transparent QML!
    MARGINS margins = {-1, -1, -1, -1};
    DwmExtendFrameIntoClientArea(hwnd, &margins);

    // 4. Native Windows 11 System Backdrop: DWMSBT_TRANSIENTWINDOW (3 = Acrylic) vs DWMSBT_NONE (1)
    DWORD backdropType = enableAcrylic ? 3u : 1u;
    DwmSetWindowAttribute(hwnd, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, &backdropType, sizeof(backdropType));
#else
    Q_UNUSED(window);
    Q_UNUSED(enableAcrylic);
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
