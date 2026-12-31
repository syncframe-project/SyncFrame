#include "MdnsDiscovery.hpp"
#include <QNetworkInterface>

namespace syncframe::transport {
namespace {
const QHostAddress kMdnsGroup(QStringLiteral("224.0.0.251"));
constexpr quint16 kMdnsPort = 5353;
}
MdnsDiscovery::MdnsDiscovery(QObject* parent) : QObject(parent) {
    connect(&m_socket, &QUdpSocket::readyRead, this, &MdnsDiscovery::onReadyRead);
    m_queryTimer.setInterval(4500);
    connect(&m_queryTimer, &QTimer::timeout, this, &MdnsDiscovery::sendQueryNow);
}
MdnsDiscovery::~MdnsDiscovery() { stop(); }
void MdnsDiscovery::start() {
    if (m_running) return;
    if (!m_socket.bind(QHostAddress::AnyIPv4, kMdnsPort, QUdpSocket::ShareAddress | QUdpSocket::ReuseAddressHint)) {
        m_socket.bind(QHostAddress::AnyIPv4, 0, QUdpSocket::ShareAddress);
    }
    for (const QNetworkInterface& iface : QNetworkInterface::allInterfaces()) {
        if ((iface.flags() & QNetworkInterface::IsUp) && (iface.flags() & QNetworkInterface::IsRunning) &&
            !(iface.flags() & QNetworkInterface::IsLoopBack) && (iface.flags() & QNetworkInterface::CanMulticast)) {
            m_socket.joinMulticastGroup(kMdnsGroup, iface);
        }
    }
    m_running = true; sendQueryNow(); m_queryTimer.start();
}
void MdnsDiscovery::stop() { if (!m_running) return; m_queryTimer.stop(); m_socket.close(); m_running = false; }
void MdnsDiscovery::sendQueryNow() {
    if (!m_running) return;
    auto q = MdnsPacket::buildPtrQuery({"_adb-tls-connect._tcp.local", "_adb-tls-pairing._tcp.local", "_syncframe._tcp.local"});
    m_socket.writeDatagram(reinterpret_cast<const char*>(q.data()), static_cast<qint64>(q.size()), kMdnsGroup, kMdnsPort);
}
void MdnsDiscovery::onReadyRead() {
    while (m_socket.hasPendingDatagrams()) {
        QByteArray dg; dg.resize(static_cast<int>(m_socket.pendingDatagramSize()));
        QHostAddress sender; quint16 sp = 0; m_socket.readDatagram(dg.data(), dg.size(), &sender, &sp);
        QString sip = sender.toString(); if (sip.startsWith(QStringLiteral("::ffff:"))) sip = sip.mid(7);
        for (const auto& s : MdnsPacket::parseResponse(reinterpret_cast<const uint8_t*>(dg.constData()), static_cast<size_t>(dg.size()), sip.toStdString())) {
            QString st = QString::fromStdString(s.serviceType);
            if (st.contains(QStringLiteral("_adb-tls-"), Qt::CaseInsensitive) || st.contains(QStringLiteral("_syncframe"), Qt::CaseInsensitive)) {
                emit serviceDiscovered(QString::fromStdString(s.instanceName), st, QString::fromStdString(s.ipv4), static_cast<int>(s.port), QString::fromStdString(s.txtSummary));
            }
        }
    }
}
} // namespace syncframe::transport
