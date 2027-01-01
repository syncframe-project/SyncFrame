#pragma once
#include <QHash>
#include <QImage>
#include <QMutex>
#include <QQuickImageProvider>
#include <QString>

namespace syncframe::core {
class WallpaperImageProvider : public QQuickImageProvider {
public:
    WallpaperImageProvider();
    void setActiveTextures(const QImage& albedo, const QImage& normal, const QImage& mask);
    void setThumbnail(const QString& key, const QImage& thumb);
    void setQrImage(const QImage& qr);
    void setAudioCoverImage(const QImage& cover);
    void setWidgetPreview(const QString& key, const QImage& img);
    QImage requestImage(const QString& id, QSize* size, const QSize& requestedSize) override;
private:
    mutable QMutex m_mutex;
    QImage m_albedo, m_normal, m_mask, m_qr;
    QImage m_audioCover;
    QHash<QString, QImage> m_thumbs;
    QHash<QString, QImage> m_widgetPreviews;
};
} // namespace syncframe::core
