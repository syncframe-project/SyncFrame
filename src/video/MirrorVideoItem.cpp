#include "MirrorVideoItem.hpp"

#include <QByteArray>
#include <QHash>
#include <QMatrix4x4>
#include <QRectF>
#include <QSGRendererInterface>
#include <QMutexLocker>
#include <QQuickWindow>
#include <QSGGeometry>
#include <QSGGeometryNode>
#include <QSGMaterial>
#include <QSGMaterialShader>
#include <QSGTexture>
#include <algorithm>
#include <cstring>

namespace syncframe::video {

namespace {
QMutex gRegistryMutex;
QHash<QString, MirrorVideoItem*> gChannelRegistry;

#if QT_VERSION >= QT_VERSION_CHECK(6, 0, 0)
class YuvVideoMaterial;

class YuvVideoMaterialShader : public QSGMaterialShader {
public:
    YuvVideoMaterialShader() {
        setShaderFileName(VertexStage, QStringLiteral(":/shaders/video_yuv.vert.qsb"));
        setShaderFileName(FragmentStage, QStringLiteral(":/shaders/video_yuv.frag.qsb"));
    }

    bool updateUniformData(RenderState& state, QSGMaterial*, QSGMaterial*) override {
        bool changed = false;
        QByteArray* buf = state.uniformData();
        if (state.isMatrixDirty()) {
            const QMatrix4x4 m = state.combinedMatrix();
            std::memcpy(buf->data(), m.constData(), 64);
            changed = true;
        }
        if (state.isOpacityDirty()) {
            const float op = state.opacity();
            std::memcpy(buf->data() + 64, &op, 4);
            changed = true;
        }
        return changed;
    }

    void updateSampledImage(RenderState& state, int binding, QSGTexture** texture,
                            QSGMaterial* newMaterial, QSGMaterial*) override;
};

class YuvVideoMaterial : public QSGMaterial {
public:
    QSGTexture* texY = nullptr;
    QSGTexture* texU = nullptr;
    QSGTexture* texV = nullptr;

    ~YuvVideoMaterial() override {
        delete texY;
        delete texU;
        delete texV;
    }

    void setTextures(QSGTexture* y, QSGTexture* u, QSGTexture* v) {
        delete texY; delete texU; delete texV;
        texY = y; texU = u; texV = v;
        if (texY) texY->setFiltering(QSGTexture::Linear);
        if (texU) texU->setFiltering(QSGTexture::Linear);
        if (texV) texV->setFiltering(QSGTexture::Linear);
    }

    QSGMaterialType* type() const override {
        static QSGMaterialType t;
        return &t;
    }

    QSGMaterialShader* createShader(QSGRendererInterface::RenderMode) const override {
        return new YuvVideoMaterialShader();
    }

