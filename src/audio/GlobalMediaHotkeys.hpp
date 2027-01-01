#pragma once
#include <QAbstractNativeEventFilter>
#include <QObject>

namespace syncframe::audio {

#if QT_VERSION >= QT_VERSION_CHECK(6, 0, 0)
using NativeEventResultPtr = qintptr*;
#else
using NativeEventResultPtr = long*;
#endif

class GlobalMediaHotkeys : public QObject, public QAbstractNativeEventFilter {
    Q_OBJECT
public:
    explicit GlobalMediaHotkeys(QObject* parent = nullptr);
    ~GlobalMediaHotkeys() override;

    void setEnabled(bool enabled);
    bool isEnabled() const { return m_enabled; }

    bool nativeEventFilter(const QByteArray& eventType, void* message, NativeEventResultPtr result) override;

signals:
    void playPausePressed();
    void nextPressed();
    void prevPressed();

private:
    void registerKeys();
    void unregisterKeys();
    bool m_enabled = false;
    bool m_registered = false;
};

} // namespace syncframe::audio
