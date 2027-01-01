#include "WallpaperImageProvider.hpp"
#include <QMutexLocker>

namespace syncframe::core {

WallpaperImageProvider::WallpaperImageProvider() : QQuickImageProvider(QQuickImageProvider::Image) {
    m_albedo = QImage(2, 2, QImage::Format_RGBA8888); m_albedo.fill(Qt::black);
    m_normal = QImage(2, 2, QImage::Format_RGBA8888); m_normal.fill(QColor(128, 128, 255, 255));
    m_mask   = QImage(2, 2, QImage::Format_RGBA8888); m_mask.fill(QColor(0, 0, 0, 0));
    m_qr     = QImage(2, 2, QImage::Format_RGBA8888); m_qr.fill(Qt::white);
}

void WallpaperImageProvider::setActiveTextures(const QImage& a, const QImage& n, const QImage& m) {
    QMutexLocker lk(&m_mutex);
    if (!a.isNull()) m_albedo = a;
    if (!n.isNull()) m_normal = n;
    if (!m.isNull()) m_mask = m;
}
void WallpaperImageProvider::setThumbnail(const QString& k, const QImage& t) { if (t.isNull()) return; QMutexLocker lk(&m_mutex); m_thumbs.insert(k.toLower(), t); }
void WallpaperImageProvider::setQrImage(const QImage& qr) { if (qr.isNull()) return; QMutexLocker lk(&m_mutex); m_qr = qr; }
void WallpaperImageProvider::setAudioCoverImage(const QImage& cover) { QMutexLocker lk(&m_mutex); m_audioCover = cover; }
void WallpaperImageProvider::setWidgetPreview(const QString& key, const QImage& img) { if (img.isNull()) return; QMutexLocker lk(&m_mutex); m_widgetPreviews.insert(key.toLower(), img); }

QImage WallpaperImageProvider::requestImage(const QString& id, QSize* size, const QSize& req) {
    QString cid = id; int qi = cid.indexOf('?'); if (qi >= 0) cid = cid.left(qi); cid = cid.toLower();
    QImage img;
    {
        QMutexLocker lk(&m_mutex);
        if (cid == QStringLiteral("albedo")) img = m_albedo;
        else if (cid == QStringLiteral("normal")) img = m_normal;
        else if (cid == QStringLiteral("mask")) img = m_mask;
        else if (cid == QStringLiteral("qr")) img = m_qr;
        else if (cid == QStringLiteral("audiocover")) img = m_audioCover;
        else if (cid.startsWith(QStringLiteral("thumb_"))) img = m_thumbs.value(cid.mid(6));
        else if (cid.startsWith(QStringLiteral("wprev_"))) img = m_widgetPreviews.value(cid.mid(6));
    }
    if (img.isNull()) { img = QImage(2, 2, QImage::Format_RGBA8888); img.fill(Qt::black); }
    if (req.isValid() && req.width() > 0 && req.height() > 0) img = img.scaled(req, Qt::KeepAspectRatioByExpanding, Qt::SmoothTransformation);
    if (size) *size = img.size();
    return img;
}

} // namespace syncframe::core
