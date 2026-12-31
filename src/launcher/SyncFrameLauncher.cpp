#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif

#include <windows.h>
#include <string>

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR cmdLine, int showCmd) {
    wchar_t exePath[MAX_PATH * 4] = {};
    DWORD len = GetModuleFileNameW(nullptr, exePath, static_cast<DWORD>(sizeof(exePath) / sizeof(wchar_t)));
    if (len == 0) {
        MessageBoxW(nullptr, L"Failed to resolve SyncFrame executable directory.", L"SyncFrame 2.0", MB_ICONERROR | MB_OK);
        return 1;
    }

    std::wstring baseDir(exePath, len);
    size_t slash = baseDir.find_last_of(L"\\/");
    if (slash != std::wstring::npos) {
        baseDir = baseDir.substr(0, slash);
    }

    std::wstring runtimeDir = baseDir + L"\\runtime";
    std::wstring coreExe = runtimeDir + L"\\SyncFrameCore.exe";

    DWORD attrs = GetFileAttributesW(coreExe.c_str());
    if (attrs == INVALID_FILE_ATTRIBUTES) {
        std::wstring msg = L"Could not find SyncFrameCore.exe at:\n" + coreExe +
                           L"\n\nPlease extract the complete SyncFrame ZIP archive (including the runtime and assets folders).";
        MessageBoxW(nullptr, msg.c_str(), L"SyncFrame 2.0 — Missing Runtime", MB_ICONERROR | MB_OK);
        return 2;
    }

    std::wstring fullCmd = L"\"" + coreExe + L"\"";
    if (cmdLine && cmdLine[0] != L'\0') {
        fullCmd += L" ";
        fullCmd += cmdLine;
    }

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESHOWWINDOW;
    si.wShowWindow = static_cast<WORD>(showCmd);
    PROCESS_INFORMATION pi{};

    BOOL ok = CreateProcessW(
        coreExe.c_str(),
        fullCmd.data(),
        nullptr,
        nullptr,
        FALSE,
        0,
        nullptr,
        runtimeDir.c_str(),
        &si,
        &pi
    );

    if (!ok) {
        DWORD err = GetLastError();
        std::wstring msg = L"Failed to launch runtime\\SyncFrameCore.exe (Win32 error code: " + std::to_wstring(err) + L").";
        MessageBoxW(nullptr, msg.c_str(), L"SyncFrame 2.0 — Launch Error", MB_ICONERROR | MB_OK);
        return 3;
    }

    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return 0;
}
