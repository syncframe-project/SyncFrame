#pragma once
#include "MdnsPacket.hpp"
#include <QHostAddress>
#include <QObject>
#include <QTimer>
#include <QUdpSocket>

namespace syncframe::transport {
class MdnsDiscovery : public QObject {
    Q_OBJECT
public:
    explicit MdnsDiscovery(QObject* parent = nullptr);
    ~MdnsDiscovery() override;
    void start();
    void stop();
    void sendQueryNow();
    bool isRunning() const { return m_running; }
signals:
    void serviceDiscovered(const QString& instanceName, const QString& serviceType, const QString& ipv4, int port, const QString& txtSummary);
private slots:
    void onReadyRead();
private:
    QUdpSocket m_socket;
    QTimer m_queryTimer;
    bool m_running = false;
};
} // namespace syncframe::transport
