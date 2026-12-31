#pragma once
#include <QString>
#include <QWindow>

namespace syncframe::core {
class Win32GlassHelper {
public:
    static void applyNativeWindowStyle(QWindow* window, bool enableGlass = true, double blurLevel = 0.55);
    static void showWindowsNotification(QWindow* anchorWindow, const QString& title, const QString& body);
    static void cleanupTrayNotification();
    static double queryProcessRamMb();
    static QString openWallpaperFileDialog(QWindow* parentWindow = nullptr);
    static QString openAnyFileDialog(QWindow* parentWindow = nullptr);
};
} // namespace syncframe::core
