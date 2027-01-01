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
#include "audio/AudioStudioController.hpp"
#include "audio/GlobalMediaHotkeys.hpp"
#include "dex/DexController.hpp"
#include "system/ReleaseServices.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QFont>
#include <QFontDatabase>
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

static void appendTrace(const QString& logPath, const QString& line) {
    QFile f(logPath);
    if (f.open(QIODevice::WriteOnly | QIODevice::Text | QIODevice::Append)) {
        QTextStream ts(&f);
        ts << line << "\n";
        ts.flush();
    }
}

static void reportFatalStartup(const QString& logPath, const QString& title, const QString& details, bool silent) {
    appendTrace(logPath, title + QStringLiteral("\n") + details);
    std::fprintf(stderr, "%s\n%s\n", title.toUtf8().constData(), details.toUtf8().constData());
#ifdef _WIN32
    if (!silent) {
        MessageBoxW(nullptr,
                    reinterpret_cast<const wchar_t*>(details.utf16()),
                    reinterpret_cast<const wchar_t*>(title.utf16()),
                    MB_ICONERROR | MB_OK);
    }
#else
    Q_UNUSED(silent);
#endif
}

int main(int argc, char* argv[]) {
    bool smokeTest = false;
    for (int i = 1; i < argc; ++i) {
        if (QString::fromLocal8Bit(argv[i]) == QStringLiteral("--smoke-test")) smokeTest = true;
    }

    // Enable 8-bit Alpha Channel on Direct3D 11 Swapchain for true Win11 Acrylic (skip under offscreen software smoke-test!)
    if (!smokeTest) {
        QSurfaceFormat fmt = QSurfaceFormat::defaultFormat();
        fmt.setAlphaBufferSize(8);
        QSurfaceFormat::setDefaultFormat(fmt);
#ifdef _WIN32
        QQuickWindow::setGraphicsApi(QSGRendererInterface::Direct3D11);
#endif
    }

    QQuickStyle::setStyle(QStringLiteral("Basic"));

    QGuiApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("SyncFrame2"));
    app.setOrganizationName(QStringLiteral("SyncFrame"));
    app.setApplicationVersion(QStringLiteral("1.0.0"));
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
        QFile::remove(logPath);
        appendTrace(logPath, QStringLiteral("[1/6] Smoke test started"));
    }

    if (smokeTest) {
        std::string sr, ar, vr;
        if (!syncframe::security::SecureChannel::runSelfTest(sr)) { reportFatalStartup(logPath, QStringLiteral("E2E Fail"), QString::fromStdString(sr), true); return 3; }
        if (!syncframe::transport::AdbCrypto::runSelfTest(ar)) { reportFatalStartup(logPath, QStringLiteral("ADB Crypto Fail"), QString::fromStdString(ar), true); return 4; }
        if (!syncframe::video::VideoDecoder::runSelfTest(vr)) { reportFatalStartup(logPath, QStringLiteral("FFmpeg Video Fail"), QString::fromStdString(vr), true); return 7; }
        appendTrace(logPath, QStringLiteral("[2/6] CORE-PASS: %1 | %2 | %3")
                                 .arg(QString::fromStdString(sr), QString::fromStdString(ar), QString::fromStdString(vr)));
    }

    qmlRegisterType<syncframe::video::MirrorVideoItem>("SyncFrame.Video", 2, 0, "MirrorVideoItem");

    QString ic = QDir(appDir).filePath(QStringLiteral("../assets/icons/SyncFrame.ico"));
    if (!QFileInfo::exists(ic)) ic = QDir(appDir).filePath(QStringLiteral("assets/icons/SyncFrame.ico"));
    QIcon appIcon(ic);
    if (!appIcon.isNull()) app.setWindowIcon(appIcon);

    // LIFETIME SAFETY FIX:
    // Construct ALL C++ controllers & `warns` BEFORE `QQmlApplicationEngine` so `~QQmlApplicationEngine()`
    // destroys every QML window/binding while all C++ context objects are still 100% alive (ZERO heap corruption on exit!)
    QStringList warns;
    auto* imgProv = new syncframe::core::WallpaperImageProvider();

    syncframe::core::AppState appState(imgProv, appDir, dataDir);
    syncframe::transport::ConnectivityController netState(imgProv, &appState, appDir, dataDir);
    syncframe::video::MirrorController mirrorState(&netState, &appState);
    syncframe::video::WebcamController webcamState(&netState, &mirrorState);
    syncframe::sync::SyncHubController syncState(&netState, &appState);
    for (const QString& fontRel : {
            QStringLiteral("assets/fonts/Vazirmatn-Regular.ttf"),
            QStringLiteral("assets/fonts/Vazirmatn-Bold.ttf"),
            QStringLiteral("../assets/fonts/Vazirmatn-Regular.ttf"),
            QStringLiteral("../assets/fonts/Vazirmatn-Bold.ttf")}) {
        QString fp = QDir(appDir).filePath(fontRel);
        if (QFileInfo::exists(fp)) {
            int fid = QFontDatabase::addApplicationFont(fp);
            if (fid >= 0) {
                QStringList fams = QFontDatabase::applicationFontFamilies(fid);
                if (!fams.isEmpty()) appState.setPersianFontFamily(fams.first());
            }
        }
    }
    syncframe::dex::DexController dexState(&netState, &mirrorState, &appState, imgProv, dataDir);
    syncframe::audio::AudioStudioController audioState(&netState, &appState, imgProv, dataDir);
    syncframe::audio::GlobalMediaHotkeys mediaHotkeys;
    app.installNativeEventFilter(&mediaHotkeys);
    mediaHotkeys.setEnabled(appState.mediaHotkeysEnabled());
    QObject::connect(&appState, &syncframe::core::AppState::devicePrefsChanged, [&]() { mediaHotkeys.setEnabled(appState.mediaHotkeysEnabled()); });
    QObject::connect(&mediaHotkeys, &syncframe::audio::GlobalMediaHotkeys::playPausePressed, [&]() {
        if (audioState.isPlaying() || audioState.isPaused()) audioState.togglePlayPause();
        else syncState.sendMediaAction(QStringLiteral("PLAY_PAUSE"));
    });
    QObject::connect(&mediaHotkeys, &syncframe::audio::GlobalMediaHotkeys::nextPressed, [&]() {
        if (audioState.isPlaying() || audioState.isPaused()) audioState.playNext();
        else syncState.sendMediaAction(QStringLiteral("NEXT"));
    });
    QObject::connect(&mediaHotkeys, &syncframe::audio::GlobalMediaHotkeys::prevPressed, [&]() {
        if (audioState.isPlaying() || audioState.isPaused()) audioState.playPrev();
        else syncState.sendMediaAction(QStringLiteral("PREV"));
    });
    syncframe::system::ReleaseServices releaseState(dataDir);
    QObject::connect(&app, &QCoreApplication::aboutToQuit, &netState, &syncframe::transport::ConnectivityController::notifyCompanionShutdown);

    QObject::connect(&netState, &syncframe::transport::ConnectivityController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&mirrorState, &syncframe::video::MirrorController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&webcamState, &syncframe::video::WebcamController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&syncState, &syncframe::sync::SyncHubController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&dexState, &syncframe::dex::DexController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&audioState, &syncframe::audio::AudioStudioController::toastRequested, &appState, &syncframe::core::AppState::showToast);
    QObject::connect(&releaseState, &syncframe::system::ReleaseServices::toastRequested, &appState, &syncframe::core::AppState::showToast);

    if (smokeTest) {
        QString jarPath = netState.resolveDaemonDexPath();
        if (jarPath.isEmpty()) { reportFatalStartup(logPath, QStringLiteral("Smoke Fail"), QStringLiteral("syncframe-daemon.jar missing"), true); return 5; }
        QFile dfCheck(jarPath);
        QByteArray magic = dfCheck.open(QIODevice::ReadOnly) ? dfCheck.read(4) : QByteArray();
        if (!(magic.startsWith("PK\x03\x04") || magic.startsWith("dex\n"))) {
            reportFatalStartup(logPath, QStringLiteral("Smoke Fail"), QStringLiteral("Invalid JAR/DEX header"), true);
            return 6;
        }
        appendTrace(logPath, QStringLiteral("[3/6] DAEMON-PASS: %1 (%2 bytes)").arg(jarPath).arg(dfCheck.size()));
    }

    int exitCode = 0;
    {
        QQmlApplicationEngine engine;
        engine.addImageProvider(QStringLiteral("sfwall"), imgProv);

        auto warnConn = QObject::connect(&engine, &QQmlApplicationEngine::warnings, &netState, [&](const QList<QQmlError>& l) {
            for (const auto& e : l) {
                warns << e.toString();
                netState.logMessage(QStringLiteral("[QML] ") + e.toString());
            }
        });

        engine.rootContext()->setContextProperty(QStringLiteral("appState"), &appState);
        engine.rootContext()->setContextProperty(QStringLiteral("netState"), &netState);
        engine.rootContext()->setContextProperty(QStringLiteral("mirrorState"), &mirrorState);
        engine.rootContext()->setContextProperty(QStringLiteral("webcamState"), &webcamState);
        engine.rootContext()->setContextProperty(QStringLiteral("syncState"), &syncState);
        engine.rootContext()->setContextProperty(QStringLiteral("dexState"), &dexState);
        engine.rootContext()->setContextProperty(QStringLiteral("audioState"), &audioState);
        engine.rootContext()->setContextProperty(QStringLiteral("releaseState"), &releaseState);

        QObject::connect(&engine, &QQmlApplicationEngine::objectCreationFailed, &app, [&]() {
            reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 Startup Error"),
                               warns.isEmpty() ? QStringLiteral("Main failed") : warns.join('\n'), smokeTest);
            QCoreApplication::exit(-1);
        }, Qt::QueuedConnection);

        engine.loadFromModule(QStringLiteral("SyncFrame"), QStringLiteral("Main"));
        if (engine.rootObjects().isEmpty()) {
            reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 Startup Error"),
                               warns.isEmpty() ? QStringLiteral("No root") : warns.join('\n'), smokeTest);
            appState.detachImageProvider();
            netState.detachImageProvider();
            return -1;
        }

        if (auto* win = qobject_cast<QQuickWindow*>(engine.rootObjects().constFirst())) {
            if (!smokeTest) {
                appState.attachWindow(win, graphicsApiLabel(QQuickWindow::graphicsApi()));
                syncState.attachWindow(win);
                QObject::connect(win, &QQuickWindow::frameSwapped, &appState, &syncframe::core::AppState::recordFrameTick, Qt::QueuedConnection);
                QTimer::singleShot(900, &netState, &syncframe::transport::ConnectivityController::tryAutoConnectLastDevice);
            }
        }

        if (smokeTest) {
            appendTrace(logPath, QStringLiteral("[4/6] QML Main loaded (warnings=%1)").arg(warns.size()));
            if (!warns.isEmpty()) {
                reportFatalStartup(logPath, QStringLiteral("QML Smoke Warnings"), warns.join('\n'), true);
                QObject::disconnect(warnConn);
                appState.detachImageProvider();
                netState.detachImageProvider();
                return 2;
            }
            QTimer::singleShot(150, &app, &QCoreApplication::quit);
        }

        exitCode = app.exec();
        QObject::disconnect(warnConn);
        appState.detachImageProvider();
        netState.detachImageProvider();
        dexState.detachImageProvider();
        audioState.detachImageProvider();
        if (smokeTest) appendTrace(logPath, QStringLiteral("[5/6] Event loop exited cleanly (rc=%1)").arg(exitCode));
    } // `engine` & QML windows destroy cleanly RIGHT HERE while all C++ controllers are still alive!

    if (smokeTest) appendTrace(logPath, QStringLiteral("[6/6] SMOKE-TEST PASS"));
    return exitCode;
}
