#include "ConnectivityController.hpp"
#include "QrCodeEncoder.hpp"
#include "../security/PrivacyMasker.hpp"
#include <QClipboard>
#include <QDir>
#include <QGuiApplication>
#include <QImage>
#include <QRandomGenerator>
#include <QVariantMap>
#include <thread>

namespace syncframe::transport {
ConnectivityController::ConnectivityController(syncframe::core::WallpaperImageProvider* imgProvider, const QString& dataDir, QObject* parent)
    : QObject(parent), m_imgProvider(imgProvider), m_dataDir(dataDir) {
    std::string kp = QDir(m_dataDir).filePath(QStringLiteral("adbkey.pem")).toStdString(), err;
    if (m_crypto.ensureKeyPair(kp, err)) appendLog(QStringLiteral("RSA-2048 ADB key ready (fp=%1)").arg(adbKeyFingerprint()));
    else appendLog(QStringLiteral("ADB key notice: %1").arg(QString::fromStdString(err)));
    runE2eSecurityCheck();
    regeneratePairingQr();

    connect(&m_mdns, &MdnsDiscovery::serviceDiscovered, this, [this](const QString& inst, const QString& st, const QString& ip, int port, const QString& txt) {
        for (int i=0; i<m_discoveredDevices.size(); ++i) {
            auto m = m_discoveredDevices[i].toMap();
            if (m.value(QStringLiteral("ip")).toString()==ip && m.value(QStringLiteral("port")).toInt()==port) return;
        }
        QVariantMap item;
        item.insert(QStringLiteral("name"), inst.section('.', 0, 0));
        item.insert(QStringLiteral("serviceType"), st);
        item.insert(QStringLiteral("ip"), ip);
        item.insert(QStringLiteral("port"), port);
        item.insert(QStringLiteral("isPairing"), st.contains(QStringLiteral("pairing"), Qt::CaseInsensitive));
        item.insert(QStringLiteral("txt"), txt);
        m_discoveredDevices.append(item);
        appendLog(QStringLiteral("mDNS found %1 at %2:%3").arg(item.value(QStringLiteral("name")).toString(), ip).arg(port));
        emit devicesChanged();
    });
    m_usbTimer.setInterval(3500);
    connect(&m_usbTimer, &QTimer::timeout, this, &ConnectivityController::refreshUsbScan);
    m_reconnectTimer.setSingleShot(true);
    connect(&m_reconnectTimer, &QTimer::timeout, this, [this]() {
        if (!m_userDisconnected && !m_lastHost.isEmpty() && m_lastPort > 0 && !isConnected()) connectWireless(m_lastHost, m_lastPort);
    });
}
ConnectivityController::~ConnectivityController() { m_mdns.stop(); m_transport.disconnect(); }
void ConnectivityController::appendLog(const QString& l) { m_diagLog.append(l); if (m_diagLog.size() > 80) m_diagLog.removeFirst(); }

void ConnectivityController::startDiscovery() {
    if (!m_mdns.isRunning()) m_mdns.start(); else m_mdns.sendQueryNow();
    refreshUsbScan(); if (!m_usbTimer.isActive()) m_usbTimer.start();
    if (!isConnected()) { m_fsm.transitionTo(SessionState::Discovering, "mDNS + WinUSB"); m_statusMessage = QStringLiteral("Scanning Wi-Fi mDNS & USB ADB..."); emit stateChanged(); }
}
void ConnectivityController::stopDiscovery() {
    m_mdns.stop(); m_usbTimer.stop();
    if (!isConnected()) { m_fsm.transitionTo(SessionState::Idle, "Stopped"); m_statusMessage = QStringLiteral("Discovery paused"); emit stateChanged(); }
}
void ConnectivityController::refreshUsbScan() {
    QVariantList next;
    for (const auto& d : AdbTransport::scanConnectedUsbAdbDevices()) {
        QVariantMap m; m.insert(QStringLiteral("name"), QString::fromStdString(d.friendlyName)); m.insert(QStringLiteral("serial"), QString::fromStdString(d.serialHint)); next.append(m);
    }
    if (next != m_usbDevices) { m_usbDevices = next; emit devicesChanged(); }
}
void ConnectivityController::regeneratePairingQr() {
    auto* rng = QRandomGenerator::global();
    m_qrPin = QString::number(100000 + (rng->generate() % 900000));
    quint32 sid = 0x1000 + (rng->generate() % 0xEFFF);
    m_qrPayload = QStringLiteral("WIFI:T:ADB;S:SyncFrame-%1;P:%2;;").arg(QString::number(sid, 16).toUpper(), m_qrPin);
    auto mat = QrCodeEncoder::encodeText(m_qrPayload.toStdString());
    if (m_imgProvider && mat.size > 0) {
        const int quiet=3, scale=8, dim=(mat.size+quiet*2)*scale;
        QImage qi(dim, dim, QImage::Format_RGBA8888); qi.fill(Qt::white);
        for (int y=0; y<mat.size; ++y) for (int x=0; x<mat.size; ++x) {
            if (!mat.get(x, y)) continue;
            for (int dy=0; dy<scale; ++dy) {
                QRgb* sc = reinterpret_cast<QRgb*>(qi.scanLine((y+quiet)*scale + dy));
                for (int dx=0; dx<scale; ++dx) sc[(x+quiet)*scale + dx] = qRgba(12, 16, 28, 255);
            }
        }
        m_imgProvider->setQrImage(qi); ++m_qrRevision;
    }
    emit qrChanged();
}
void ConnectivityController::connectWireless(const QString& host, int port) {
    QString ch = host.trimmed();
    if (ch.isEmpty() || port <= 0 || port > 65535) { emit toastRequested(QStringLiteral("Invalid IP or Port")); return; }
    m_userDisconnected = false; m_lastHost = ch; m_lastPort = port;
    m_fsm.transitionTo(SessionState::Connecting, ch.toStdString());
    m_statusMessage = QStringLiteral("Connecting native ADB TLS 1.3 to %1:%2...").arg(ch).arg(port);
    emit stateChanged();
    std::thread([this, ch, port]() {
        std::string banner, err;
        bool ok = m_transport.connectTcpOrTls(ch.toStdString(), static_cast<uint16_t>(port), m_crypto, 5500, banner, err);
        if (ok) {
            std::string po, pe; m_transport.runShellCommand("getprop", po, pe);
            DeviceProfile prof = DeviceProfiler::profileFromGetProp(po);
            QMetaObject::invokeMethod(this, [this, banner, prof]() {
                m_fsm.transitionTo(SessionState::Connected, banner);
                m_statusMessage = m_transport.isTlsActive() ? QStringLiteral("Connected (Native TLS 1.3 — Zero adb.exe)") : QStringLiteral("Connected (Native TCP — Zero adb.exe)");
                m_deviceModel = QString::fromStdString(prof.manufacturer + " " + prof.model).trimmed();
                if (m_deviceModel.isEmpty()) m_deviceModel = QString::fromStdString(banner);
                m_deviceAndroid = QStringLiteral("Android %1 (SDK %2)").arg(QString::fromStdString(prof.androidVersion)).arg(prof.sdkInt);
                m_deviceSoc = QString::fromStdString(prof.socHardware + " | " + prof.abi);
                m_deviceQuirkNote = QString::fromStdString(prof.quirkNote);
                appendLog(QStringLiteral("Connected native ADB: %1 | %2").arg(m_deviceModel, m_deviceAndroid));
                emit profileChanged(); emit stateChanged();
                emit toastRequested(QStringLiteral("Connected natively to %1").arg(m_deviceModel));
            }, Qt::QueuedConnection);
        } else {
            QMetaObject::invokeMethod(this, [this, err]() {
                m_fsm.transitionTo(SessionState::Error, err); m_statusMessage = QString::fromStdString(err);
                appendLog(QStringLiteral("Connect error: %1").arg(m_statusMessage));
                emit stateChanged(); emit toastRequested(m_statusMessage); scheduleReconnectIfNeeded();
            }, Qt::QueuedConnection);
        }
    }).detach();
}
void ConnectivityController::disconnectDevice() {
    m_userDisconnected = true; m_reconnectTimer.stop(); m_transport.disconnect();
    m_fsm.transitionTo(SessionState::Idle, "Disconnected"); m_statusMessage = QStringLiteral("Disconnected"); emit stateChanged();
}
void ConnectivityController::scheduleReconnectIfNeeded() {
    if (m_userDisconnected || m_fsm.reconnectAttempts() >= 3) return;
    m_fsm.transitionTo(SessionState::Reconnecting, "Auto-retry"); m_reconnectTimer.start(m_fsm.nextReconnectBackoffMs()); emit stateChanged();
}
void ConnectivityController::runShellTest(const QString& command) {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect a device first")); return; }
    QString cmd = command.trimmed().isEmpty() ? QStringLiteral("getprop ro.product.model && uname -r") : command.trimmed();
    std::thread([this, cmd]() {
        std::string out, err; bool ok = m_transport.runShellCommand(cmd.toStdString(), out, err);
        QMetaObject::invokeMethod(this, [this, ok, out, err]() {
            m_lastShellOutput = ok ? QString::fromStdString(out).trimmed() : QStringLiteral("[ERR] %1").arg(QString::fromStdString(err));
            emit shellOutputChanged(); emit stateChanged();
        }, Qt::QueuedConnection);
    }).detach();
}
void ConnectivityController::pushTestFile() {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect a device first")); return; }
    std::thread([this]() {
        const std::string pl = "SyncFrame 2.0 Phase 1 Native ADB SYNC push test (Zero adb.exe!)\n";
        std::string err; bool ok = m_transport.pushBytes(std::vector<uint8_t>(pl.begin(), pl.end()), "/sdcard/Download/syncframe2_phase1_test.txt", err);
        QMetaObject::invokeMethod(this, [this, ok, err]() {
            QString msg = ok ? QStringLiteral("Pushed /sdcard/Download/syncframe2_phase1_test.txt (Zero adb.exe!)") : QStringLiteral("Push failed: %1").arg(QString::fromStdString(err));
            m_lastShellOutput = msg; emit shellOutputChanged(); emit toastRequested(msg);
        }, Qt::QueuedConnection);
    }).detach();
}
void ConnectivityController::runE2eSecurityCheck() {
    std::string rep; bool ok = syncframe::security::SecureChannel::runSelfTest(rep); m_e2eVerified = ok;
    QString rq = QString::fromStdString(rep); int idx = rq.indexOf(QStringLiteral("SAS="));
    m_e2eSasCode = (ok && idx >= 0) ? rq.mid(idx + 4, 7) : QStringLiteral("N/A");
    appendLog(QStringLiteral("E2E Self-Test: %1").arg(rq)); emit securityChanged();
}
QString ConnectivityController::copyMaskedDiagnostics() {
    QString raw = QStringLiteral("=== SyncFrame 2.0 Phase 1 Diagnostics ===\nState: %1\nADB Key FP: %2\nE2E: %3 (SAS: %4)\nDevice: %5 | %6 | %7\n--- Log ---\n%8")
        .arg(sessionState(), adbKeyFingerprint(), m_e2eVerified?"OK":"NO", m_e2eSasCode, m_deviceModel, m_deviceAndroid, m_deviceSoc, m_diagLog.join('\n'));
    QString masked = QString::fromStdString(syncframe::security::PrivacyMasker::redact(raw.toStdString()));
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(masked);
    emit toastRequested(QStringLiteral("Privacy-masked diagnostics copied to clipboard"));
    return masked;
}
} // namespace syncframe::transport
