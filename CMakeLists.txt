cmake_minimum_required(VERSION 3.22)
project(SyncFrame2 VERSION 2.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# Standalone Pure-C++20 Core Unit Tests (zero Qt GUI dependency!)
add_executable(SyncFramePhase0Tests
    src/core/MonetColorEngine.cpp
    src/core/SfwallLoader.cpp
    tests/test_phase0_core.cpp
)
target_include_directories(SyncFramePhase0Tests PRIVATE src)
enable_testing()
add_test(NAME Phase0CoreTests COMMAND SyncFramePhase0Tests "${CMAKE_SOURCE_DIR}/assets/wallpapers")

# Qt 6 (Qt Quick / QML + RHI + ShaderTools) Application
find_package(Qt6 6.5 REQUIRED COMPONENTS Core Gui Quick QuickControls2 ShaderTools)
qt_standard_project_setup(REQUIRES 6.5)

qt_add_executable(SyncFrame
    src/main.cpp
    src/core/MonetColorEngine.hpp
    src/core/MonetColorEngine.cpp
    src/core/SfwallLoader.hpp
    src/core/SfwallLoader.cpp
    src/core/WallpaperImageProvider.hpp
    src/core/WallpaperImageProvider.cpp
    src/core/Win32GlassHelper.hpp
    src/core/Win32GlassHelper.cpp
    src/core/AppState.hpp
    src/core/AppState.cpp
)

qt_add_qml_module(SyncFrame
    URI SyncFrame
    VERSION 2.0
    QML_FILES
        qml/Main.qml
        qml/LuminaTheme.qml
        qml/CrystalWallpaperCanvas.qml
        qml/LuminaSurface.qml
        qml/LuminaButton.qml
        qml/DynamicBar.qml
        qml/LauncherDeck.qml
        qml/WallpaperStudioSheet.qml
        qml/SettingsSheet.qml
)

qt_add_shaders(SyncFrame "syncframe_shaders"
    PREFIX "/shaders"
    BASE "shaders"
    FILES
        shaders/crystal_monet.frag
        shaders/liquid_glass.frag
)

set_target_properties(SyncFrame PROPERTIES
    WIN32_EXECUTABLE TRUE
    MACOSX_BUNDLE TRUE
)

target_link_libraries(SyncFrame PRIVATE
    Qt6::Core
    Qt6::Gui
    Qt6::Quick
    Qt6::QuickControls2
)

if(WIN32)
    target_link_libraries(SyncFrame PRIVATE dwmapi psapi comdlg32)
endif()

# Copy 4K .sfwall assets & icons right beside SyncFrame.exe after build
add_custom_command(TARGET SyncFrame POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_directory
        "${CMAKE_SOURCE_DIR}/assets"
        "$<TARGET_FILE_DIR:SyncFrame>/assets"
)
