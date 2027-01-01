cmake_minimum_required(VERSION 3.22)
project(SyncFrame2 VERSION 1.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# Pure-C++20 Unit Tests (Phase 0 + 1 + 2 + 3 + 4 = 67 tests)
add_executable(SyncFramePhase0Tests src/core/MonetColorEngine.cpp src/core/SfwallLoader.cpp tests/test_phase0_core.cpp)
target_include_directories(SyncFramePhase0Tests PRIVATE src)

add_executable(SyncFramePhase1Tests
    src/security/CryptoPrimitives.cpp src/security/PrivacyMasker.cpp
    src/transport/AdbPacket.cpp src/transport/MdnsPacket.cpp src/transport/Stp3Protocol.cpp
    src/transport/QrCodeEncoder.cpp src/transport/SessionFsm.cpp
    src/transport/DeviceProfiler.cpp src/transport/ConfigSyncManifest.cpp
    tests/test_phase1_transport.cpp
)
target_include_directories(SyncFramePhase1Tests PRIVATE src)

add_executable(SyncFramePhase2Tests src/daemon/DaemonProtocol.cpp tests/test_phase2_daemon.cpp)
target_include_directories(SyncFramePhase2Tests PRIVATE src)

add_executable(SyncFramePhase3Tests
    src/video/VideoStreamFraming.cpp
    src/input/MagicHomographySolver.cpp
    tests/test_phase3_video_magic.cpp
)
target_include_directories(SyncFramePhase3Tests PRIVATE src)

add_executable(SyncFramePhase4Tests src/sync/ContinuityEngines.cpp tests/test_phase4_continuity.cpp)
target_include_directories(SyncFramePhase4Tests PRIVATE src)

enable_testing()
add_test(NAME Phase0CoreTests COMMAND SyncFramePhase0Tests "${CMAKE_SOURCE_DIR}/assets/wallpapers")
add_test(NAME Phase1TransportTests COMMAND SyncFramePhase1Tests)
add_test(NAME Phase2DaemonTests COMMAND SyncFramePhase2Tests)
add_test(NAME Phase3VideoMagicTests COMMAND SyncFramePhase3Tests)
add_executable(SyncFramePhase5Tests src/dex/JalaliCalendar.cpp tests/test_phase5_dex.cpp)
target_include_directories(SyncFramePhase5Tests PRIVATE src)
add_test(NAME Phase4ContinuityTests COMMAND SyncFramePhase4Tests)
add_executable(SyncFramePhase6Tests src/audio/LrcParser.cpp tests/test_phase6_audio.cpp)
target_include_directories(SyncFramePhase6Tests PRIVATE src)
add_test(NAME Phase5DexTests COMMAND SyncFramePhase5Tests)
add_executable(SyncFramePhase7Tests src/security/CryptoPrimitives.cpp src/security/PrivacyMasker.cpp tests/test_phase7_release.cpp)
target_include_directories(SyncFramePhase7Tests PRIVATE src)
add_test(NAME Phase6AudioTests COMMAND SyncFramePhase6Tests)
add_executable(SyncFramePhase8Tests src/transport/ConfigSyncManifest.cpp tests/test_phase8_v100.cpp)
target_include_directories(SyncFramePhase8Tests PRIVATE src)
add_test(NAME Phase7ReleaseTests COMMAND SyncFramePhase7Tests)
add_test(NAME Phase8V100Tests COMMAND SyncFramePhase8Tests)

if(WIN32)
    add_executable(SyncFrame WIN32 src/launcher/SyncFrameLauncher.cpp assets/app.rc)
    if(MSVC)
        set_property(TARGET SyncFrame PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
    endif()
endif()

find_package(Qt6 6.5 REQUIRED COMPONENTS Core Gui Network Quick QuickControls2 ShaderTools)
find_package(OpenSSL REQUIRED)
qt_standard_project_setup(REQUIRES 6.5)

set(FFMPEG_ROOT "" CACHE PATH "Path to FFmpeg shared SDK root")
find_path(FFMPEG_INCLUDE_DIR libavcodec/avcodec.h HINTS "${FFMPEG_ROOT}/include")
find_library(AVCODEC_LIB  NAMES avcodec  HINTS "${FFMPEG_ROOT}/lib")
find_library(AVUTIL_LIB   NAMES avutil   HINTS "${FFMPEG_ROOT}/lib")
find_library(AVFORMAT_LIB   NAMES avformat   HINTS "${FFMPEG_ROOT}/lib")
find_library(SWSCALE_LIB    NAMES swscale    HINTS "${FFMPEG_ROOT}/lib")
find_library(SWRESAMPLE_LIB NAMES swresample HINTS "${FFMPEG_ROOT}/lib")

set(SYNCFRAME_QML_FILES
    qml/Main.qml
    qml/OnboardingSheet.qml
    qml/AcrylicShell.qml
    qml/SettingsWindow.qml
    qml/MagicMouseWindow.qml
    qml/MirrorWindow.qml
    qml/SyncHubWindow.qml
    qml/FileExplorerWindow.qml
    qml/WebcamWindow.qml
    qml/DexWindow.qml
    qml/DexSettingsSheet.qml
    qml/DexNeonClockWidget.qml
    qml/DexWidgetsLayer.qml
    qml/DexAppDrawerSheet.qml
    qml/DexWidgetGallerySheet.qml
    qml/DexQuickSettingsSheet.qml
    qml/DexNotificationsSheet.qml
    qml/DexCalendarSheet.qml
    qml/DexAppWindow.qml
    qml/DexDynamicHubSheet.qml
    qml/AudioStudioWindow.qml
    qml/WindowResizeEdges.qml
    qml/LuminaTheme.qml
    qml/LuminaMotion.qml
    qml/CrystalWallpaperCanvas.qml
    qml/LuminaSurface.qml
    qml/LuminaIcon.qml
    qml/LuminaToolTip.qml
    qml/LuminaToastBanner.qml
    qml/LuminaButton.qml
    qml/LuminaCardButton.qml
    qml/LuminaSlider.qml
    qml/SlidingPillToggle.qml
    qml/StaggeredReveal.qml
    qml/LuminaMorphSheet.qml
    qml/DynamicBar.qml
    qml/WallpaperStudioSheet.qml
)
foreach(qml_file ${SYNCFRAME_QML_FILES})
    get_filename_component(qml_name "${qml_file}" NAME)
    set_source_files_properties("${qml_file}" PROPERTIES QT_RESOURCE_ALIAS "${qml_name}")
endforeach()

set(CORE_SOURCES
    src/main.cpp
    src/core/MonetColorEngine.hpp src/core/MonetColorEngine.cpp
    src/core/SfwallLoader.hpp src/core/SfwallLoader.cpp
    src/core/WallpaperImageProvider.hpp src/core/WallpaperImageProvider.cpp
    src/core/Win32GlassHelper.hpp src/core/Win32GlassHelper.cpp
    src/core/AppState.hpp src/core/AppState.cpp
    src/security/CryptoPrimitives.hpp src/security/CryptoPrimitives.cpp
    src/security/PrivacyMasker.hpp src/security/PrivacyMasker.cpp
    src/security/SecureChannel.hpp src/security/SecureChannel.cpp
    src/daemon/DaemonProtocol.hpp src/daemon/DaemonProtocol.cpp
    src/input/MagicHomographySolver.hpp src/input/MagicHomographySolver.cpp
    src/input/MagicInputInjector.hpp src/input/MagicInputInjector.cpp
    src/video/VideoStreamFraming.hpp src/video/VideoStreamFraming.cpp
    src/video/VideoDecoder.hpp src/video/VideoDecoder.cpp
    src/video/MirrorVideoItem.hpp src/video/MirrorVideoItem.cpp
    src/video/Mp4VideoRecorder.hpp src/video/Mp4VideoRecorder.cpp
    src/video/MirrorController.hpp src/video/MirrorController.cpp
    src/video/WebcamController.hpp src/video/WebcamController.cpp
    src/sync/ContinuityEngines.hpp src/sync/ContinuityEngines.cpp
    src/sync/Win32VirtualDrag.hpp src/sync/Win32VirtualDrag.cpp
    src/sync/SyncHubController.hpp src/sync/SyncHubController.cpp
    src/dex/JalaliCalendar.hpp src/dex/JalaliCalendar.cpp
    src/dex/WidgetPluginService.hpp src/dex/WidgetPluginService.cpp
    src/dex/DexController.hpp src/dex/DexController.cpp
    src/audio/LrcParser.hpp src/audio/LrcParser.cpp
    src/audio/ProgressiveAudioBuffer.hpp
    src/audio/GlobalMediaHotkeys.hpp src/audio/GlobalMediaHotkeys.cpp
    src/audio/WasapiAudioEngine.hpp src/audio/WasapiAudioEngine.cpp
    src/audio/AudioStudioController.hpp src/audio/AudioStudioController.cpp
    src/system/ReleaseServices.hpp src/system/ReleaseServices.cpp
    src/transport/AdbPacket.hpp src/transport/AdbPacket.cpp
    src/transport/AdbCrypto.hpp src/transport/AdbCrypto.cpp
    src/transport/AdbTransport.hpp src/transport/AdbTransport.cpp
    src/transport/CompanionClient.hpp src/transport/CompanionClient.cpp
    src/transport/MdnsPacket.hpp src/transport/MdnsPacket.cpp
    src/transport/MdnsDiscovery.hpp src/transport/MdnsDiscovery.cpp
    src/transport/Stp3Protocol.hpp src/transport/Stp3Protocol.cpp
    src/transport/QrCodeEncoder.hpp src/transport/QrCodeEncoder.cpp
    src/transport/SessionFsm.hpp src/transport/SessionFsm.cpp
    src/transport/DeviceProfiler.hpp src/transport/DeviceProfiler.cpp
    src/transport/ConfigSyncManifest.hpp src/transport/ConfigSyncManifest.cpp
    src/transport/ConnectivityController.hpp src/transport/ConnectivityController.cpp
)
if(WIN32)
    list(APPEND CORE_SOURCES assets/app.rc)
endif()

qt_add_executable(SyncFrameCore ${CORE_SOURCES})
qt_add_qml_module(SyncFrameCore URI SyncFrame VERSION 2.0 QML_FILES ${SYNCFRAME_QML_FILES})
qt_add_resources(SyncFrameCore "syncframe_icons"
    PREFIX "/icons"
    BASE "assets/icons"
    FILES
        assets/icons/logo.png
)

qt_add_shaders(SyncFrameCore "syncframe_shaders" PREFIX "/shaders" BASE "shaders"
    FILES
        shaders/crystal_monet.frag
        shaders/liquid_glass.frag
        shaders/lumina_pill.frag
        shaders/backdrop_blur.frag
        shaders/frosty_shell.frag
)

set_target_properties(SyncFrameCore PROPERTIES WIN32_EXECUTABLE TRUE MACOSX_BUNDLE TRUE)
target_compile_definitions(SyncFrameCore PRIVATE SYNCFRAME_HAS_OPENSSL=1)
target_link_libraries(SyncFrameCore PRIVATE Qt6::Core Qt6::Gui Qt6::Network Qt6::Quick Qt6::QuickControls2 OpenSSL::SSL OpenSSL::Crypto)

if(FFMPEG_INCLUDE_DIR AND AVCODEC_LIB AND AVFORMAT_LIB AND AVUTIL_LIB AND SWSCALE_LIB AND SWRESAMPLE_LIB)
    message(STATUS "SyncFrame 2.0: Linking FFmpeg LGPL SDK (Video + Direct WASAPI Audio) from ${FFMPEG_INCLUDE_DIR}")
    target_compile_definitions(SyncFrameCore PRIVATE SYNCFRAME_HAS_FFMPEG=1)
    target_include_directories(SyncFrameCore PRIVATE "${FFMPEG_INCLUDE_DIR}")
    target_link_libraries(SyncFrameCore PRIVATE "${AVCODEC_LIB}" "${AVFORMAT_LIB}" "${AVUTIL_LIB}" "${SWSCALE_LIB}" "${SWRESAMPLE_LIB}")
else()
    message(FATAL_ERROR "FFmpeg SDK (avcodec, avformat, avutil, swscale, swresample) is required! Pass -DFFMPEG_ROOT=...")
endif()

if(WIN32)
    target_link_libraries(SyncFrameCore PRIVATE dwmapi psapi comdlg32 comctl32 ole32 shlwapi ws2_32 setupapi winusb)
endif()
