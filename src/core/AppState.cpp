#include "AppState.hpp"
#include "SfwallLoader.hpp"
#include "Win32GlassHelper.hpp"

#include <QClipboard>
#include <QDir>
#include <QFileInfo>
#include <QGuiApplication>
#include <QImage>
#include <algorithm>
#include <cmath>

namespace syncframe::core {

AppState::AppState(WallpaperImageProvider* provider, const QString& appBaseDir, QObject* parent)
    : QObject(parent), m_provider(provider), m_baseDir(appBaseDir) {
    applyMonetSeed(QStringLiteral("#F72585"), QStringLiteral("#7209B7"));

    preloadBuiltInThumbnails();
    selectBuiltInWallpaper(QStringLiteral("rostam"));

    m_fpsClock.start();
    m_telemetryTimer.setInterval(1000);
    connect(&m_telemetryTimer, &QTimer::timeout, this, [this]() {
        m_ramUsageMb = Win32GlassHelper::queryProcessRamMb();
        qint64 elapsedMs = m_fpsClock.restart();
        if (elapsedMs > 0) {
            m_fps = static_cast<int>(std::lround((static_cast<double>(m_frameCounter) * 1000.0) / static_cast<double>(elapsedMs)));
        }
        m_frameCounter = 0;
        emit telemetryChanged();
    });
    m_telemetryTimer.start();

    m_toastTimer.setSingleShot(true);
    m_toastTimer.setInterval(3200);
    connect(&m_toastTimer, &QTimer::timeout, this, [this]() {
        m_statusToast.clear();
        emit toastChanged();
    });
}

void AppState::attachWindow(QWindow* window, const QString& rhiName) {
    m_window = window;
    if (!rhiName.isEmpty()) {
        m_rhiBackend = rhiName;
    }
    Win32GlassHelper::applyNativeWindowStyle(window);
    m_ramUsageMb = Win32GlassHelper::queryProcessRamMb();
    emit telemetryChanged();
}

void AppState::setDesignMode(const QString& mode) {
    QString normalized = (mode.compare(QStringLiteral("Material3"), Qt::CaseInsensitive) == 0)
        ? QStringLiteral("Material3")
        : QStringLiteral("LiquidGlass");
    if (m_designMode == normalized) return;
    m_designMode = normalized;
    emit designModeChanged();
}

void AppState::setLanguage(const QString& lang) {
    QString normalized = (lang.compare(QStringLiteral("EN"), Qt::CaseInsensitive) == 0)
        ? QStringLiteral("EN")
        : QStringLiteral("FA");
    if (m_language == normalized) return;
    m_language = normalized;
    emit languageChanged();
}

void AppState::setReduceMotion(bool v) {
    if (m_reduceMotion == v) return;
    m_reduceMotion = v;
    emit controlsChanged();
}

void AppState::setLightIntensity(double v) {
    double clamped = std::clamp(v, 0.0, 1.5);
    if (std::abs(m_lightIntensity - clamped) < 0.005) return;
    m_lightIntensity = clamped;
    emit controlsChanged();
}

void AppState::setLightMotion(bool v) {
    if (m_lightMotion == v) return;
    m_lightMotion = v;
    emit controlsChanged();
}

void AppState::setFloorReflection(bool v) {
    if (m_floorReflection == v) return;
    m_floorReflection = v;
    emit controlsChanged();
}

void AppState::setWallpaperDim(double v) {
    double clamped = std::clamp(v, 0.0, 0.65);
    if (std::abs(m_wallpaperDim - clamped) < 0.005) return;
    m_wallpaperDim = clamped;
    emit controlsChanged();
}

void AppState::toggleDesignMode() {
    setDesignMode(isLiquidGlass() ? QStringLiteral("Material3") : QStringLiteral("LiquidGlass"));
    showToast(isRtl()
        ? (isLiquidGlass() ? QStringLiteral("حالت شیشه مایع (Liquid Glass GPU) فعال شد") : QStringLiteral("حالت Material 3 Expressive فعال شد"))
        : (isLiquidGlass() ? QStringLiteral("Switched to GPU Liquid Glass") : QStringLiteral("Switched to Material 3 Expressive")));
}

void AppState::toggleLanguage() {
    setLanguage(isRtl() ? QStringLiteral("EN") : QStringLiteral("FA"));
}

void AppState::applyMonetSeed(const QString& primaryHex, const QString& secondaryHex) {
    MonetPalette pal = MonetColorEngine::deriveDualTonePalette(primaryHex.toStdString(), secondaryHex.toStdString());
    m_primaryColor = QColor(pal.primary.r, pal.primary.g, pal.primary.b);
    m_secondaryColor = QColor(pal.secondary.r, pal.secondary.g, pal.secondary.b);
    m_primaryHex = QString::fromStdString(pal.primaryHex);
    m_secondaryHex = QString::fromStdString(pal.secondaryHex);
    m_hueSeparationDeg = pal.hueSeparationDeg;
    emit paletteChanged();
}

QString AppState::resolveAssetPath(const QString& relPath) const {
    const QStringList candidates = {
        QDir(m_baseDir).filePath(relPath),
        QDir(m_baseDir).filePath(QStringLiteral("../") + relPath),
        QDir(m_baseDir).filePath(QStringLiteral("../../") + relPath),
        QDir::current().filePath(relPath)
    };
    for (const QString& c : candidates) {
        if (QFileInfo::exists(c)) return c;
    }
    return candidates.first();
}

void AppState::preloadBuiltInThumbnails() {
    if (!m_provider) return;
    const QList<QPair<QString, QString>> items = {
        {QStringLiteral("rostam"), QStringLiteral("assets/wallpapers/dex_wp_rostam.sfwall")},
        {QStringLiteral("rose"),   QStringLiteral("assets/wallpapers/dex_wp_rose.sfwall")},
        {QStringLiteral("owl"),    QStringLiteral("assets/wallpapers/dex_wp_owl.sfwall")},
        {QStringLiteral("logo"),   QStringLiteral("assets/wallpapers/dex_wp_logo.sfwall")},
    };
    for (const auto& pair : items) {
        SfwallPackage pkg;
        std::string err;
        if (SfwallLoader::loadFromFile(resolveAssetPath(pair.second).toStdString(), pkg, err)) {
            QImage albedo;
            if (albedo.loadFromData(pkg.albedoBytes.data(), static_cast<int>(pkg.albedoBytes.size()))) {
                m_provider->setThumbnail(pair.first, albedo.scaled(320, 180, Qt::KeepAspectRatioByExpanding, Qt::SmoothTransformation));
            }
        }
    }
}

void AppState::selectBuiltInWallpaper(const QString& key) {
    QString k = key.toLower();
    QString rel;
    if (k == QStringLiteral("rose"))        rel = QStringLiteral("assets/wallpapers/dex_wp_rose.sfwall");
    else if (k == QStringLiteral("owl"))    rel = QStringLiteral("assets/wallpapers/dex_wp_owl.sfwall");
    else if (k == QStringLiteral("logo"))   rel = QStringLiteral("assets/wallpapers/dex_wp_logo.sfwall");
    else { k = QStringLiteral("rostam");    rel = QStringLiteral("assets/wallpapers/dex_wp_rostam.sfwall"); }

    loadWallpaperPath(resolveAssetPath(rel), k);
}

void AppState::browseAndImportWallpaper() {
    QString picked = Win32GlassHelper::openWallpaperFileDialog(m_window);
    if (picked.isEmpty()) return;
    if (loadWallpaperPath(picked, QStringLiteral("custom"))) {
        showToast(isRtl()
            ? QStringLiteral("پس‌زمینه سفارشی با نقشه نرمال GPU بارگذاری شد")
            : QStringLiteral("Custom wallpaper loaded with live GPU normal map"));
    } else {
        showToast(isRtl()
            ? QStringLiteral("خطا در بارگذاری فایل پس‌زمینه")
            : QStringLiteral("Failed to load wallpaper file"));
    }
}

bool AppState::loadWallpaperPath(const QString& filePath, const QString& keyLabel) {
    if (!m_provider || !QFileInfo::exists(filePath)) return false;

    if (filePath.endsWith(QStringLiteral(".sfwall"), Qt::CaseInsensitive)) {
        SfwallPackage pkg;
        std::string err;
        if (!SfwallLoader::loadFromFile(filePath.toStdString(), pkg, err)) return false;

        QImage albedo, normal, mask;
        if (!albedo.loadFromData(pkg.albedoBytes.data(), static_cast<int>(pkg.albedoBytes.size()))) return false;
        if (!normal.loadFromData(pkg.normalBytes.data(), static_cast<int>(pkg.normalBytes.size()))) return false;
        if (!mask.loadFromData(pkg.maskBytes.data(), static_cast<int>(pkg.maskBytes.size()))) return false;

        m_provider->setActiveTextures(
            albedo.convertToFormat(QImage::Format_RGBA8888),
            normal.convertToFormat(QImage::Format_RGBA8888),
            mask.convertToFormat(QImage::Format_RGBA8888)
        );
        m_activeWallpaperKey = keyLabel;
        m_wallpaperName = QString::fromStdString(pkg.manifest.name);
        m_isSmoothGlass = pkg.manifest.isSmoothGlass;
        m_contactY = pkg.manifest.contactY;
        m_hasFloor = pkg.manifest.hasFloor;
        m_hasCrystalMaps = true;
        ++m_wallpaperRevision;
        emit wallpaperChanged();
        return true;
    }

    QImage src(filePath);
    if (src.isNull()) return false;

    QImage albedoRgba = src.convertToFormat(QImage::Format_RGBA8888);
    QImage proc = (albedoRgba.width() > 1280)
        ? albedoRgba.scaledToWidth(1280, Qt::SmoothTransformation)
        : albedoRgba;

    AutoCrystalMaps maps;
    bool isCrystal = SfwallLoader::generateAutoMapsFromRgba(proc.constBits(), proc.width(), proc.height(), maps);
    QImage normalImg, maskImg;
    if (isCrystal) {
        normalImg = QImage(maps.normalRgba.data(), maps.width, maps.height, maps.width * 4, QImage::Format_RGBA8888).copy();
        maskImg   = QImage(maps.maskRgba.data(), maps.width, maps.height, maps.width * 4, QImage::Format_RGBA8888).copy();
    } else {
        normalImg = QImage(2, 2, QImage::Format_RGBA8888); normalImg.fill(QColor(128, 128, 255, 255));
        maskImg   = QImage(2, 2, QImage::Format_RGBA8888); maskImg.fill(QColor(0, 0, 0, 0));
    }

    m_provider->setActiveTextures(albedoRgba, normalImg, maskImg);
    m_activeWallpaperKey = keyLabel;
    m_wallpaperName = QFileInfo(filePath).baseName();
    m_isSmoothGlass = isCrystal ? maps.isSmoothGlass : false;
    m_contactY = isCrystal ? maps.contactY : 0.90;
    m_hasFloor = isCrystal ? maps.hasFloor : false;
    m_hasCrystalMaps = isCrystal;
    ++m_wallpaperRevision;
    emit wallpaperChanged();
    return true;
}

void AppState::copyAiWallpaperPrompt() {
    const QString prompt = QStringLiteral(
        "Studio macro 3D render of [YOUR SUBJECT], sculpted entirely from pure colorless cut diamond "
        "and clear optical crystal with sharp high-contrast internal obsidian reflections. Strictly "
        "achromatic silver, pure white specular highlights, and deep black refractive shadows (zero "
        "colored tint, zero gold, pink, or blue cast). Centered on a solid pitch-black #000000 void "
        "resting on a subtle glossy black mirror floor catching faint monochrome reflections directly "
        "beneath the base. Crisp studio rim lighting, zero background noise, zero fog, ultra-sharp 4K "
        "optical clarity, 16:9 widescreen desktop wallpaper with wide empty pure black margins on the "
        "left, right, and top for desktop icons, no text, no watermark."
    );
    if (QClipboard* cb = QGuiApplication::clipboard()) {
        cb->setText(prompt);
    }
    showToast(isRtl()
        ? QStringLiteral("پرامپت 4K کریستالی کپی شد! [YOUR SUBJECT] را به سوژه دلخواه تغییر بده.")
        : QStringLiteral("4K Crystal AI Prompt copied! Replace [YOUR SUBJECT] and generate."));
}

void AppState::showToast(const QString& text) {
    m_statusToast = text;
    emit toastChanged();
    m_toastTimer.start();
}

void AppState::recordFrameTick() {
    ++m_frameCounter;
}

} // namespace syncframe::core
