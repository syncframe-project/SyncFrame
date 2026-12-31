#pragma once

#include "MonetColorEngine.hpp"
#include "WallpaperImageProvider.hpp"

#include <QColor>
#include <QElapsedTimer>
#include <QObject>
#include <QString>
#include <QTimer>
#include <QWindow>

namespace syncframe::core {

class AppState : public QObject {
    Q_OBJECT

    // Lumina Frame 2.0 & Motion 2.0 Properties
    Q_PROPERTY(QString designMode READ designMode WRITE setDesignMode NOTIFY designModeChanged)
    Q_PROPERTY(bool isLiquidGlass READ isLiquidGlass NOTIFY designModeChanged)
    Q_PROPERTY(QString language READ language WRITE setLanguage NOTIFY languageChanged)
    Q_PROPERTY(bool isRtl READ isRtl NOTIFY languageChanged)
    Q_PROPERTY(bool reduceMotion READ reduceMotion WRITE setReduceMotion NOTIFY controlsChanged)

    // Monet Dual-Tone Chromatic Sync Properties
    Q_PROPERTY(QColor primaryColor READ primaryColor NOTIFY paletteChanged)
    Q_PROPERTY(QColor secondaryColor READ secondaryColor NOTIFY paletteChanged)
    Q_PROPERTY(QString primaryHex READ primaryHex NOTIFY paletteChanged)
    Q_PROPERTY(QString secondaryHex READ secondaryHex NOTIFY paletteChanged)
    Q_PROPERTY(double hueSeparationDeg READ hueSeparationDeg NOTIFY paletteChanged)

    // 4K .sfwall GPU Shader Properties
    Q_PROPERTY(QString activeWallpaperKey READ activeWallpaperKey NOTIFY wallpaperChanged)
    Q_PROPERTY(QString wallpaperName READ wallpaperName NOTIFY wallpaperChanged)
    Q_PROPERTY(int wallpaperRevision READ wallpaperRevision NOTIFY wallpaperChanged)
    Q_PROPERTY(bool isSmoothGlass READ isSmoothGlass NOTIFY wallpaperChanged)
    Q_PROPERTY(double contactY READ contactY NOTIFY wallpaperChanged)
    Q_PROPERTY(bool hasFloor READ hasFloor NOTIFY wallpaperChanged)
    Q_PROPERTY(bool hasCrystalMaps READ hasCrystalMaps NOTIFY wallpaperChanged)

    // Live Shader Controls
    Q_PROPERTY(double lightIntensity READ lightIntensity WRITE setLightIntensity NOTIFY controlsChanged)
    Q_PROPERTY(bool lightMotion READ lightMotion WRITE setLightMotion NOTIFY controlsChanged)
    Q_PROPERTY(bool floorReflection READ floorReflection WRITE setFloorReflection NOTIFY controlsChanged)
    Q_PROPERTY(double wallpaperDim READ wallpaperDim WRITE setWallpaperDim NOTIFY controlsChanged)

    // Live Hardware Telemetry (Phase 0 Exit Criteria Verification)
    Q_PROPERTY(double ramUsageMb READ ramUsageMb NOTIFY telemetryChanged)
    Q_PROPERTY(int fps READ fps NOTIFY telemetryChanged)
    Q_PROPERTY(QString rhiBackend READ rhiBackend NOTIFY telemetryChanged)
    Q_PROPERTY(QString statusToast READ statusToast NOTIFY toastChanged)

public:
    explicit AppState(WallpaperImageProvider* provider, const QString& appBaseDir, QObject* parent = nullptr);

    void attachWindow(QWindow* window, const QString& rhiName);

    QString designMode() const { return m_designMode; }
    bool isLiquidGlass() const { return m_designMode == QStringLiteral("LiquidGlass"); }
    void setDesignMode(const QString& mode);

    QString language() const { return m_language; }
    bool isRtl() const { return m_language == QStringLiteral("FA"); }
    void setLanguage(const QString& lang);

    bool reduceMotion() const { return m_reduceMotion; }
    void setReduceMotion(bool v);

    QColor primaryColor() const { return m_primaryColor; }
    QColor secondaryColor() const { return m_secondaryColor; }
    QString primaryHex() const { return m_primaryHex; }
    QString secondaryHex() const { return m_secondaryHex; }
    double hueSeparationDeg() const { return m_hueSeparationDeg; }

    QString activeWallpaperKey() const { return m_activeWallpaperKey; }
    QString wallpaperName() const { return m_wallpaperName; }
    int wallpaperRevision() const { return m_wallpaperRevision; }
    bool isSmoothGlass() const { return m_isSmoothGlass; }
    double contactY() const { return m_contactY; }
    bool hasFloor() const { return m_hasFloor; }
    bool hasCrystalMaps() const { return m_hasCrystalMaps; }

    double lightIntensity() const { return m_lightIntensity; }
    void setLightIntensity(double v);
    bool lightMotion() const { return m_lightMotion; }
    void setLightMotion(bool v);
    bool floorReflection() const { return m_floorReflection; }
    void setFloorReflection(bool v);
    double wallpaperDim() const { return m_wallpaperDim; }
    void setWallpaperDim(double v);

    double ramUsageMb() const { return m_ramUsageMb; }
    int fps() const { return m_fps; }
    QString rhiBackend() const { return m_rhiBackend; }
    QString statusToast() const { return m_statusToast; }

    Q_INVOKABLE void toggleDesignMode();
    Q_INVOKABLE void toggleLanguage();
    Q_INVOKABLE void selectBuiltInWallpaper(const QString& key);
    Q_INVOKABLE void browseAndImportWallpaper();
    Q_INVOKABLE void applyMonetSeed(const QString& primaryHex, const QString& secondaryHex = QString());
    Q_INVOKABLE void copyAiWallpaperPrompt();
    Q_INVOKABLE void showToast(const QString& text);
    Q_INVOKABLE void recordFrameTick();

signals:
    void designModeChanged();
    void languageChanged();
    void paletteChanged();
    void wallpaperChanged();
    void controlsChanged();
    void telemetryChanged();
    void toastChanged();

private:
    bool loadWallpaperPath(const QString& filePath, const QString& keyLabel);
    void preloadBuiltInThumbnails();
    QString resolveAssetPath(const QString& relPath) const;

    WallpaperImageProvider* m_provider = nullptr;
    QWindow* m_window = nullptr;
    QString m_baseDir;

    QString m_designMode = QStringLiteral("LiquidGlass");
    QString m_language = QStringLiteral("FA");
    bool m_reduceMotion = false;

    QColor m_primaryColor;
    QColor m_secondaryColor;
    QString m_primaryHex;
    QString m_secondaryHex;
    double m_hueSeparationDeg = 68.0;

    QString m_activeWallpaperKey = QStringLiteral("rostam");
    QString m_wallpaperName = QStringLiteral("Crystal Rostam 4K");
    int m_wallpaperRevision = 1;
    bool m_isSmoothGlass = false;
    double m_contactY = 0.928;
    bool m_hasFloor = true;
    bool m_hasCrystalMaps = true;

    double m_lightIntensity = 0.95;
    bool m_lightMotion = true;
    bool m_floorReflection = true;
    double m_wallpaperDim = 0.0;

    double m_ramUsageMb = 0.0;
    int m_fps = 0;
    int m_frameCounter = 0;
    QElapsedTimer m_fpsClock;
    QTimer m_telemetryTimer;
    QTimer m_toastTimer;
    QString m_rhiBackend = QStringLiteral("Direct3D 11");
    QString m_statusToast;
};

} // namespace syncframe::core
