#include "core/AppState.hpp"
#include "core/WallpaperImageProvider.hpp"
#include "core/Win32GlassHelper.hpp"
#include "security/SecureChannel.hpp"
#include "transport/AdbCrypto.hpp"
#include "transport/ConnectivityController.hpp"
#include "video/MirrorController.hpp"
#include "video/MirrorVideoItem.hpp"
#include "video/VideoDecoder.hpp"
#include "video/WebcamController.hpp"
#include "sync/SyncHubController.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QFont>
#include <QGuiApplication>
#include <QIcon>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQmlError>
#include <QQuickStyle>
#include <QQuickWindow>
#include <QSGRendererInterface>
#include <QStandardPaths>
#include <QStringList>
#include <QSurfaceFormat>
#include <QTextStream>
#include <QTimer>
#include <QtQml>
#include <cstdio>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

static QString graphicsApiLabel(QSGRendererInterface::GraphicsApi api) {
    switch (api) {
        case QSGRendererInterface::Direct3D11: return QStringLiteral("Direct3D 11");
        case QSGRendererInterface::Direct3D12: return QStringLiteral("Direct3D 12");
        case QSGRendererInterface::Vulkan:     return QStringLiteral("Vulkan");
        case QSGRendererInterface::Metal:      return QStringLiteral("Metal");
        case QSGRendererInterface::OpenGL:     return QStringLiteral("OpenGL");
        default:                               return QStringLiteral("Software");
    }
}

static QString resolvePersistentDataDir(const QString& appDir) {
    QDir rootDir(appDir); rootDir.cdUp();
    if (QFileInfo::exists(rootDir.filePath(QStringLiteral("portable.flag")))) {
        QString p = rootDir.filePath(QStringLiteral("data")); QDir().mkpath(p); return p;
    }
    QString local = QStandardPaths::writableLocation(QStandardPaths::AppLocalDataLocation);
    if (local.isEmpty()) local = rootDir.filePath(QStringLiteral("data"));
    QDir().mkpath(local); return local;
}

static void reportFatalStartup(const QString& logPath, const QString& title, const QString& details, bool silent) {
    QFile f(logPath);
    if (f.open(QIODevice::WriteOnly | QIODevice::Text | QIODevice::Truncate)) {
        QTextStream ts(&f); ts << title << "\n" << details << "\n";
    }
    std::fprintf(stderr, "%s\n%s\n", title.toUtf8().constData(), details.toUtf8().constData());
#ifdef _WIN32
    if (!silent) MessageBoxW(nullptr, reinterpret_cast<const wchar_t*>(details.utf16()), reinterpret_cast<const wchar_t*>(title.utf16()), MB_ICONERROR | MB_OK);
#else
    Q_UNUSED(silent);
#endif
}

