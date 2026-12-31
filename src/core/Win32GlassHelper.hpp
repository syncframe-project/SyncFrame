#pragma once

#include <QString>
#include <QWindow>

namespace syncframe::core {

class Win32GlassHelper {
public:
    // Applies native Windows 11 DWM dark frame & rounded corners to a frameless QWindow
    static void applyNativeWindowStyle(QWindow* window);

    // Returns real current process Working Set RAM usage in Megabytes
    static double queryProcessRamMb();

    // Opens a native Windows File Dialog for selecting .sfwall / PNG / JPG wallpapers
    static QString openWallpaperFileDialog(QWindow* parentWindow = nullptr);
};

} // namespace syncframe::core
