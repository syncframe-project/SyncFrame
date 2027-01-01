#pragma once

#include <QImage>
#include <QMutex>
#include <QQuickItem>
#include <QString>
#include <atomic>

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

    void presentFrame(const QImage& rgbaFrame);
    // Lock-free coalescing push callable from background decode threads (ZERO Qt event-queue QImage pileup!)
    void presentFrameThreadSafe(const QImage& rgbaFrame);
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
    QImage m_pendingFrame;
    bool m_dirty = false;
    bool m_hasFrame = false;
    int m_videoW = 0;
    int m_videoH = 0;
    std::atomic<bool> m_updateScheduled{false};
};

} // namespace syncframe::video
