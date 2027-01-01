#pragma once
#include "MonetColorEngine.hpp"
#include "WallpaperImageProvider.hpp"
#include "../transport/ConfigSyncManifest.hpp"
#include <QColor>
#include <QElapsedTimer>
#include <QList>
#include <QObject>
#include <QPointer>
#include <QString>
#include <QTimer>
#include <QWindow>

namespace syncframe::core {
class AppState : public QObject {
    Q_OBJECT
    Q_PROPERTY(QString designMode READ designMode WRITE setDesignMode NOTIFY designModeChanged)
    Q_PROPERTY(bool isLiquidGlass READ isLiquidGlass NOTIFY designModeChanged)
    Q_PROPERTY(QString language READ language WRITE setLanguage NOTIFY languageChanged)
    Q_PROPERTY(bool isRtl READ isRtl NOTIFY languageChanged)
    Q_PROPERTY(QString graphicsMode READ graphicsMode WRITE setGraphicsMode NOTIFY controlsChanged)
    Q_PROPERTY(int graphicsModeIndex READ graphicsModeIndex NOTIFY controlsChanged)
    Q_PROPERTY(bool reduceMotion READ reduceMotion NOTIFY controlsChanged)

    Q_PROPERTY(QColor primaryColor READ primaryColor NOTIFY paletteChanged)
    Q_PROPERTY(QColor secondaryColor READ secondaryColor NOTIFY paletteChanged)
    Q_PROPERTY(QString primaryHex READ primaryHex NOTIFY paletteChanged)
    Q_PROPERTY(QString secondaryHex READ secondaryHex NOTIFY paletteChanged)
    Q_PROPERTY(double hueSeparationDeg READ hueSeparationDeg NOTIFY paletteChanged)

    Q_PROPERTY(QString activeWallpaperKey READ activeWallpaperKey NOTIFY wallpaperChanged)
    Q_PROPERTY(QString wallpaperName READ wallpaperName NOTIFY wallpaperChanged)
    Q_PROPERTY(int wallpaperRevision READ wallpaperRevision NOTIFY wallpaperChanged)
    Q_PROPERTY(bool isSmoothGlass READ isSmoothGlass NOTIFY wallpaperChanged)
    Q_PROPERTY(double contactY READ contactY NOTIFY wallpaperChanged)
    Q_PROPERTY(bool hasFloor READ hasFloor NOTIFY wallpaperChanged)
    Q_PROPERTY(bool hasCrystalMaps READ hasCrystalMaps NOTIFY wallpaperChanged)

    Q_PROPERTY(double glassBlurLevel READ glassBlurLevel WRITE setGlassBlurLevel NOTIFY controlsChanged)
    Q_PROPERTY(double lightIntensity READ lightIntensity WRITE setLightIntensity NOTIFY controlsChanged)
    Q_PROPERTY(bool lightMotion READ lightMotion WRITE setLightMotion NOTIFY controlsChanged)
    Q_PROPERTY(bool floorReflection READ floorReflection WRITE setFloorReflection NOTIFY controlsChanged)
    Q_PROPERTY(double wallpaperDim READ wallpaperDim WRITE setWallpaperDim NOTIFY controlsChanged)

