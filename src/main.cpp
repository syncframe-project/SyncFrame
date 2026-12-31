#include "core/AppState.hpp"
#include "core/WallpaperImageProvider.hpp"

#include <QFont>
#include <QGuiApplication>
#include <QIcon>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQuickStyle>
#include <QQuickWindow>
#include <QSGRendererInterface>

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

int main(int argc, char* argv[]) {
    // Hardware-accelerated RHI on Direct3D 11 (best stability + shader performance on Windows 10/11)
#ifdef _WIN32
    QQuickWindow::setGraphicsApi(QSGRendererInterface::Direct3D11);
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
    QIcon appIcon(appDir + QStringLiteral("/assets/icons/SyncFrame.ico"));
    if (!appIcon.isNull()) app.setWindowIcon(appIcon);

    QQmlApplicationEngine engine;
    auto* imageProvider = new syncframe::core::WallpaperImageProvider();
    engine.addImageProvider(QStringLiteral("sfwall"), imageProvider);

    syncframe::core::AppState appState(imageProvider, appDir);
    engine.rootContext()->setContextProperty(QStringLiteral("appState"), &appState);

    QObject::connect(
        &engine, &QQmlApplicationEngine::objectCreationFailed, &app,
        []() { QCoreApplication::exit(-1); },
        Qt::QueuedConnection);

    engine.loadFromModule(QStringLiteral("SyncFrame"), QStringLiteral("Main"));
    if (engine.rootObjects().isEmpty()) {
        return -1;
    }

    if (auto* win = qobject_cast<QQuickWindow*>(engine.rootObjects().constFirst())) {
        appState.attachWindow(win, graphicsApiLabel(QQuickWindow::graphicsApi()));
        QObject::connect(win, &QQuickWindow::frameSwapped, &appState, &syncframe::core::AppState::recordFrameTick, Qt::QueuedConnection);
    }

    return app.exec();
}
