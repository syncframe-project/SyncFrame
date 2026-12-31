#include "core/AppState.hpp"
#include "core/WallpaperImageProvider.hpp"
#include "security/SecureChannel.hpp"
#include "transport/AdbCrypto.hpp"
#include "transport/ConnectivityController.hpp"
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
#include <QTextStream>
#include <QTimer>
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
    if (QFileInfo::exists(rootDir.filePath(QStringLiteral("portable.flag")))) { QString p = rootDir.filePath(QStringLiteral("data")); QDir().mkpath(p); return p; }
    QString local = QStandardPaths::writableLocation(QStandardPaths::AppLocalDataLocation);
    if (local.isEmpty()) local = rootDir.filePath(QStringLiteral("data"));
    QDir().mkpath(local); return local;
}
static void reportFatalStartup(const QString& logPath, const QString& title, const QString& details, bool silent) {
    QFile f(logPath); if (f.open(QIODevice::WriteOnly|QIODevice::Text|QIODevice::Truncate)) { QTextStream ts(&f); ts << title << "\n" << details << "\n"; }
    std::fprintf(stderr, "%s\n%s\n", title.toUtf8().constData(), details.toUtf8().constData());
#ifdef _WIN32
    if (!silent) MessageBoxW(nullptr, reinterpret_cast<const wchar_t*>(details.utf16()), reinterpret_cast<const wchar_t*>(title.utf16()), MB_ICONERROR|MB_OK);
#else
    Q_UNUSED(silent);
#endif
}

int main(int argc, char* argv[]) {
    bool smokeTest = false;
    for (int i=1; i<argc; ++i) if (QString::fromLocal8Bit(argv[i]) == QStringLiteral("--smoke-test")) smokeTest = true;
#ifdef _WIN32
    if (!smokeTest) QQuickWindow::setGraphicsApi(QSGRendererInterface::Direct3D11);
#endif
    QQuickStyle::setStyle(QStringLiteral("Basic"));
    QGuiApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("SyncFrame 2.0"));
    app.setOrganizationName(QStringLiteral("SyncFrame"));
    app.setApplicationVersion(QStringLiteral("2.0.2-phase2"));
    QFont df(QStringLiteral("Segoe UI Variable Text")); df.setStyleHint(QFont::SansSerif); app.setFont(df);

    const QString appDir = QCoreApplication::applicationDirPath();
    const QString dataDir = resolvePersistentDataDir(appDir);
    const QString logPath = QDir(appDir).filePath(QStringLiteral("../syncframe_startup.log"));

    if (smokeTest) {
        std::string sr, ar;
        if (!syncframe::security::SecureChannel::runSelfTest(sr)) { reportFatalStartup(logPath, QStringLiteral("E2E Fail"), QString::fromStdString(sr), true); return 3; }
        if (!syncframe::transport::AdbCrypto::runSelfTest(ar)) { reportFatalStartup(logPath, QStringLiteral("ADB Crypto Fail"), QString::fromStdString(ar), true); return 4; }
        std::printf("[CRYPTO-PASS] %s | %s\n", sr.c_str(), ar.c_str());
    }

    QString ic = QDir(appDir).filePath(QStringLiteral("../assets/icons/SyncFrame.ico"));
    if (!QFileInfo::exists(ic)) ic = QDir(appDir).filePath(QStringLiteral("assets/icons/SyncFrame.ico"));
    QIcon appIcon(ic); if (!appIcon.isNull()) app.setWindowIcon(appIcon);

    QQmlApplicationEngine engine;
    QStringList warns;
    QObject::connect(&engine, &QQmlApplicationEngine::warnings, &app, [&](const QList<QQmlError>& l) { for (const auto& e : l) warns << e.toString(); });

    auto* imgProv = new syncframe::core::WallpaperImageProvider();
    engine.addImageProvider(QStringLiteral("sfwall"), imgProv);
    syncframe::core::AppState appState(imgProv, appDir, dataDir);
    syncframe::transport::ConnectivityController netState(imgProv, appDir, dataDir);
    QObject::connect(&netState, &syncframe::transport::ConnectivityController::toastRequested, &appState, &syncframe::core::AppState::showToast);

    if (smokeTest) {
        QString dexPath = netState.resolveDaemonDexPath();
        if (dexPath.isEmpty()) {
            reportFatalStartup(logPath, QStringLiteral("Phase 2 Smoke Fail"), QStringLiteral("syncframe-daemon.dex missing from assets/daemon/"), true);
            return 5;
        }
        QFile dfCheck(dexPath);
        if (!dfCheck.open(QIODevice::ReadOnly) || !dfCheck.read(4).startsWith("dex\n")) {
            reportFatalStartup(logPath, QStringLiteral("Phase 2 Smoke Fail"), QStringLiteral("syncframe-daemon.dex invalid DEX magic header"), true);
            return 6;
        }
        std::printf("[DEX-PASS] Verified Android DEX binary at %s (%lld bytes)\n", dexPath.toUtf8().constData(), static_cast<long long>(dfCheck.size()));
    }

    engine.rootContext()->setContextProperty(QStringLiteral("appState"), &appState);
    engine.rootContext()->setContextProperty(QStringLiteral("netState"), &netState);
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
            QObject::connect(win, &QQuickWindow::frameSwapped, &appState, &syncframe::core::AppState::recordFrameTick, Qt::QueuedConnection);
        }
    }
    if (smokeTest) {
        if (!warns.isEmpty()) { reportFatalStartup(logPath, QStringLiteral("QML Smoke Warnings"), warns.join('\n'), true); return 2; }
        std::printf("[SMOKE-TEST PASS] Phase 2 OK (wallpaper=%s, sas=%s, dex=%d)\n",
                    appState.wallpaperName().toUtf8().constData(),
                    netState.e2eSasCode().toUtf8().constData(),
                    netState.daemonBinaryPresent() ? 1 : 0);
        QTimer::singleShot(150, &app, &QCoreApplication::quit);
    }
    return app.exec();
}