    int compare(const QSGMaterial* other) const override {
        const auto* o = static_cast<const YuvVideoMaterial*>(other);
        if (texY == o->texY && texU == o->texU && texV == o->texV) return 0;
        return (texY < o->texY) ? -1 : 1;
    }
};

void YuvVideoMaterialShader::updateSampledImage(RenderState& state, int binding, QSGTexture** texture,
                                                QSGMaterial* newMaterial, QSGMaterial*) {
    auto* mat = static_cast<YuvVideoMaterial*>(newMaterial);
    QSGTexture* t = nullptr;
    if (binding == 1)      t = mat->texY;
    else if (binding == 2) t = mat->texU;
    else if (binding == 3) t = mat->texV;
    if (t) {
        t->commitTextureOperations(state.rhi(), state.resourceUpdateBatch());
        *texture = t;
    }
}
#endif
} // namespace

MirrorVideoItem::MirrorVideoItem(QQuickItem* parent) : QQuickItem(parent) {
    setFlag(ItemHasContents, true);
    registerChannel(QString(), m_channelId);
}

MirrorVideoItem::~MirrorVideoItem() {
    QMutexLocker lk(&gRegistryMutex);
    if (gChannelRegistry.value(m_channelId) == this) {
        gChannelRegistry.remove(m_channelId);
    }
}

void MirrorVideoItem::registerChannel(const QString& oldId, const QString& newId) {
    QMutexLocker lk(&gRegistryMutex);
    if (!oldId.isEmpty() && gChannelRegistry.value(oldId) == this) {
        gChannelRegistry.remove(oldId);
    }
    if (!newId.isEmpty()) {
        gChannelRegistry.insert(newId, this);
    }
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

void MirrorVideoItem::presentYuvFrame(const YuvVideoFrame& yuv) {
    if (!yuv.isValid()) return;
    bool dimChanged = false;
    {
        QMutexLocker lk(&m_mutex);
        m_pendingYuv = yuv;
        m_dirty = true;
        if (m_videoW != yuv.width || m_videoH != yuv.height || !m_hasFrame) {
            m_videoW = yuv.width;
            m_videoH = yuv.height;
            m_hasFrame = true;
            dimChanged = true;
        }
    }
    if (dimChanged) emit videoDimensionsChanged();
    update();
}

void MirrorVideoItem::clearFrame() {
    {
        QMutexLocker lk(&m_mutex);
        m_pendingYuv = YuvVideoFrame{};
        m_dirty = true;
        m_hasFrame = false;
        m_videoW = 0;
        m_videoH = 0;
    }
    emit videoDimensionsChanged();
    update();
}

QSGNode* MirrorVideoItem::updatePaintNode(QSGNode* oldNode, UpdatePaintNodeData*) {
#if QT_VERSION >= QT_VERSION_CHECK(6, 0, 0)
    auto* node = static_cast<QSGGeometryNode*>(oldNode);

    YuvVideoFrame yuvCopy;
    bool dirty = false;
    {
        QMutexLocker lk(&m_mutex);
        if (m_dirty) {
            yuvCopy = m_pendingYuv;
            m_dirty = false;
            dirty = true;
        }
    }

    if (!m_hasFrame || width() <= 1 || height() <= 1) {
        delete node;
        return nullptr;
    }

    if (!node) {
        node = new QSGGeometryNode();
        auto* geom = new QSGGeometry(QSGGeometry::defaultAttributes_TexturedPoint2D(), 4);
        geom->setDrawingMode(QSGGeometry::DrawTriangleStrip);
        node->setGeometry(geom);
        node->setFlag(QSGNode::OwnsGeometry);
        node->setMaterial(new YuvVideoMaterial());
        node->setFlag(QSGNode::OwnsMaterial);
    }

    auto* mat = static_cast<YuvVideoMaterial*>(node->material());
    if (dirty && yuvCopy.isValid() && window()) {
        QSGTexture* tY = window()->createTextureFromImage(yuvCopy.planeY);
        QSGTexture* tU = window()->createTextureFromImage(yuvCopy.planeU);
        QSGTexture* tV = window()->createTextureFromImage(yuvCopy.planeV);
        if (tY && tU && tV) {
            mat->setTextures(tY, tU, tV);
            node->markDirty(QSGNode::DirtyMaterial);
        } else {
            delete tY; delete tU; delete tV;
        }
    }

    if (!mat->texY || !mat->texU || !mat->texV) {
        delete node;
        return nullptr;
    }

    double vw = std::max(1.0, static_cast<double>(m_videoW));
    double vh = std::max(1.0, static_cast<double>(m_videoH));
    double scale = std::min(width() / vw, height() / vh);
    double rw = vw * scale;
    double rh = vh * scale;
    QRectF rect((width() - rw) * 0.5, (height() - rh) * 0.5, rw, rh);

    QSGGeometry::updateTexturedRectGeometry(node->geometry(), rect, QRectF(0.0, 0.0, 1.0, 1.0));
    node->markDirty(QSGNode::DirtyGeometry);
    return node;
#else
    Q_UNUSED(oldNode);
    return nullptr;
#endif
}

} // namespace syncframe::video
