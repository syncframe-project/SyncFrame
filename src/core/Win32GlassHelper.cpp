#include "Win32GlassHelper.hpp"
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

void Win32GlassHelper::applyNativeWindowStyle(QWindow* window) {
    if (!window) return;
#ifdef _WIN32
    HWND hwnd = reinterpret_cast<HWND>(window->winId());
    if (!hwnd) return;
    BOOL darkMode = TRUE;
    DwmSetWindowAttribute(hwnd, 20, &darkMode, sizeof(darkMode));
    DWORD cornerPref = 2;
    DwmSetWindowAttribute(hwnd, 33, &cornerPref, sizeof(cornerPref));
#else
    Q_UNUSED(window);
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