    Q_PROPERTY(QString lastDeviceIp READ lastDeviceIp NOTIFY devicePrefsChanged)
    Q_PROPERTY(int lastDevicePort READ lastDevicePort NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool autoConnectLastDevice READ autoConnectLastDevice WRITE setAutoConnectLastDevice NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool autoInstallCompanion READ autoInstallCompanion WRITE setAutoInstallCompanion NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool autoScreenOffOnMirror READ autoScreenOffOnMirror WRITE setAutoScreenOffOnMirror NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool autoSyncClipboard READ autoSyncClipboard WRITE setAutoSyncClipboard NOTIFY devicePrefsChanged)
    Q_PROPERTY(QString dexCalendarMode READ dexCalendarMode WRITE setDexCalendarMode NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool isJalaliCalendar READ isJalaliCalendar NOTIFY devicePrefsChanged)
    Q_PROPERTY(QString persianFontFamily READ persianFontFamily CONSTANT)
    Q_PROPERTY(bool preferH265 READ preferH265 WRITE setPreferH265 NOTIFY devicePrefsChanged)
    Q_PROPERTY(int dexAppDpi READ dexAppDpi WRITE setDexAppDpi NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool magicInputEnabled READ magicInputEnabled WRITE setMagicInputEnabled NOTIFY devicePrefsChanged)
    Q_PROPERTY(double magicSensitivity READ magicSensitivity WRITE setMagicSensitivity NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool magicVolSlides READ magicVolSlides WRITE setMagicVolSlides NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool sensitiveClipboardGuard READ sensitiveClipboardGuard WRITE setSensitiveClipboardGuard NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool otpAutoClear60s READ otpAutoClear60s WRITE setOtpAutoClear60s NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool forwardNotifsToWindows READ forwardNotifsToWindows WRITE setForwardNotifsToWindows NOTIFY devicePrefsChanged)
    Q_PROPERTY(int widgetRefreshSec READ widgetRefreshSec WRITE setWidgetRefreshSec NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool mediaHotkeysEnabled READ mediaHotkeysEnabled WRITE setMediaHotkeysEnabled NOTIFY devicePrefsChanged)
    Q_PROPERTY(bool onboardingCompleted READ onboardingCompleted WRITE setOnboardingCompleted NOTIFY devicePrefsChanged)
    Q_PROPERTY(QString configFilePath READ configFilePath CONSTANT)

    Q_PROPERTY(double ramUsageMb READ ramUsageMb NOTIFY telemetryChanged)
    Q_PROPERTY(int fps READ fps NOTIFY telemetryChanged)
    Q_PROPERTY(QString rhiBackend READ rhiBackend NOTIFY telemetryChanged)
    Q_PROPERTY(QString statusToast READ statusToast NOTIFY toastChanged)

public:
    explicit AppState(WallpaperImageProvider* provider, const QString& appBaseDir, const QString& dataDir, QObject* parent = nullptr);
    ~AppState() override;
    void attachWindow(QWindow* window, const QString& rhiName);
    void detachImageProvider() { m_provider = nullptr; }

    QString designMode() const { return m_designMode; }
    bool isLiquidGlass() const { return m_designMode != QStringLiteral("Material3"); }
    void setDesignMode(const QString& mode);
    QString language() const { return m_language; }
    bool isRtl() const { return m_language == QStringLiteral("FA"); }
    void setLanguage(const QString& lang);
    QString graphicsMode() const { return m_graphicsMode; }
    int graphicsModeIndex() const;
    bool reduceMotion() const { return m_graphicsMode == QStringLiteral("Low"); }
    void setGraphicsMode(const QString& mode);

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

    double glassBlurLevel() const { return m_glassBlurLevel; }
    void setGlassBlurLevel(double v);
    double lightIntensity() const { return m_lightIntensity; }
    void setLightIntensity(double v);
    bool lightMotion() const { return m_lightMotion; }
    void setLightMotion(bool v);
    bool floorReflection() const { return m_floorReflection; }
    void setFloorReflection(bool v);
    double wallpaperDim() const { return m_wallpaperDim; }
    void setWallpaperDim(double v);

