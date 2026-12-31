#pragma once

#include "VideoDecoder.hpp"
#include <QMutex>
#include <QQuickItem>
#include <QString>

namespace syncframe::video {

class MirrorVideoItem : public QQuickItem {
    Q_OBJECT
    Q_PROPERTY(QString channelId READ channelId WRITE setChannelId NOTIFY channelIdChanged)
    Q_PROPERTY(int videoWidth READ videoWidth NOTIFY videoDimensionsChanged)
    Q_PROPERTY(int videoHeight READ videoHeight NOTIFY videoDimensionsChanged)
    Q_PROPERTY(bool hasFrame READ hasFrame NOTIFY videoDimensionsChanged)

public:
    explicit MirrorVideoItem(QQuickItem* parent = nullptr);
    ~MirrorVideoItem() override;

    QString channelId() const { return m_channelId; }
    void setChannelId(const QString& id);

    void presentYuvFrame(const YuvVideoFrame& yuv);
    void clearFrame();

    int videoWidth() const { return m_videoW; }
    int videoHeight() const { return m_videoH; }
    bool hasFrame() const { return m_hasFrame; }

    static MirrorVideoItem* instanceForChannel(const QString& channelId);

signals:
    void channelIdChanged();
    void videoDimensionsChanged();

protected:
    QSGNode* updatePaintNode(QSGNode* oldNode, UpdatePaintNodeData* data) override;

private:
    void registerChannel(const QString& oldId, const QString& newId);

    QString m_channelId = QStringLiteral("mirror");
    mutable QMutex m_mutex;
    YuvVideoFrame m_pendingYuv;
    bool m_dirty = false;
    bool m_hasFrame = false;
    int m_videoW = 0;
    int m_videoH = 0;
};

} // namespace syncframe::video
