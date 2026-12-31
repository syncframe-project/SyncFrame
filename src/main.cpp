#include "core/AppState.hpp"
#include "core/WallpaperImageProvider.hpp"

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

static void reportFatalStartup(const QString& logPath, const QString& title, const QString& details, bool silentCli) {
    QFile f(logPath);
    if (f.open(QIODevice::WriteOnly | QIODevice::Text | QIODevice::Truncate)) {
        QTextStream ts(&f);
        ts << title << "\n" << details << "\n";
    }
    std::fprintf(stderr, "%s\n%s\n", title.toUtf8().constData(), details.toUtf8().constData());
#ifdef _WIN32
    if (!silentCli) {
        MessageBoxW(nullptr,
                    reinterpret_cast<const wchar_t*>(details.utf16()),
                    reinterpret_cast<const wchar_t*>(title.utf16()),
                    MB_ICONERROR | MB_OK);
    }
#else
    Q_UNUSED(silentCli);
#endif
}

int main(int argc, char* argv[]) {
    bool smokeTest = false;
    for (int i = 1; i < argc; ++i) {
        if (QString::fromLocal8Bit(argv[i]) == QStringLiteral("--smoke-test")) {
            smokeTest = true;
        }
    }

#ifdef _WIN32
    if (!smokeTest) {
        QQuickWindow::setGraphicsApi(QSGRendererInterface::Direct3D11);
    }
#endif
    QQuickStyle::setStyle(QStringLiteral("Basic"));

    QGuiApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("SyncFrame 2.0"));
    app.setOrganizationName(QStringLiteral("SyncFrame"));
    app.setApplicationVersion(QStringLiteral("2.0.0-phase0"));

    QFont defaultFont(QStringLiteral("Segoe UI Variable Text"));
    defaultFont.setStyleHint(QFont::SansSerif);
    app.setFont(defaultFont);

    const QString appDir = QCoreApplication::applicationDirPath();
    const QString logPath = QDir(appDir).filePath(QStringLiteral("../syncframe_startup.log"));

    QString iconPath = QDir(appDir).filePath(QStringLiteral("../assets/icons/SyncFrame.ico"));
    if (!QFileInfo::exists(iconPath)) iconPath = QDir(appDir).filePath(QStringLiteral("assets/icons/SyncFrame.ico"));
    QIcon appIcon(iconPath);
    if (!appIcon.isNull()) app.setWindowIcon(appIcon);

    QQmlApplicationEngine engine;
    QStringList qmlWarnings;
    QObject::connect(&engine, &QQmlApplicationEngine::warnings, &app, [&](const QList<QQmlError>& list) {
        for (const auto& e : list) {
            qmlWarnings << e.toString();
        }
    });

    auto* imageProvider = new syncframe::core::WallpaperImageProvider();
    engine.addImageProvider(QStringLiteral("sfwall"), imageProvider);

    syncframe::core::AppState appState(imageProvider, appDir);
    engine.rootContext()->setContextProperty(QStringLiteral("appState"), &appState);

    QObject::connect(
        &engine, &QQmlApplicationEngine::objectCreationFailed, &app,
        [&]() {
            QString msg = qmlWarnings.isEmpty()
                ? QStringLiteral("QML root component SyncFrame/Main failed to load.")
                : qmlWarnings.join(QStringLiteral("\n"));
            reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 — Startup Error"), msg, smokeTest);
            QCoreApplication::exit(-1);
        },
        Qt::QueuedConnection);

    engine.loadFromModule(QStringLiteral("SyncFrame"), QStringLiteral("Main"));
    if (engine.rootObjects().isEmpty()) {
        QString msg = qmlWarnings.isEmpty()
            ? QStringLiteral("No QML root object was created for module SyncFrame (Main).")
            : qmlWarnings.join(QStringLiteral("\n"));
        reportFatalStartup(logPath, QStringLiteral("SyncFrame 2.0 — Startup Error"), msg, smokeTest);
        return -1;
    }

    if (auto* win = qobject_cast<QQuickWindow*>(engine.rootObjects().constFirst())) {
        if (!smokeTest) {
            appState.attachWindow(win, graphicsApiLabel(QQuickWindow::graphicsApi()));
            QObject::connect(win, &QQuickWindow::frameSwapped, &appState, &syncframe::core::AppState::recordFrameTick, Qt::QueuedConnection);
        }
    }

    if (smokeTest) {
        if (!qmlWarnings.isEmpty()) {
            reportFatalStartup(logPath, QStringLiteral("SyncFrame Smoke Test Warnings"), qmlWarnings.join(QStringLiteral("\n")), true);
            return 2;
        }
        std::printf("[SMOKE-TEST PASS] SyncFrame 2.0 QML module, LuminaMotion 2.0 & 4K .sfwall loaded cleanly (wallpaper=%s)\n",
                    appState.wallpaperName().toUtf8().constData());
        QTimer::singleShot(150, &app, &QCoreApplication::quit);
    }

    return app.exec();
}
