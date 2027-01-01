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
    QImage requestImage(const QString& id, QSize* size, const QSize& requestedSize) override;
private:
    mutable QMutex m_mutex;
    QImage m_albedo, m_normal, m_mask, m_qr;
    QHash<QString, QImage> m_thumbs;
};
} // namespace syncframe::core