    QString lastDeviceIp() const { return m_lastDeviceIp; }
    int lastDevicePort() const { return m_lastDevicePort; }
    bool autoConnectLastDevice() const { return m_autoConnectLastDevice; }
    void setAutoConnectLastDevice(bool v);
    bool autoInstallCompanion() const { return m_autoInstallCompanion; }
    void setAutoInstallCompanion(bool v);
    bool autoScreenOffOnMirror() const { return m_autoScreenOffOnMirror; }
    void setAutoScreenOffOnMirror(bool v);
    bool autoSyncClipboard() const { return m_autoSyncClipboard; }
    void setAutoSyncClipboard(bool v);
    QString dexCalendarMode() const { return m_dexCalendarMode; }
    bool isJalaliCalendar() const { return m_dexCalendarMode != QStringLiteral("Gregorian"); }
    void setDexCalendarMode(const QString& mode);
    QString persianFontFamily() const { return m_persianFontFamily; }
    void setPersianFontFamily(const QString& fam) { if (!fam.isEmpty()) m_persianFontFamily = fam; }
    bool preferH265() const { return m_preferH265; }
    void setPreferH265(bool v) { if (m_preferH265 != v) { m_preferH265 = v; emit devicePrefsChanged(); saveConfigNow(); } }
    int dexAppDpi() const { return m_dexAppDpi; }
    void setDexAppDpi(int v) { int c = std::clamp(v, 120, 280); if (m_dexAppDpi != c) { m_dexAppDpi = c; emit devicePrefsChanged(); saveConfigNow(); } }
    bool magicInputEnabled() const { return m_magicInputEnabled; }
    void setMagicInputEnabled(bool v) { if (m_magicInputEnabled != v) { m_magicInputEnabled = v; emit devicePrefsChanged(); saveConfigNow(); } }
    double magicSensitivity() const { return m_magicSensitivity; }
    void setMagicSensitivity(double v) { double c = std::clamp(v, 0.3, 3.0); if (std::abs(m_magicSensitivity - c) > 0.01) { m_magicSensitivity = c; emit devicePrefsChanged(); saveConfigNow(); } }
    bool magicVolSlides() const { return m_magicVolSlides; }
    void setMagicVolSlides(bool v) { if (m_magicVolSlides != v) { m_magicVolSlides = v; emit devicePrefsChanged(); saveConfigNow(); } }
    bool sensitiveClipboardGuard() const { return m_sensitiveClipGuard; }
    void setSensitiveClipboardGuard(bool v) { if (m_sensitiveClipGuard != v) { m_sensitiveClipGuard = v; emit devicePrefsChanged(); saveConfigNow(); } }
    bool otpAutoClear60s() const { return m_otpAutoClear60s; }
    void setOtpAutoClear60s(bool v) { if (m_otpAutoClear60s != v) { m_otpAutoClear60s = v; emit devicePrefsChanged(); saveConfigNow(); } }
    bool forwardNotifsToWindows() const { return m_forwardNotifsToWin; }
    void setForwardNotifsToWindows(bool v) { if (m_forwardNotifsToWin != v) { m_forwardNotifsToWin = v; emit devicePrefsChanged(); saveConfigNow(); } }
    int widgetRefreshSec() const { return m_widgetRefreshSec; }
    void setWidgetRefreshSec(int v) { int c = std::clamp(v, 3, 60); if (m_widgetRefreshSec != c) { m_widgetRefreshSec = c; emit devicePrefsChanged(); saveConfigNow(); } }
    bool mediaHotkeysEnabled() const { return m_mediaHotkeys; }
    void setMediaHotkeysEnabled(bool v) { if (m_mediaHotkeys != v) { m_mediaHotkeys = v; emit devicePrefsChanged(); saveConfigNow(); } }
    bool onboardingCompleted() const { return m_onboardingDone; }
    void setOnboardingCompleted(bool v) { if (m_onboardingDone != v) { m_onboardingDone = v; emit devicePrefsChanged(); saveConfigNow(); } }
    QString configFilePath() const { return m_configPath; }

    void rememberLastDevice(const QString& ip, int port);
    void notifyDesktop(const QString& title, const QString& body);

    double ramUsageMb() const { return m_ramUsageMb; }
    int fps() const { return m_fps; }
    QString rhiBackend() const { return m_rhiBackend; }
    QString statusToast() const { return m_statusToast; }