int main(int argc, char* argv[]) {
    bool smokeTest = false;
    for (int i = 1; i < argc; ++i) {
        if (QString::fromLocal8Bit(argv[i]) == QStringLiteral("--smoke-test")) smokeTest = true;
    }

    // CRITICAL FIX #1: Enable 8-bit Alpha Channel on Direct3D 11 Swapchain so Windows 11 Acrylic shows cleanly (ZERO opaque black layer!)
    QSurfaceFormat fmt = QSurfaceFormat::defaultFormat();
    fmt.setAlphaBufferSize(8);
    QSurfaceFormat::setDefaultFormat(fmt);

#ifdef _WIN32
    if (!smokeTest) QQuickWindow::setGraphicsApi(QSGRendererInterface::Direct3D11);
#endif
    QQuickStyle::setStyle(QStringLiteral("Basic"));

    QGuiApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("SyncFrame2"));
    app.setOrganizationName(QStringLiteral("SyncFrame"));
    app.setApplicationVersion(QStringLiteral("2.0.8"));

    // CRITICAL FIX #2: Prevent Qt from killing the process when Launcher hides while transitioning to DeX/Mirror/Webcam/Sync!
    app.setQuitOnLastWindowClosed(false);
    QObject::connect(&app, &QCoreApplication::aboutToQuit, []() {
        syncframe::core::Win32GlassHelper::cleanupTrayNotification();
    });

    QFont df(QStringLiteral("Segoe UI Variable Text"));
    df.setStyleHint(QFont::SansSerif);
    app.setFont(df);

    const QString appDir = QCoreApplication::applicationDirPath();
    const QString dataDir = resolvePersistentDataDir(appDir);
    const QString logPath = QDir(appDir).filePath(QStringLiteral("../syncframe_startup.log"));

    if (smokeTest) {
        std::string sr, ar, vr;
        if (!syncframe::security::SecureChannel::runSelfTest(sr)) { reportFatalStartup(logPath, QStringLiteral("E2E Fail"), QString::fromStdString(sr), true); return 3; }
        if (!syncframe::transport::AdbCrypto::runSelfTest(ar)) { reportFatalStartup(logPath, QStringLiteral("ADB Crypto Fail"), QString::fromStdString(ar), true); return 4; }
        if (!syncframe::video::VideoDecoder::runSelfTest(vr)) { reportFatalStartup(logPath, QStringLiteral("FFmpeg Video Fail"), QString::fromStdString(vr), true); return 7; }
        std::printf("[CORE-PASS] %s | %s | %s\n", sr.c_str(), ar.c_str(), vr.c_str());
    }

    qmlRegisterType<syncframe::video::MirrorVideoItem>("SyncFrame.Video", 2, 0, "MirrorVideoItem");

    QString ic = QDir(appDir).filePath(QStringLiteral("../assets/icons/SyncFrame.ico"));
    if (!QFileInfo::exists(ic)) ic = QDir(appDir).filePath(QStringLiteral("assets/icons/SyncFrame.ico"));
    QIcon appIcon(ic);
    if (!appIcon.isNull()) app.setWindowIcon(appIcon);

    QQmlApplicationEngine engine;
    QStringList warns;

    auto* imgProv = new syncframe::core::WallpaperImageProvider();
    engine.addImageProvider(QStringLiteral("sfwall"), imgProv);

    syncframe::core::AppState appState(imgProv, appDir, dataDir);
    syncframe::transport::ConnectivityController netState(imgProv, &appState, appDir, dataDir);
    syncframe::video::MirrorController mirrorState(&netState);
    syncframe::video::WebcamController webcamState(&netState, &mirrorState);
    syncframe::sync::SyncHubController syncState(&netState);

    QObject::connect(&engine, &QQmlApplicationEngine::warnings, &app, [&](const QList<QQmlError>& l) {
        for (const auto& e : l) {
            warns << e.toString();
            netState.logMessage(QStringLiteral("[QML] ") + e.toString());
        }
    });

    QObject::connect(&netState, &syncframe::transport::ConnectivityController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&mirrorState, &syncframe::video::MirrorController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&webcamState, &syncframe::video::WebcamController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&syncState, &syncframe::sync::SyncHubController::toastRequested, &appState, &syncframe::core::AppState::showToast);

    if (smokeTest) {
        QString jarPath = netState.resolveDaemonDexPath();
        if (jarPath.isEmpty()) { reportFatalStartup(logPath, QStringLiteral("Smoke Fail"), QStringLiteral("syncframe-daemon.jar missing"), true); return 5; }
        QFile dfCheck(jarPath);
        QByteArray magic = dfCheck.open(QIODevice::ReadOnly) ? dfCheck.read(4) : QByteArray();
        if (!(magic.startsWith("PK\x03\x04") || magic.startsWith("dex\n"))) {
            reportFatalStartup(logPath, QStringLiteral("Smoke Fail"), QStringLiteral("Invalid JAR/DEX header"), true);
            return 6;
        }
        std::printf("[DAEMON-PASS] Verified %s (%lld bytes)\n", jarPath.toUtf8().constData(), static_cast<long long>(dfCheck.size()));
    }

    engine.rootContext()->setContextProperty(QStringLiteral("appState"), &appState);
    engine.rootContext()->setContextProperty(QStringLiteral("netState"), &netState);
    engine.rootContext()->setContextProperty(QStringLiteral("mirrorState"), &mirrorState);
    engine.rootContext()->setContextProperty(QStringLiteral("webcamState"), &webcamState);
    engine.rootContext()->setContextProperty(QStringLiteral("syncState"), &syncState);

    QObject::connect(&engine, &QQmlApplicationEngine::objectCreationFailed, &app, [&]() {
        reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 Startup Error"), warns.isEmpty() ? QStringLiteral("Main failed") : warns.join('\n'), smokeTest);
        QCoreApplication::exit(-1);
    }, Qt::QueuedConnection);

    engine.loadFromModule(QStringLiteral("SyncFrame"), QStringLiteral("Main"));
    if (engine.rootObjects().isEmpty()) {
        reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 Startup Error"), warns.isEmpty() ? QStringLiteral("No root") : warns.join('\n'), smokeTest);
        return -1;
    }

    if (auto* win = qobject_cast<QQuickWindow*>(engine.rootObjects().constFirst())) {
        if (!smokeTest) {
            appState.attachWindow(win, graphicsApiLabel(QQuickWindow::graphicsApi()));
            syncState.attachWindow(win);
            QObject::connect(win, &QQuickWindow::frameSwapped, &appState, &syncframe::core::AppState::recordFrameTick, Qt::QueuedConnection);
            // Auto-connect to last saved phone cleanly after UI renders
            QTimer::singleShot(900, &netState, &syncframe::transport::ConnectivityController::tryAutoConnectLastDevice);
        }
    }

    if (smokeTest) {
        if (!warns.isEmpty()) { reportFatalStartup(logPath, QStringLiteral("QML Smoke Warnings"), warns.join('\n'), true); return 2; }
        std::printf("[SMOKE-TEST PASS] Phase 4.5 v2.0.8 OK (sas=%s, decoder=%s)\n",
                    netState.e2eSasCode().toUtf8().constData(),
                    mirrorState.decoderBackend().toUtf8().constData());
        QTimer::singleShot(150, &app, &QCoreApplication::quit);
    }
    return app.exec();
}
