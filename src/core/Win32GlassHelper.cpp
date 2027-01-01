#include "Win32GlassHelper.hpp"
#include <QDesktopServices>
#include <QUrl>
#include <algorithm>
#include <cmath>
#include <cstring>
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <windowsx.h>
#include <dwmapi.h>
#include <psapi.h>
#include <commdlg.h>
#include <shellapi.h>
#include <commctrl.h>
#endif

namespace syncframe::core {

#ifdef _WIN32
namespace {
struct AccentPolicy { int accentState; int accentFlags; int gradientColor; int animationId; };
struct WindowCompositionAttributeData { int attribute; void* data; size_t sizeOfData; };
using SetWcaFn = BOOL(WINAPI*)(HWND, WindowCompositionAttributeData*);

HWND gNotifyHwnd = nullptr;
bool gTrayAdded = false;
constexpr UINT kTrayIconId = 2026;
constexpr UINT_PTR kGlassSubclassId = 0x53463201;

void applyColorlessCrystalAcrylic(HWND hwnd, bool enableGlass, double blurLevel) {
    HMODULE hUser = GetModuleHandleW(L"user32.dll");
    if (!hUser) return;
    auto setWca = reinterpret_cast<SetWcaFn>(GetProcAddress(hUser, "SetWindowCompositionAttribute"));
    if (!setWca) return;

    DWORD noneBackdrop = 0;
    DwmSetWindowAttribute(hwnd, 38, &noneBackdrop, sizeof(noneBackdrop));

    AccentPolicy acc{};
    if (!enableGlass) {
        acc.accentState = 0; // ACCENT_DISABLED -> 100% opaque Material 3 Expressive
    } else {
        double bl = std::clamp(blurLevel, 0.0, 1.0);
        // 0x01000000 = Windows 11 PURE COLORLESS CLEAR ACRYLIC (alpha=1, RGB=0,0,0 -> ZERO gray veil, ZERO black veil!)
        // When slider is 0%, falls back to pure transparent glass without blur.
        acc.accentState = (bl <= 0.03) ? 2 /* TRANSPARENTGRADIENT */ : 4 /* ACCENT_ENABLE_ACRYLICBLURBEHIND */;
        acc.accentFlags = 2;
        acc.gradientColor = (bl <= 0.03) ? 0x01000000 : 0x01000000;
    }
    WindowCompositionAttributeData data{19, &acc, sizeof(acc)};
    setWca(hwnd, &data);
}

LRESULT CALLBACK GlassResizeSubclassProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam,
                                         UINT_PTR uIdSubclass, DWORD_PTR dwRefData) {
    const bool resizable = (dwRefData != 0);
    if (msg == WM_ERASEBKGND) return 1;
    if (msg == WM_NCHITTEST && resizable && !IsZoomed(hwnd)) {
        POINT pt{ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) };
        RECT rc{};
        GetWindowRect(hwnd, &rc);
        constexpr int kBorder = 8;
        bool left   = (pt.x >= rc.left && pt.x < rc.left + kBorder);
        bool right  = (pt.x <= rc.right && pt.x > rc.right - kBorder);
        bool top    = (pt.y >= rc.top && pt.y < rc.top + kBorder);
        bool bottom = (pt.y <= rc.bottom && pt.y > rc.bottom - kBorder);
        if (top && left)     return HTTOPLEFT;
        if (top && right)    return HTTOPRIGHT;
        if (bottom && left)  return HTBOTTOMLEFT;
        if (bottom && right) return HTBOTTOMRIGHT;
        if (left)            return HTLEFT;
        if (right)           return HTRIGHT;
        if (top)             return HTTOP;
        if (bottom)          return HTBOTTOM;
    }
    if (msg == WM_NCDESTROY) RemoveWindowSubclass(hwnd, GlassResizeSubclassProc, uIdSubclass);
    return DefSubclassProc(hwnd, msg, wParam, lParam);
}
} // namespace
#endif

void Win32GlassHelper::applyNativeWindowStyle(QWindow* window, bool enableGlass, double blurLevel, bool resizable) {
    if (!window) return;
#ifdef _WIN32
    HWND hwnd = reinterpret_cast<HWND>(window->winId());
    if (!hwnd) return;

    // DO NOT mutate GWL_STYLE (avoids classic Win32 white caption artifact & keeps Qt Taskbar flags intact!)
    if (window->visibility() != QWindow::FullScreen) {
        SetWindowSubclass(hwnd, GlassResizeSubclassProc, kGlassSubclassId, resizable ? 1 : 0);
    }

    BOOL darkMode = TRUE;
    DwmSetWindowAttribute(hwnd, 20, &darkMode, sizeof(darkMode));
    DWORD cornerPref = (window->visibility() == QWindow::FullScreen) ? 1u : 2u; // DWMWCP_ROUND
    DwmSetWindowAttribute(hwnd, 33, &cornerPref, sizeof(cornerPref));
    MARGINS margins = {-1, -1, -1, -1};
    DwmExtendFrameIntoClientArea(hwnd, &margins);

    applyColorlessCrystalAcrylic(hwnd, enableGlass, blurLevel);

    ChangeWindowMessageFilterEx(hwnd, 0x0233, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x004A, MSGFLT_ALLOW, nullptr);
    ChangeWindowMessageFilterEx(hwnd, 0x0049, MSGFLT_ALLOW, nullptr);
#else
    Q_UNUSED(window); Q_UNUSED(enableGlass); Q_UNUSED(blurLevel); Q_UNUSED(resizable);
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

void Win32GlassHelper::openLocalFolder(const QString& folderPath) { QDesktopServices::openUrl(QUrl::fromLocalFile(folderPath)); }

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