    Q_INVOKABLE void registerGlassWindow(QWindow* win, bool useAcrylic = true, bool resizable = false);
    Q_INVOKABLE void ensureDexWallpapersLoaded();
    Q_INVOKABLE void releaseDexWallpapers();
    Q_INVOKABLE void toggleDesignMode();
    Q_INVOKABLE void toggleLanguage();
    Q_INVOKABLE void setGraphicsModeByIndex(int index);
    Q_INVOKABLE void selectBuiltInWallpaper(const QString& key);
    Q_INVOKABLE void browseAndImportWallpaper();
    Q_INVOKABLE void applyMonetSeed(const QString& primaryHex, const QString& secondaryHex = QString());
    Q_INVOKABLE void copyAiWallpaperPrompt();
    Q_INVOKABLE void showToast(const QString& text);
    Q_INVOKABLE void recordFrameTick();
    Q_INVOKABLE void quitApplication();

signals:
    void designModeChanged();
    void languageChanged();
    void paletteChanged();
    void wallpaperChanged();
    void controlsChanged();
    void devicePrefsChanged();
    void telemetryChanged();
    void toastChanged();
    void themeSyncNeeded(const QString& designMode, const QString& primaryHex, const QString& secondaryHex, const QString& language, double blurLevel);
    void diagnosticEvent(const QString& msg);

private:
    bool loadWallpaperPath(const QString& filePath, const QString& keyLabel);
    void preloadBuiltInThumbnails();
    QString resolveAssetPath(const QString& relPath) const;
    void saveConfigNow();
    void scheduleSaveConfig();
    void scheduleThemeSync();
    void refreshAllWindowBackdrops();

    WallpaperImageProvider* m_provider = nullptr;
    QWindow* m_window = nullptr;
    struct ManagedWin { QPointer<QWindow> win; bool useAcrylic = true; bool resizable = false; };
    QList<ManagedWin> m_managedWindows;
    QString m_baseDir, m_configPath;
    bool m_wallpapersLoaded = false;
    bool m_thumbsLoaded = false;
    bool m_initialized = false;

    QString m_designMode = QStringLiteral("FrostyGlass");
    QString m_language = QStringLiteral("FA");
    QString m_graphicsMode = QStringLiteral("Balanced");

    QColor m_primaryColor, m_secondaryColor;
    QString m_primaryHex = QStringLiteral("#F72585");
    QString m_secondaryHex = QStringLiteral("#7209B7");
    double m_hueSeparationDeg = 68.0;

    QString m_activeWallpaperKey = QStringLiteral("rostam");
    QString m_wallpaperName = QStringLiteral("Crystal Rostam 4K");
    int m_wallpaperRevision = 1;
    bool m_isSmoothGlass = false;
    double m_contactY = 0.928;
    bool m_hasFloor = true, m_hasCrystalMaps = true;

    double m_glassBlurLevel = 0.55;
    double m_lightIntensity = 0.95;
    double m_wallpaperDim = 0.0;
    bool m_lightMotion = true;
    bool m_floorReflection = true;

    QString m_lastDeviceIp;
    int m_lastDevicePort = 5555;
    bool m_autoConnectLastDevice = true;
    bool m_autoInstallCompanion = true;
    bool m_autoScreenOffOnMirror = true;
    bool m_autoSyncClipboard = true;
    QString m_dexCalendarMode = QStringLiteral("Jalali");
    QString m_persianFontFamily = QStringLiteral("Tahoma");
    bool m_preferH265 = true; int m_dexAppDpi = 160;
    bool m_magicInputEnabled = true; double m_magicSensitivity = 1.0; bool m_magicVolSlides = true;
    bool m_sensitiveClipGuard = true; bool m_otpAutoClear60s = true;
    bool m_forwardNotifsToWin = true; int m_widgetRefreshSec = 10; bool m_mediaHotkeys = true;
    bool m_onboardingDone = false;

    double m_ramUsageMb = 0.0;
    int m_fps = 0, m_frameCounter = 0;
    QElapsedTimer m_fpsClock;
    QTimer m_telemetryTimer, m_toastTimer, m_saveTimer, m_themeSyncTimer;
    QString m_rhiBackend = QStringLiteral("Direct3D 11"), m_statusToast;
};
} // namespace syncframe::core
