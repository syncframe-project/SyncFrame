cmake_minimum_required(VERSION 3.22)
project(SyncFrame2 VERSION 2.0.2 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# Pure-C++20 Unit Tests (Phase 0 + Phase 1 + Phase 2 = 48 tests!)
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

add_executable(SyncFramePhase2Tests
    src/daemon/DaemonProtocol.cpp
    tests/test_phase2_daemon.cpp
)
target_include_directories(SyncFramePhase2Tests PRIVATE src)

enable_testing()
add_test(NAME Phase0CoreTests COMMAND SyncFramePhase0Tests "${CMAKE_SOURCE_DIR}/assets/wallpapers")
add_test(NAME Phase1TransportTests COMMAND SyncFramePhase1Tests)
add_test(NAME Phase2DaemonTests COMMAND SyncFramePhase2Tests)

if(WIN32)
    add_executable(SyncFrame WIN32 src/launcher/SyncFrameLauncher.cpp assets/app.rc)
    if(MSVC)
        set_property(TARGET SyncFrame PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
    endif()
endif()

find_package(Qt6 6.5 REQUIRED COMPONENTS Core Gui Network Quick QuickControls2 ShaderTools)
find_package(OpenSSL REQUIRED)
qt_standard_project_setup(REQUIRES 6.5)

set(SYNCFRAME_QML_FILES
    qml/Main.qml qml/LauncherHomeView.qml qml/LuminaTheme.qml qml/LuminaMotion.qml qml/CrystalWallpaperCanvas.qml
    qml/LuminaSurface.qml qml/LuminaButton.qml qml/SlidingPillToggle.qml qml/StaggeredReveal.qml
    qml/LuminaMorphSheet.qml qml/DynamicBar.qml qml/LauncherDeck.qml
    qml/ConnectionHubSheet.qml qml/WallpaperStudioSheet.qml qml/SettingsSheet.qml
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
    src/transport/AdbPacket.hpp src/transport/AdbPacket.cpp
    src/transport/AdbCrypto.hpp src/transport/AdbCrypto.cpp
    src/transport/AdbTransport.hpp src/transport/AdbTransport.cpp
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
qt_add_shaders(SyncFrameCore "syncframe_shaders" PREFIX "/shaders" BASE "shaders"
    FILES shaders/crystal_monet.frag shaders/liquid_glass.frag shaders/lumina_pill.frag shaders/backdrop_blur.frag)

set_target_properties(SyncFrameCore PROPERTIES WIN32_EXECUTABLE TRUE MACOSX_BUNDLE TRUE)
target_compile_definitions(SyncFrameCore PRIVATE SYNCFRAME_HAS_OPENSSL=1)
target_link_libraries(SyncFrameCore PRIVATE Qt6::Core Qt6::Gui Qt6::Network Qt6::Quick Qt6::QuickControls2 OpenSSL::SSL OpenSSL::Crypto)
if(WIN32)
    target_link_libraries(SyncFrameCore PRIVATE dwmapi psapi comdlg32 ws2_32 setupapi winusb)
endif()
