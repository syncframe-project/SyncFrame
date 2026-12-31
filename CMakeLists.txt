cmake_minimum_required(VERSION 3.22)
project(SyncFrame2 VERSION 2.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# 1. Pure-C++20 Core Unit Tests (zero Qt GUI dependency)
add_executable(SyncFramePhase0Tests
    src/core/MonetColorEngine.cpp
    src/core/SfwallLoader.cpp
    tests/test_phase0_core.cpp
)
target_include_directories(SyncFramePhase0Tests PRIVATE src)
enable_testing()
add_test(NAME Phase0CoreTests COMMAND SyncFramePhase0Tests "${CMAKE_SOURCE_DIR}/assets/wallpapers")

# 2. Clean Root Win32 Launcher (`SyncFrame.exe` — ~20KB, zero Qt DLL dependency, static CRT!)
if(WIN32)
    add_executable(SyncFrame WIN32
        src/launcher/SyncFrameLauncher.cpp
        assets/app.rc
    )
    if(MSVC)
        set_property(TARGET SyncFrame PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
    endif()
endif()

# 3. Real Qt 6 Application (`SyncFrameCore.exe` -> lives cleanly inside `runtime/`!)
find_package(Qt6 6.5 REQUIRED COMPONENTS Core Gui Quick QuickControls2 ShaderTools)
qt_standard_project_setup(REQUIRES 6.5)

set(SYNCFRAME_QML_FILES
    qml/Main.qml
    qml/LuminaTheme.qml
    qml/LuminaMotion.qml
    qml/CrystalWallpaperCanvas.qml
    qml/LuminaSurface.qml
    qml/LuminaButton.qml
    qml/SlidingPillToggle.qml
    qml/StaggeredReveal.qml
    qml/LuminaMorphSheet.qml
    qml/DynamicBar.qml
    qml/LauncherDeck.qml
    qml/WallpaperStudioSheet.qml
    qml/SettingsSheet.qml
)

# CRITICAL FIX: Strip `qml/` subdirectory via QT_RESOURCE_ALIAS so `loadFromModule("SyncFrame", "Main")`
# resolves every type cleanly at module root `:/qt/qml/SyncFrame/*.qml`!
foreach(qml_file ${SYNCFRAME_QML_FILES})
    get_filename_component(qml_name "${qml_file}" NAME)
    set_source_files_properties("${qml_file}" PROPERTIES QT_RESOURCE_ALIAS "${qml_name}")
endforeach()

set(CORE_SOURCES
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
if(WIN32)
    list(APPEND CORE_SOURCES assets/app.rc)
endif()

qt_add_executable(SyncFrameCore ${CORE_SOURCES})

qt_add_qml_module(SyncFrameCore
    URI SyncFrame
    VERSION 2.0
    QML_FILES ${SYNCFRAME_QML_FILES}
)

qt_add_shaders(SyncFrameCore "syncframe_shaders"
    PREFIX "/shaders"
    BASE "shaders"
    FILES
        shaders/crystal_monet.frag
        shaders/liquid_glass.frag
)

set_target_properties(SyncFrameCore PROPERTIES
    WIN32_EXECUTABLE TRUE
    MACOSX_BUNDLE TRUE
)

target_link_libraries(SyncFrameCore PRIVATE
    Qt6::Core
    Qt6::Gui
    Qt6::Quick
    Qt6::QuickControls2
)

if(WIN32)
    target_link_libraries(SyncFrameCore PRIVATE dwmapi psapi comdlg32)
endif()
