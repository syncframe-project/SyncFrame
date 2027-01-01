#include "MirrorVideoItem.hpp"

#include <QHash>
#include <QMetaObject>
#include <QMutexLocker>
#include <QQuickWindow>
#include <QSGSimpleTextureNode>
#include <QSGTexture>
#include <algorithm>

namespace syncframe::video {

namespace {
QMutex gRegistryMutex;
QHash<QString, MirrorVideoItem*> gChannelRegistry;
} // namespace

MirrorVideoItem::MirrorVideoItem(QQuickItem* parent) : QQuickItem(parent) {
    setFlag(ItemHasContents, true);
    registerChannel(QString(), m_channelId);
}

MirrorVideoItem::~MirrorVideoItem() {
    QMutexLocker lk(&gRegistryMutex);
    if (gChannelRegistry.value(m_channelId) == this) gChannelRegistry.remove(m_channelId);
}

void MirrorVideoItem::registerChannel(const QString& oldId, const QString& newId) {
    QMutexLocker lk(&gRegistryMutex);
    if (!oldId.isEmpty() && gChannelRegistry.value(oldId) == this) gChannelRegistry.remove(oldId);
    if (!newId.isEmpty()) gChannelRegistry.insert(newId, this);
}

void MirrorVideoItem::setChannelId(const QString& id) {
    if (m_channelId == id) return;
    QString prev = m_channelId;
    m_channelId = id;
    registerChannel(prev, m_channelId);
    emit channelIdChanged();
}

MirrorVideoItem* MirrorVideoItem::instanceForChannel(const QString& channelId) {
    QMutexLocker lk(&gRegistryMutex);
    return gChannelRegistry.value(channelId, nullptr);
}

void MirrorVideoItem::presentFrame(const QImage& rgbaFrame) {
    if (rgbaFrame.isNull()) return;
    bool dimChanged = false;
    {
        QMutexLocker lk(&m_mutex);
        m_pendingFrame = rgbaFrame;
        m_dirty = true;
        if (m_videoW != rgbaFrame.width() || m_videoH != rgbaFrame.height() || !m_hasFrame) {
            m_videoW = rgbaFrame.width();
            m_videoH = rgbaFrame.height();
            m_hasFrame = true;
            dimChanged = true;
        }
    }
    if (dimChanged) emit videoDimensionsChanged();
    update();
}

void MirrorVideoItem::presentFrameThreadSafe(const QImage& rgbaFrame) {
    if (rgbaFrame.isNull()) return;
    bool dimChanged = false;
    {
        QMutexLocker lk(&m_mutex);
        m_pendingFrame = rgbaFrame;
        m_dirty = true;
        if (m_videoW != rgbaFrame.width() || m_videoH != rgbaFrame.height() || !m_hasFrame) {
            m_videoW = rgbaFrame.width();
            m_videoH = rgbaFrame.height();
            m_hasFrame = true;
            dimChanged = true;
        }
    }
    if (!m_updateScheduled.exchange(true) || dimChanged) {
        QMetaObject::invokeMethod(this, [this, dimChanged]() {
            m_updateScheduled.store(false);
            if (dimChanged) emit videoDimensionsChanged();
            update();
        }, Qt::QueuedConnection);
    }
}

void MirrorVideoItem::clearFrame() {
    {
        QMutexLocker lk(&m_mutex);
        m_pendingFrame = QImage();
        m_dirty = true;
        m_hasFrame = false;
        m_videoW = 0;
        m_videoH = 0;
    }
    emit videoDimensionsChanged();
    update();
}

QSGNode* MirrorVideoItem::updatePaintNode(QSGNode* oldNode, UpdatePaintNodeData*) {
    auto* node = static_cast<QSGSimpleTextureNode*>(oldNode);

    QImage imgCopy;
    bool dirty = false;
    {
        QMutexLocker lk(&m_mutex);
        if (m_dirty) {
            imgCopy = m_pendingFrame;
            m_dirty = false;
            dirty = true;
        }
    }

    if (!m_hasFrame || width() <= 1 || height() <= 1) {
        delete node;
        return nullptr;
    }

    if (!node) {
        node = new QSGSimpleTextureNode();
        node->setOwnsTexture(true);
        node->setFiltering(QSGTexture::Linear);
    }

    if (dirty && !imgCopy.isNull() && window()) {
        QSGTexture* tex = window()->createTextureFromImage(imgCopy, QQuickWindow::TextureIsOpaque);
        if (tex) node->setTexture(tex);
    }

    if (!node->texture()) {
        delete node;
        return nullptr;
    }

    double vw = std::max(1.0, static_cast<double>(m_videoW));
    double vh = std::max(1.0, static_cast<double>(m_videoH));
    double scale = std::min(width() / vw, height() / vh);
    double rw = vw * scale;
    double rh = vh * scale;
    node->setRect(QRectF((width() - rw) * 0.5, (height() - rh) * 0.5, rw, rh));
    return node;
}

} // namespace syncframe::video
