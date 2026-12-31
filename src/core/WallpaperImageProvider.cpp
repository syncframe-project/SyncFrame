#include "WallpaperImageProvider.hpp"

#include <QMutexLocker>

namespace syncframe::core {

WallpaperImageProvider::WallpaperImageProvider()
    : QQuickImageProvider(QQuickImageProvider::Image) {
    // Safe 2x2 black defaults before first wallpaper loads
    m_albedo = QImage(2, 2, QImage::Format_RGBA8888);
    m_albedo.fill(Qt::black);
    m_normal = QImage(2, 2, QImage::Format_RGBA8888);
    m_normal.fill(QColor(128, 128, 255, 255));
    m_mask = QImage(2, 2, QImage::Format_RGBA8888);
    m_mask.fill(QColor(0, 0, 0, 0));
}

void WallpaperImageProvider::setActiveTextures(const QImage& albedo, const QImage& normal, const QImage& mask) {
    QMutexLocker lock(&m_mutex);
    if (!albedo.isNull()) m_albedo = albedo;
    if (!normal.isNull()) m_normal = normal;
    if (!mask.isNull())   m_mask = mask;
}

void WallpaperImageProvider::setThumbnail(const QString& key, const QImage& thumb) {
    if (thumb.isNull()) return;
    QMutexLocker lock(&m_mutex);
    m_thumbs.insert(key.toLower(), thumb);
}

QImage WallpaperImageProvider::requestImage(const QString& id, QSize* size, const QSize& requestedSize) {
    QString cleanId = id;
    int qIdx = cleanId.indexOf('?');
    if (qIdx >= 0) cleanId = cleanId.left(qIdx);
    cleanId = cleanId.toLower();

    QImage img;
    {
        QMutexLocker lock(&m_mutex);
        if (cleanId == QStringLiteral("albedo"))      img = m_albedo;
        else if (cleanId == QStringLiteral("normal")) img = m_normal;
        else if (cleanId == QStringLiteral("mask"))   img = m_mask;
        else if (cleanId.startsWith(QStringLiteral("thumb_"))) {
            img = m_thumbs.value(cleanId.mid(6));
        }
    }

    if (img.isNull()) {
        img = QImage(2, 2, QImage::Format_RGBA8888);
        img.fill(Qt::black);
    }
    if (requestedSize.isValid() && requestedSize.width() > 0 && requestedSize.height() > 0) {
        img = img.scaled(requestedSize, Qt::KeepAspectRatioByExpanding, Qt::SmoothTransformation);
    }
    if (size) *size = img.size();
    return img;
}

} // namespace syncframe::core
