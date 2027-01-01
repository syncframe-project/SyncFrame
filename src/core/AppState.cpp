#include "AppState.hpp"
#include "SfwallLoader.hpp"
#include "Win32GlassHelper.hpp"
#include <QClipboard>
#include <QCoreApplication>
#include <QDir>
#include <QFileInfo>
#include <QGuiApplication>
#include <QImage>
#include <QScreen>
#include <algorithm>
#include <cmath>
#include <thread>

namespace syncframe::core {

AppState::AppState(WallpaperImageProvider* provider, const QString& appBaseDir, const QString& dataDir, QObject* parent)
    : QObject(parent), m_provider(provider), m_baseDir(appBaseDir),
      m_configPath(QDir(dataDir).filePath(QStringLiteral("config.json"))) {

    syncframe::transport::SyncConfigData saved;
    if (syncframe::transport::ConfigSyncManifest::load(m_configPath.toUtf8().toStdString(), saved)) {
        m_designMode = QString::fromStdString(saved.designMode);
        m_language = QString::fromStdString(saved.language);
        m_graphicsMode = QString::fromStdString(saved.graphicsMode);
        m_activeWallpaperKey = QString::fromStdString(saved.activeWallpaper);
        m_glassBlurLevel = saved.glassBlurLevel;
        m_lightIntensity = saved.lightIntensity;
        m_wallpaperDim = saved.wallpaperDim;
        m_lightMotion = saved.lightMotion;
        m_floorReflection = saved.floorReflection;
        m_primaryHex = QString::fromStdString(saved.primaryHex);
        m_secondaryHex = QString::fromStdString(saved.secondaryHex);
        m_lastDeviceIp = QString::fromStdString(saved.lastDeviceIp);
        m_lastDevicePort = saved.lastDevicePort > 0 ? saved.lastDevicePort : 5555;
        m_autoConnectLastDevice = saved.autoConnectLastDevice;
        m_autoInstallCompanion = saved.autoInstallCompanion;
        m_autoScreenOffOnMirror = saved.autoScreenOffOnMirror;
        m_autoSyncClipboard = saved.autoSyncClipboard;
        m_dexCalendarMode = QString::fromStdString(saved.dexCalendarMode);
        m_preferH265 = saved.preferH265; m_dexAppDpi = saved.dexAppDpi;
        m_magicInputEnabled = saved.magicInputEnabled; m_magicSensitivity = saved.magicSensitivity; m_magicVolSlides = saved.magicVolSlides;
        m_sensitiveClipGuard = saved.sensitiveClipboardGuard; m_otpAutoClear60s = saved.otpAutoClear60s;
        m_forwardNotifsToWin = saved.forwardNotifsToWindows; m_widgetRefreshSec = saved.widgetRefreshSec; m_mediaHotkeys = saved.mediaHotkeysEnabled;
        m_onboardingDone = saved.onboardingCompleted;
    }

    applyMonetSeed(m_primaryHex.isEmpty() ? QStringLiteral("#F72585") : m_primaryHex, m_secondaryHex);
    m_initialized = true;

    m_fpsClock.start();
    m_telemetryTimer.setInterval(1000);
    connect(&m_telemetryTimer, &QTimer::timeout, this, [this]() {
        m_ramUsageMb = Win32GlassHelper::queryProcessRamMb();
        qint64 ms = m_fpsClock.restart();
        if (ms > 0) m_fps = static_cast<int>(std::lround((static_cast<double>(m_frameCounter) * 1000.0) / static_cast<double>(ms)));
        m_frameCounter = 0;
        emit telemetryChanged();
    });
    m_telemetryTimer.start();

    m_toastTimer.setSingleShot(true);
    m_toastTimer.setInterval(3400);
    connect(&m_toastTimer, &QTimer::timeout, this, [this]() { m_statusToast.clear(); emit toastChanged(); });

    m_saveTimer.setSingleShot(true);
    m_saveTimer.setInterval(350);
    connect(&m_saveTimer, &QTimer::timeout, this, &AppState::saveConfigNow);

    m_themeSyncTimer.setSingleShot(true);
    m_themeSyncTimer.setInterval(220);
    connect(&m_themeSyncTimer, &QTimer::timeout, this, [this]() {
        emit themeSyncNeeded(m_designMode, m_primaryHex, m_secondaryHex, m_language, m_glassBlurLevel);
    });
}

AppState::~AppState() {
    if (m_saveTimer.isActive()) {
        m_saveTimer.stop();
        saveConfigNow();
    }
}

void AppState::scheduleSaveConfig() {
    if (m_initialized) m_saveTimer.start();
}

void AppState::scheduleThemeSync() {
    if (m_initialized) m_themeSyncTimer.start();
}

void AppState::saveConfigNow() {
    if (!m_initialized) return;
    syncframe::transport::SyncConfigData c;
    c.schemaVersion = 3;
    c.designMode = m_designMode.toStdString();
    c.language = m_language.toStdString();
    c.graphicsMode = m_graphicsMode.toStdString();
    c.activeWallpaper = m_activeWallpaperKey.toStdString();
    c.lightIntensity = m_lightIntensity;
    c.glassBlurLevel = m_glassBlurLevel;
    c.wallpaperDim = m_wallpaperDim;
    c.lightMotion = m_lightMotion;
    c.floorReflection = m_floorReflection;
    c.primaryHex = m_primaryHex.toStdString();
    c.secondaryHex = m_secondaryHex.toStdString();
    c.lastDeviceIp = m_lastDeviceIp.toStdString();
    c.lastDevicePort = m_lastDevicePort;
    c.autoConnectLastDevice = m_autoConnectLastDevice;
    c.autoInstallCompanion = m_autoInstallCompanion;
    c.autoScreenOffOnMirror = m_autoScreenOffOnMirror;
    c.autoSyncClipboard = m_autoSyncClipboard;
    c.dexCalendarMode = m_dexCalendarMode.toStdString();
    c.preferH265 = m_preferH265; c.dexAppDpi = m_dexAppDpi;
    c.magicInputEnabled = m_magicInputEnabled; c.magicSensitivity = m_magicSensitivity; c.magicVolSlides = m_magicVolSlides;
    c.sensitiveClipboardGuard = m_sensitiveClipGuard; c.otpAutoClear60s = m_otpAutoClear60s;
    c.forwardNotifsToWindows = m_forwardNotifsToWin; c.widgetRefreshSec = m_widgetRefreshSec; c.mediaHotkeysEnabled = m_mediaHotkeys;
    c.onboardingCompleted = m_onboardingDone;

    bool ok = syncframe::transport::ConfigSyncManifest::saveAtomic(m_configPath.toUtf8().toStdString(), c);
    if (!ok) {
        emit diagnosticEvent(QStringLiteral("WARN: Failed to persist config.json at %1").arg(m_configPath));
    }
}

void AppState::rememberLastDevice(const QString& ip, int port) {
    QString cleanIp = ip.trimmed();
    if (cleanIp.isEmpty()) return;
    int cleanPort = (port > 0 && port <= 65535) ? port : 5555;
    if (m_lastDeviceIp == cleanIp && m_lastDevicePort == cleanPort) return;
    m_lastDeviceIp = cleanIp;
    m_lastDevicePort = cleanPort;
    emit devicePrefsChanged();
    saveConfigNow();
}

void AppState::setAutoConnectLastDevice(bool v) {
    if (m_autoConnectLastDevice == v) return;
    m_autoConnectLastDevice = v;
    emit devicePrefsChanged();
    saveConfigNow();
}

void AppState::setAutoInstallCompanion(bool v) {
    if (m_autoInstallCompanion == v) return;
    m_autoInstallCompanion = v;
    emit devicePrefsChanged();
    saveConfigNow();
}
void AppState::setAutoScreenOffOnMirror(bool v) {
    if (m_autoScreenOffOnMirror == v) return;
    m_autoScreenOffOnMirror = v;
    emit devicePrefsChanged();
    saveConfigNow();
}
void AppState::setAutoSyncClipboard(bool v) {
    if (m_autoSyncClipboard == v) return;
    m_autoSyncClipboard = v;
    emit devicePrefsChanged();
    saveConfigNow();
}
void AppState::setDexCalendarMode(const QString& mode) {
    QString n = (mode.compare(QStringLiteral("Gregorian"), Qt::CaseInsensitive) == 0)
        ? QStringLiteral("Gregorian") : QStringLiteral("Jalali");
    if (m_dexCalendarMode == n) return;
    m_dexCalendarMode = n;
    emit devicePrefsChanged();
    saveConfigNow();
}

void AppState::notifyDesktop(const QString& title, const QString& body) {
    Win32GlassHelper::showWindowsNotification(m_window, title, body);
}

void AppState::attachWindow(QWindow* w, const QString& rhi) {
    m_window = w;
    if (!rhi.isEmpty()) m_rhiBackend = rhi;
    registerGlassWindow(w, true);
    m_ramUsageMb = Win32GlassHelper::queryProcessRamMb();
    emit telemetryChanged();
}

void AppState::registerGlassWindow(QWindow* win, bool useAcrylic, bool resizable) {
    if (!win) return;
    bool exists = false;
    for (auto& entry : m_managedWindows) {
        if (entry.win == win) { entry.useAcrylic = useAcrylic; entry.resizable = resizable; exists = true; break; }
    }
    if (!exists) m_managedWindows.append(ManagedWin{QPointer<QWindow>(win), useAcrylic, resizable});
    Win32GlassHelper::applyNativeWindowStyle(win, useAcrylic && isLiquidGlass(), m_glassBlurLevel, resizable);
}

void AppState::refreshAllWindowBackdrops() {
    for (int i = m_managedWindows.size() - 1; i >= 0; --i) {
        if (m_managedWindows[i].win.isNull()) {
            m_managedWindows.removeAt(i);
            continue;
        }
        Win32GlassHelper::applyNativeWindowStyle(m_managedWindows[i].win.data(), m_managedWindows[i].useAcrylic && isLiquidGlass(), m_glassBlurLevel, m_managedWindows[i].resizable);
    }
}

void AppState::ensureDexWallpapersLoaded() {
    if (!m_thumbsLoaded) {
        preloadBuiltInThumbnails();
        m_thumbsLoaded = true;
    }
    if (!m_wallpapersLoaded) {
        selectBuiltInWallpaper(m_activeWallpaperKey);
        m_wallpapersLoaded = true;
    }
}

void AppState::releaseDexWallpapers() {
    if (!m_wallpapersLoaded || !m_provider) return;
    QImage tiny(2, 2, QImage::Format_RGBA8888); tiny.fill(Qt::black);
    QImage norm(2, 2, QImage::Format_RGBA8888); norm.fill(QColor(128, 128, 255, 255));
    QImage msk(2, 2, QImage::Format_RGBA8888);  msk.fill(QColor(0, 0, 0, 0));
    m_provider->setActiveTextures(tiny, norm, msk);
    m_wallpapersLoaded = false;
    ++m_wallpaperRevision;
    emit wallpaperChanged();
}

void AppState::setDesignMode(const QString& m) {
    QString n = (m.compare(QStringLiteral("Material3"), Qt::CaseInsensitive) == 0)
        ? QStringLiteral("Material3") : QStringLiteral("FrostyGlass");
    if (m_designMode == n) return;
    m_designMode = n;
    refreshAllWindowBackdrops();
    emit designModeChanged();
    saveConfigNow();
    scheduleThemeSync();
}

void AppState::setLanguage(const QString& l) {
    QString n = (l.compare(QStringLiteral("EN"), Qt::CaseInsensitive) == 0) ? QStringLiteral("EN") : QStringLiteral("FA");
    if (m_language == n) return;
    m_language = n;
    emit languageChanged();
    saveConfigNow();
    scheduleThemeSync();
}

int AppState::graphicsModeIndex() const {
    return (m_graphicsMode == QStringLiteral("Balanced")) ? 1 : ((m_graphicsMode == QStringLiteral("Low")) ? 2 : 0);
}

void AppState::setGraphicsMode(const QString& m) {
    QString n = QStringLiteral("High");
    if (m.compare(QStringLiteral("Balanced"), Qt::CaseInsensitive) == 0) n = QStringLiteral("Balanced");
    else if (m.compare(QStringLiteral("Low"), Qt::CaseInsensitive) == 0) n = QStringLiteral("Low");
    if (m_graphicsMode == n) return;
    m_graphicsMode = n;
    emit controlsChanged();
    scheduleSaveConfig();
    scheduleThemeSync();
}

void AppState::setGraphicsModeByIndex(int i) {
    setGraphicsMode(i == 1 ? QStringLiteral("Balanced") : (i == 2 ? QStringLiteral("Low") : QStringLiteral("High")));
}

void AppState::setGlassBlurLevel(double v) {
    double c = std::clamp(v, 0.0, 1.0);
    if (std::abs(m_glassBlurLevel - c) < 0.005) return;
    m_glassBlurLevel = c;
    refreshAllWindowBackdrops();
    emit controlsChanged();
    saveConfigNow();
}

void AppState::setLightIntensity(double v) { double c = std::clamp(v, 0.0, 1.5); if (std::abs(m_lightIntensity - c) < 0.005) return; m_lightIntensity = c; emit controlsChanged(); scheduleSaveConfig(); }
void AppState::setLightMotion(bool v) { if (m_lightMotion == v) return; m_lightMotion = v; emit controlsChanged(); scheduleSaveConfig(); }
void AppState::setFloorReflection(bool v) { if (m_floorReflection == v) return; m_floorReflection = v; emit controlsChanged(); scheduleSaveConfig(); }
void AppState::setWallpaperDim(double v) { double c = std::clamp(v, 0.0, 0.65); if (std::abs(m_wallpaperDim - c) < 0.005) return; m_wallpaperDim = c; emit controlsChanged(); scheduleSaveConfig(); }

void AppState::toggleDesignMode() {
    setDesignMode(isLiquidGlass() ? QStringLiteral("Material3") : QStringLiteral("FrostyGlass"));
    showToast(isRtl()
        ? (isLiquidGlass() ? QStringLiteral("فراستی گلس (Frosty Glass) فعال شد") : QStringLiteral("متریال ۳ اکسپرسیو (Material 3) فعال شد"))
        : (isLiquidGlass() ? QStringLiteral("Switched to Frosty Glass") : QStringLiteral("Switched to Material 3 Expressive")));
}

void AppState::toggleLanguage() { setLanguage(isRtl() ? QStringLiteral("EN") : QStringLiteral("FA")); }

void AppState::applyMonetSeed(const QString& p, const QString& s) {
    MonetPalette pal = MonetColorEngine::deriveDualTonePalette(p.toStdString(), s.toStdString());
    m_primaryColor = QColor(pal.primary.r, pal.primary.g, pal.primary.b);
    m_secondaryColor = QColor(pal.secondary.r, pal.secondary.g, pal.secondary.b);
    m_primaryHex = QString::fromStdString(pal.primaryHex);
    m_secondaryHex = QString::fromStdString(pal.secondaryHex);
    m_hueSeparationDeg = pal.hueSeparationDeg;
    emit paletteChanged();
    if (m_initialized) {
        saveConfigNow();
        scheduleThemeSync();
    }
}

QString AppState::resolveAssetPath(const QString& rel) const {
    for (const QString& c : { QDir(m_baseDir).filePath(rel), QDir(m_baseDir).filePath(QStringLiteral("../") + rel), QDir(m_baseDir).filePath(QStringLiteral("../../") + rel), QDir::current().filePath(rel) })
        if (QFileInfo::exists(c)) return c;
    return QDir(m_baseDir).filePath(rel);
}

void AppState::preloadBuiltInThumbnails() {
    if (!m_provider) return;
    struct ThumbJob { QString key; QString fullPath; };
    QList<ThumbJob> jobs = {
        {QStringLiteral("rostam"), resolveAssetPath(QStringLiteral("assets/wallpapers/dex_wp_rostam.sfwall"))},
        {QStringLiteral("rose"),   resolveAssetPath(QStringLiteral("assets/wallpapers/dex_wp_rose.sfwall"))},
        {QStringLiteral("owl"),    resolveAssetPath(QStringLiteral("assets/wallpapers/dex_wp_owl.sfwall"))},
        {QStringLiteral("logo"),   resolveAssetPath(QStringLiteral("assets/wallpapers/dex_wp_logo.sfwall"))}
    };
    std::thread([this, jobs]() {
        for (const auto& job : jobs) {
            SfwallPackage pkg; std::string err;
            if (SfwallLoader::loadFromFile(job.fullPath.toStdString(), pkg, err)) {
                QImage a;
                if (a.loadFromData(pkg.albedoBytes.data(), static_cast<int>(pkg.albedoBytes.size()))) {
                    QImage scaled = a.scaled(240, 135, Qt::KeepAspectRatioByExpanding, Qt::SmoothTransformation);
                    QMetaObject::invokeMethod(this, [this, k = job.key, scaled]() {
                        if (!m_provider) return;
                        m_provider->setThumbnail(k, scaled);
                        ++m_wallpaperRevision;
                        emit wallpaperChanged();
                    }, Qt::QueuedConnection);
                }
            }
        }
    }).detach();
}

void AppState::selectBuiltInWallpaper(const QString& key) {
    QString k = key.toLower(), rel;
    if (k == QStringLiteral("rose"))      rel = QStringLiteral("assets/wallpapers/dex_wp_rose.sfwall");
    else if (k == QStringLiteral("owl"))  rel = QStringLiteral("assets/wallpapers/dex_wp_owl.sfwall");
    else if (k == QStringLiteral("logo")) rel = QStringLiteral("assets/wallpapers/dex_wp_logo.sfwall");
    else { k = QStringLiteral("rostam");  rel = QStringLiteral("assets/wallpapers/dex_wp_rostam.sfwall"); }
    if (loadWallpaperPath(resolveAssetPath(rel), k)) {
        m_wallpapersLoaded = true;
        saveConfigNow();
    }
}

void AppState::browseAndImportWallpaper() {
    QString p = Win32GlassHelper::openWallpaperFileDialog(m_window);
    if (p.isEmpty()) return;
    if (loadWallpaperPath(p, QStringLiteral("custom"))) {
        m_wallpapersLoaded = true;
        showToast(isRtl() ? QStringLiteral("پس‌زمینه سفارشی با نقشه نرمال GPU بارگذاری شد") : QStringLiteral("Custom wallpaper loaded with live GPU normal map"));
    } else {
        showToast(isRtl() ? QStringLiteral("خطا در بارگذاری فایل پس‌زمینه") : QStringLiteral("Failed to load wallpaper file"));
    }
}

bool AppState::loadWallpaperPath(const QString& fp, const QString& keyLabel) {
    if (!m_provider || !QFileInfo::exists(fp)) return false;
    int targetW = 1920;
    if (QScreen* scr = QGuiApplication::primaryScreen()) targetW = std::clamp(static_cast<int>(std::lround(scr->size().width() * scr->devicePixelRatio())), 1920, 3840);
    if (fp.endsWith(QStringLiteral(".sfwall"), Qt::CaseInsensitive)) {
        SfwallPackage pkg; std::string err; if (!SfwallLoader::loadFromFile(fp.toStdString(), pkg, err)) return false;
        QImage a, n, m;
        if (!a.loadFromData(pkg.albedoBytes.data(), static_cast<int>(pkg.albedoBytes.size())) ||
            !n.loadFromData(pkg.normalBytes.data(), static_cast<int>(pkg.normalBytes.size())) ||
            !m.loadFromData(pkg.maskBytes.data(), static_cast<int>(pkg.maskBytes.size()))) return false;
        if (a.width() > targetW) a = a.scaledToWidth(targetW, Qt::SmoothTransformation);
        if (n.width() > 960) n = n.scaledToWidth(960, Qt::SmoothTransformation);
        if (m.width() > 960) m = m.scaledToWidth(960, Qt::SmoothTransformation);
        m_provider->setActiveTextures(a.convertToFormat(QImage::Format_RGBA8888), n.convertToFormat(QImage::Format_RGBA8888), m.convertToFormat(QImage::Format_RGBA8888));
        m_activeWallpaperKey = keyLabel; m_wallpaperName = QString::fromStdString(pkg.manifest.name);
        m_isSmoothGlass = pkg.manifest.isSmoothGlass; m_contactY = pkg.manifest.contactY; m_hasFloor = pkg.manifest.hasFloor; m_hasCrystalMaps = true;
        ++m_wallpaperRevision; emit wallpaperChanged(); return true;
    }
    QImage src(fp); if (src.isNull()) return false;
    if (src.width() > targetW) src = src.scaledToWidth(targetW, Qt::SmoothTransformation);
    QImage a = src.convertToFormat(QImage::Format_RGBA8888);
    QImage pr = (a.width() > 960) ? a.scaledToWidth(960, Qt::SmoothTransformation) : a;
    AutoCrystalMaps maps; bool isC = SfwallLoader::generateAutoMapsFromRgba(pr.constBits(), pr.width(), pr.height(), maps);
    QImage ni, mi;
    if (isC) { ni = QImage(maps.normalRgba.data(), maps.width, maps.height, maps.width * 4, QImage::Format_RGBA8888).copy(); mi = QImage(maps.maskRgba.data(), maps.width, maps.height, maps.width * 4, QImage::Format_RGBA8888).copy(); }
    else { ni = QImage(2, 2, QImage::Format_RGBA8888); ni.fill(QColor(128, 128, 255, 255)); mi = QImage(2, 2, QImage::Format_RGBA8888); mi.fill(QColor(0, 0, 0, 0)); }
    m_provider->setActiveTextures(a, ni, mi);
    m_activeWallpaperKey = keyLabel; m_wallpaperName = QFileInfo(fp).baseName();
    m_isSmoothGlass = isC ? maps.isSmoothGlass : false; m_contactY = isC ? maps.contactY : 0.90; m_hasFloor = isC ? maps.hasFloor : false; m_hasCrystalMaps = isC;
    ++m_wallpaperRevision; emit wallpaperChanged(); return true;
}

void AppState::copyAiWallpaperPrompt() {
    const QString pr = QStringLiteral("Studio macro 3D render of [YOUR SUBJECT], sculpted entirely from pure colorless cut diamond and clear optical crystal with sharp high-contrast internal obsidian reflections. Strictly achromatic silver, pure white specular highlights, and deep black refractive shadows (zero colored tint). Centered on a solid pitch-black #000000 void resting on a subtle glossy black mirror floor catching faint monochrome reflections directly beneath the base. Crisp studio rim lighting, zero fog, ultra-sharp 4K optical clarity, 16:9 widescreen desktop wallpaper with wide empty pure black margins, no text, no watermark.");
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(pr);
    showToast(isRtl() ? QStringLiteral("پرامپت 4K کریستالی کپی شد!") : QStringLiteral("4K Crystal AI Prompt copied!"));
}

void AppState::showToast(const QString& t) { m_statusToast = t; emit toastChanged(); m_toastTimer.start(); }
void AppState::recordFrameTick() { ++m_frameCounter; }

void AppState::quitApplication() {
    saveConfigNow();
    Win32GlassHelper::cleanupTrayNotification();
    QCoreApplication::quit();
}

} // namespace syncframe::core
