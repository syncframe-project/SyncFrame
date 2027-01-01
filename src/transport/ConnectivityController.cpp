#include "CompanionClient.hpp"
#include <QDateTime>
#include <QJsonObject>
#include "ConnectivityController.hpp"
#include "QrCodeEncoder.hpp"
#include "../security/PrivacyMasker.hpp"
#include <QClipboard>
#include <QDesktopServices>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QGuiApplication>
#include <QImage>
#include <QRandomGenerator>
#include <QUrl>
#include <QVariantMap>
#include <chrono>
#include <thread>

namespace syncframe::transport {

ConnectivityController::ConnectivityController(syncframe::core::WallpaperImageProvider* imgProvider,
                                               syncframe::core::AppState* appState,
                                               const QString& appBaseDir,
                                               const QString& dataDir,
                                               QObject* parent)
    : QObject(parent), m_imgProvider(imgProvider), m_appState(appState), m_appBaseDir(appBaseDir), m_dataDir(dataDir) {
    if (m_appState) {
        m_autoInstallCompanion = m_appState->autoInstallCompanion();
        if (!m_appState->lastDeviceIp().isEmpty()) {
            m_lastHost = m_appState->lastDeviceIp();
            m_lastPort = m_appState->lastDevicePort();
        }
        connect(m_appState, &syncframe::core::AppState::themeSyncNeeded,
                this, &ConnectivityController::syncThemeToCompanion);
        connect(m_appState, &syncframe::core::AppState::diagnosticEvent,
                this, &ConnectivityController::logMessage);
        appendLog(QStringLiteral("Config loaded (%1) | Last IP: %2:%3")
                      .arg(m_appState->configFilePath(), m_lastHost.isEmpty() ? QStringLiteral("none") : m_lastHost)
                      .arg(m_lastPort));
    }

    std::string kp = QDir(m_dataDir).filePath(QStringLiteral("adbkey.pem")).toStdString(), err;
    if (m_crypto.ensureKeyPair(kp, err)) appendLog(QStringLiteral("RSA-2048 ADB key ready (fp=%1)").arg(adbKeyFingerprint()));
    else appendLog(QStringLiteral("ADB key notice: %1").arg(QString::fromStdString(err)));

    runE2eSecurityCheck();
    regeneratePairingQr();

    connect(&m_mdns, &MdnsDiscovery::serviceDiscovered, this,
            [this](const QString& inst, const QString& st, const QString& ip, int port, const QString& txt) {
        const bool isPairing = st.contains(QStringLiteral("pairing"), Qt::CaseInsensitive);
        const QString shortName = inst.section('.', 0, 0);

        QVariantMap item;
        item.insert(QStringLiteral("name"), shortName);
        item.insert(QStringLiteral("serviceType"), st);
        item.insert(QStringLiteral("ip"), ip);
        item.insert(QStringLiteral("port"), port);
        item.insert(QStringLiteral("isPairing"), isPairing);
        item.insert(QStringLiteral("txt"), txt);

        bool replaced = false;
        for (int i = 0; i < m_discoveredDevices.size(); ++i) {
            auto m = m_discoveredDevices[i].toMap();
            if (m.value(QStringLiteral("ip")).toString() == ip &&
                m.value(QStringLiteral("isPairing")).toBool() == isPairing) {
                if (m.value(QStringLiteral("port")).toInt() == port) return;
                m_discoveredDevices[i] = item;
                replaced = true;
                break;
            }
        }
        if (!replaced) m_discoveredDevices.append(item);
        appendLog(QStringLiteral("mDNS %1 %2 at %3:%4").arg(replaced ? "updated" : "found", shortName, ip).arg(port));
        emit devicesChanged();
        if (!isPairing && !isConnected() && !m_connectInProgress.load() && !m_userDisconnected && m_appState && m_appState->autoConnectLastDevice()) {
            if (m_lastHost.isEmpty() || m_lastHost == ip) {
                m_lastHost = ip; m_lastPort = port;
                connectWireless(ip, port);
            }
        }
    });

    m_usbTimer.setInterval(3000);
    connect(&m_usbTimer, &QTimer::timeout, this, &ConnectivityController::refreshUsbScan);

    m_reconnectTimer.setSingleShot(true);
    connect(&m_reconnectTimer, &QTimer::timeout, this, [this]() {
        if (!m_userDisconnected && !m_lastHost.isEmpty() && m_lastPort > 0 && !isConnected()) {
            connectWireless(m_lastHost, m_lastPort);
        }
    });

    m_heartbeatTimer.setInterval(4000);
    connect(&m_heartbeatTimer, &QTimer::timeout, this, [this]() {
        if (!isConnected()) return;
        QString ip = activePhoneIp();
        if (ip.isEmpty()) return;
        std::thread([this, ip]() {
            QJsonObject obj; QString err;
            bool ok = CompanionClient::requestJson(ip, QStringLiteral("HEARTBEAT"), obj, err, 1400);
            if (ok) {
                QString shType = obj.value(QStringLiteral("sharedType")).toString();
                QString shVal  = obj.value(QStringLiteral("sharedValue")).toString();
                if (!shVal.isEmpty()) {
                    QMetaObject::invokeMethod(this, [this, shType, shVal]() {
                        if (shType == QStringLiteral("text")) {
                            if (auto* cb = QGuiApplication::clipboard()) cb->setText(shVal);
                            emit toastRequested(QStringLiteral("Received Share from Phone -> Copied to Clipboard!"));
                            if (m_appState) m_appState->notifyDesktop(QStringLiteral("Shared from Phone"), shVal.left(120));
                        } else if (shType == QStringLiteral("scan")) {
                            emit toastRequested(QStringLiteral("Quick Document Scan received from Phone!"));
                            if (m_appState) m_appState->notifyDesktop(QStringLiteral("Quick Scan Ready"), shVal);
                        }
                    }, Qt::QueuedConnection);
                }
            }
            if (ok != m_companionOnline) {
                QMetaObject::invokeMethod(this, [this, ok]() {
                    m_companionOnline = ok;
                    emit stateChanged();
                    if (ok && m_appState) {
                        syncThemeToCompanion(m_appState->designMode(), m_appState->primaryHex(),
                                             m_appState->secondaryHex(), m_appState->language(), m_appState->glassBlurLevel());
                    }
                }, Qt::QueuedConnection);
            }
        }).detach();
    });
    m_heartbeatTimer.start();
}

ConnectivityController::~ConnectivityController() {
    m_mdns.stop();
    m_transport.disconnect();
}

void ConnectivityController::appendLog(const QString& l) {
    QString stamped = QDateTime::currentDateTime().toString(QStringLiteral("[HH:mm:ss.zzz] ")) + l;
    m_diagLog.append(stamped);
    if (m_diagLog.size() > 250) m_diagLog.removeFirst();
    emit shellOutputChanged();
}

QString ConnectivityController::resolveDaemonDexPath() const {
    const QStringList rels = {
        QStringLiteral("assets/daemon/syncframe-daemon.jar"),
        QStringLiteral("assets/daemon/syncframe-daemon.dex")
    };
    for (const QString& rel : rels) {
        for (const QString& c : {
                QDir(m_appBaseDir).filePath(rel),
                QDir(m_appBaseDir).filePath(QStringLiteral("../") + rel),
                QDir(m_appBaseDir).filePath(QStringLiteral("../../") + rel),
                QDir::current().filePath(rel)
            }) {
            if (QFileInfo::exists(c)) return c;
        }
    }
    return QString();
}

QString ConnectivityController::resolveCompanionApkPath() const {
    const QStringList rels = {
        QStringLiteral("assets/apk/SyncFrameLink2.apk"),
        QStringLiteral("assets/SyncFrameLink2.apk")
    };
    for (const QString& rel : rels) {
        for (const QString& c : {
                QDir(m_appBaseDir).filePath(rel),
                QDir(m_appBaseDir).filePath(QStringLiteral("../") + rel),
                QDir(m_appBaseDir).filePath(QStringLiteral("../../") + rel),
                QDir::current().filePath(rel)
            }) {
            if (QFileInfo::exists(c)) return c;
        }
    }
    return QString();
}

void ConnectivityController::setAutoInstallCompanion(bool v) {
    if (m_autoInstallCompanion == v) return;
    m_autoInstallCompanion = v;
    if (m_appState) m_appState->setAutoInstallCompanion(v);
    emit stateChanged();
}

void ConnectivityController::startDiscovery() {
    if (!m_mdns.isRunning()) m_mdns.start();
    else m_mdns.sendQueryNow();
    refreshUsbScan();
    if (!m_usbTimer.isActive()) m_usbTimer.start();
    if (!isConnected()) {
        m_fsm.transitionTo(SessionState::Discovering, "mDNS + WinUSB");
        m_statusMessage = QStringLiteral("Scanning USB (WinUSB) & Wi-Fi (mDNS)...");
        emit stateChanged();
    }
}

void ConnectivityController::clearAndRescanDiscovery() {
    m_discoveredDevices.clear();
    emit devicesChanged();
    startDiscovery();
    emit toastRequested(QStringLiteral("Cleared stale mDNS ports & rescanning..."));
}

void ConnectivityController::stopDiscovery() {
    m_mdns.stop();
    m_usbTimer.stop();
    if (!isConnected()) {
        m_fsm.transitionTo(SessionState::Idle, "Stopped");
        m_statusMessage = QStringLiteral("Discovery paused");
        emit stateChanged();
    }
}

void ConnectivityController::refreshUsbScan() {
    QVariantList next;
    for (const auto& d : AdbTransport::scanConnectedUsbAdbDevices()) {
        QVariantMap m;
        m.insert(QStringLiteral("name"), QString::fromStdString(d.friendlyName));
        m.insert(QStringLiteral("serial"), QString::fromStdString(d.serialHint));
        m.insert(QStringLiteral("devicePath"), QString::fromStdString(d.devicePath));
        next.append(m);
    }
    if (next != m_usbDevices) {
        m_usbDevices = next;
        emit devicesChanged();
    }
}

void ConnectivityController::regeneratePairingQr() {
    auto* rng = QRandomGenerator::global();
    m_qrPin = QString::number(100000 + (rng->generate() % 900000));
    quint32 sid = 0x1000 + (rng->generate() % 0xEFFF);
    m_qrPayload = QStringLiteral("WIFI:T:ADB;S:SyncFrame-%1;P:%2;;")
                      .arg(QString::number(sid, 16).toUpper(), m_qrPin);

    auto mat = QrCodeEncoder::encodeText(m_qrPayload.toStdString());
    if (m_imgProvider && mat.size > 0) {
        const int quiet = 3, scale = 8, dim = (mat.size + quiet * 2) * scale;
        QImage qi(dim, dim, QImage::Format_RGBA8888);
        qi.fill(Qt::white);
        for (int y = 0; y < mat.size; ++y) {
            for (int x = 0; x < mat.size; ++x) {
                if (!mat.get(x, y)) continue;
                for (int dy = 0; dy < scale; ++dy) {
                    QRgb* sc = reinterpret_cast<QRgb*>(qi.scanLine((y + quiet) * scale + dy));
                    for (int dx = 0; dx < scale; ++dx) sc[(x + quiet) * scale + dx] = qRgba(12, 16, 28, 255);
                }
            }
        }
        m_imgProvider->setQrImage(qi);
        ++m_qrRevision;
    }
    emit qrChanged();
}

void ConnectivityController::finalizeConnectedDeviceOnWorker(const std::string& banner, bool viaUsb) {
    std::string po, pe;
    m_transport.runShellCommand("getprop", po, pe);
    DeviceProfile prof = DeviceProfiler::profileFromGetProp(po);

    std::string ipOut, ipErr;
    m_transport.runShellCommand("ip -f inet addr show wlan0", ipOut, ipErr);
    std::string wifiIp = syncframe::daemon::DaemonProtocol::extractWlanIpv4(ipOut);

    // Check if SyncFrame Link 2.0 Android app is installed; if yes, wake background service automatically!
    std::string pmOut, pmErr;
    m_transport.runShellCommand("pm path com.syncframe.link 2>/dev/null", pmOut, pmErr);
    bool appInstalled = (pmOut.find("package:") != std::string::npos);
    if (appInstalled) {
        std::string wakeOut, wakeErr;
        m_transport.runShellCommand("am start-foreground-service -n com.syncframe.link/.SyncFrameLinkService >/dev/null 2>&1 || am startservice -n com.syncframe.link/.SyncFrameLinkService >/dev/null 2>&1", wakeOut, wakeErr);
    }

    QMetaObject::invokeMethod(this, [this, banner, prof, wifiIp, viaUsb, appInstalled]() {
        m_companionInstalled = appInstalled;
        m_fsm.transitionTo(SessionState::Connected, banner);
        m_statusMessage = viaUsb
            ? QStringLiteral("Connected via Native WinUSB (Zero adb.exe!)")
            : (m_transport.isTlsActive()
                ? QStringLiteral("Connected via Native Wi-Fi TLS 1.3 (Zero adb.exe)")
                : QStringLiteral("Connected via Native Wi-Fi TCP (Zero adb.exe)"));
        if (!wifiIp.empty()) m_detectedWifiIp = QString::fromStdString(wifiIp);
        m_deviceModel = QString::fromStdString(prof.manufacturer + " " + prof.model).trimmed();
        if (m_deviceModel.isEmpty()) m_deviceModel = QString::fromStdString(banner);
        m_deviceAndroid = QStringLiteral("Android %1 (SDK %2)").arg(QString::fromStdString(prof.androidVersion)).arg(prof.sdkInt);
        m_deviceSoc = QStringLiteral("%1 | %2").arg(QString::fromStdString(prof.socHardware), QString::fromStdString(prof.abi));
        m_deviceQuirkNote = QString::fromStdString(prof.quirkNote);
        appendLog(QStringLiteral("Connected (%1): %2 | %3 | WiFi=%4").arg(viaUsb ? "WinUSB" : "Wi-Fi", m_deviceModel, m_deviceAndroid, m_detectedWifiIp));
        if (m_appState) {
            QString saveIp = !m_detectedWifiIp.isEmpty() ? m_detectedWifiIp : m_lastHost;
            int savePort = (!viaUsb && m_lastPort > 0) ? m_lastPort : 5555;
            if (!saveIp.isEmpty()) m_appState->rememberLastDevice(saveIp, savePort);
            m_appState->notifyDesktop(
                m_appState->isRtl() ? QStringLiteral("SyncFrame متصل شد") : QStringLiteral("SyncFrame Connected"),
                m_appState->isRtl()
                    ? QStringLiteral("گوشی %1 با موفقیت به سیستم متصل شد (%2).").arg(m_deviceModel, viaUsb ? QStringLiteral("USB") : QStringLiteral("Wi-Fi"))
                    : QStringLiteral("%1 connected natively via %2.").arg(m_deviceModel, viaUsb ? QStringLiteral("USB") : QStringLiteral("Wi-Fi")));
        }
        emit profileChanged();
        emit stateChanged();
        emit daemonChanged();
        emit toastRequested(QStringLiteral("Connected natively to %1").arg(m_deviceModel));
        if (!m_daemonRunning && daemonBinaryPresent()) {
            appendLog(QStringLiteral("Auto-starting Android Daemon (UID 2000)..."));
            deployAndStartDaemon();
        }
        if (appInstalled) {
            probeCompanionApp();
        } else if (m_autoInstallCompanion && companionApkPresent()) {
            appendLog(QStringLiteral("SyncFrame Link 2.0 not found on phone — starting automatic install..."));
            installCompanionApk();
        } else {
            appendLog(QStringLiteral("SyncFrame Link 2.0 not installed on phone."));
        }
    }, Qt::QueuedConnection);
}

void ConnectivityController::connectUsb(const QString& devicePath) {
    QString path = devicePath.trimmed();
    if (path.isEmpty() && !m_usbDevices.isEmpty()) {
        path = m_usbDevices.first().toMap().value(QStringLiteral("devicePath")).toString();
    }
    if (path.isEmpty()) {
        emit toastRequested(QStringLiteral("No USB ADB phone detected — plug USB cable with USB Debugging ON"));
        return;
    }

    m_userDisconnected = true;
    m_reconnectTimer.stop();
    m_fsm.transitionTo(SessionState::Connecting, "WinUSB");
    m_statusMessage = QStringLiteral("Connecting native WinUSB (confirm 'Allow USB debugging' on phone)...");
    emit stateChanged();

    std::thread([this, path]() {
        std::string banner, err;
        bool ok = m_transport.connectUsb(path.toStdString(), m_crypto, 6000, banner, err);
        if (ok) {
            finalizeConnectedDeviceOnWorker(banner, true);
        } else {
            QMetaObject::invokeMethod(this, [this, err]() {
                m_fsm.transitionTo(SessionState::Error, err);
                m_statusMessage = QString::fromStdString(err);
                appendLog(QStringLiteral("USB Connect error: %1").arg(m_statusMessage));
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
        }
    }).detach();
}

void ConnectivityController::enableWirelessFromUsb() {
    if (!isConnected() || !isUsbActive()) {
        emit toastRequested(QStringLiteral("Connect phone via USB first, then click Enable Wireless 5555"));
        return;
    }
    m_statusMessage = QStringLiteral("Switching seamlessly from USB to Wireless 5555...");
    emit stateChanged();

    std::thread([this]() {
        std::string ipOut, ipErr;
        m_transport.runShellCommand("ip -f inet addr show wlan0", ipOut, ipErr);
        std::string wifiIp = syncframe::daemon::DaemonProtocol::extractWlanIpv4(ipOut);

        std::string rep, err;
        m_transport.enableTcpIp5555(rep, err);

        // Give adbd ~1.2s to restart cleanly on TCP port 5555, close USB handle, and auto-connect over Wi-Fi!
        m_transport.disconnect();
        if (wifiIp.empty()) {
            QMetaObject::invokeMethod(this, [this]() {
                m_statusMessage = QStringLiteral("Wireless 5555 enabled! Enter phone Wi-Fi IP & click Connect.");
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
            return;
        }

        std::string banner, wErr;
        bool wifiOk = false;
        for (int attempt = 0; attempt < 4; ++attempt) {
            std::this_thread::sleep_for(std::chrono::milliseconds(attempt == 0 ? 1200 : 850));
            if (m_transport.connectTcpOrTls(wifiIp, 5555, m_crypto, 3500, banner, wErr)) {
                wifiOk = true;
                break;
            }
        }

        if (wifiOk) {
            m_lastHost = QString::fromStdString(wifiIp);
            m_lastPort = 5555;
            finalizeConnectedDeviceOnWorker(banner, false);
            QMetaObject::invokeMethod(this, [this, wifiIp]() {
                m_detectedWifiIp = QString::fromStdString(wifiIp);
                m_statusMessage = QStringLiteral("Switched seamlessly to Wi-Fi %1:5555 — you can unplug USB now!").arg(m_detectedWifiIp);
                appendLog(m_statusMessage);
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
        } else {
            QMetaObject::invokeMethod(this, [this, wifiIp, wErr]() {
                m_detectedWifiIp = QString::fromStdString(wifiIp);
                m_statusMessage = QStringLiteral("Wi-Fi 5555 enabled at %1 — tap Connect once USB is unplugged (%2)")
                                      .arg(m_detectedWifiIp, QString::fromStdString(wErr));
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
        }
    }).detach();
}

void ConnectivityController::connectWireless(const QString& host, int port) {
    QString ch = host.trimmed();
    if (ch.isEmpty() || port <= 0 || port > 65535) {
        emit toastRequested(QStringLiteral("Invalid IP or Port"));
        return;
    }
    if (m_connectInProgress.exchange(true)) return;

    // Build ordered candidate ports: live mDNS discovered connect ports FIRST, then requested port, then 5555!
    QList<int> tryPorts;
    for (const QVariant& dv : m_discoveredDevices) {
        auto m = dv.toMap();
        if (m.value(QStringLiteral("ip")).toString() == ch && !m.value(QStringLiteral("isPairing")).toBool()) {
            int p = m.value(QStringLiteral("port")).toInt();
            if (p > 0 && !tryPorts.contains(p)) tryPorts.append(p);
        }
    }
    if (!tryPorts.contains(port)) tryPorts.append(port);
    if (!tryPorts.contains(5555)) tryPorts.append(5555);

    m_userDisconnected = false;
    m_lastHost = ch;
    m_lastPort = tryPorts.first();
    m_fsm.transitionTo(SessionState::Connecting, ch.toStdString());
    m_statusMessage = QStringLiteral("Connecting native ADB to %1:%2...").arg(ch).arg(m_lastPort);
    emit stateChanged();

    std::thread([this, ch, tryPorts]() {
        std::string banner, err;
        int usedPort = tryPorts.first();
        bool ok = false;
        for (int idx = 0; idx < tryPorts.size(); ++idx) {
            int candPort = tryPorts[idx];
            std::string stepErr;
            int tmo = (idx == 0) ? 3000 : 2200;
            if (m_transport.connectTcpOrTls(ch.toStdString(), static_cast<uint16_t>(candPort), m_crypto, tmo, banner, stepErr)) {
                ok = true; usedPort = candPort; break;
            }
            if (idx == 0) err = stepErr;
        }
        m_connectInProgress.store(false);
        if (ok) {
            QMetaObject::invokeMethod(this, [this, usedPort]() {
                m_lastPort = usedPort;
                if (m_appState) m_appState->rememberLastDevice(m_lastHost, usedPort);
            }, Qt::QueuedConnection);
            finalizeConnectedDeviceOnWorker(banner, false);
        } else {
            QMetaObject::invokeMethod(this, [this, err]() {
                m_fsm.transitionTo(SessionState::Error, err);
                m_statusMessage = QString::fromStdString(err);
                appendLog(QStringLiteral("Wi-Fi Connect error: %1").arg(m_statusMessage));
                emit stateChanged();
                emit toastRequested(m_statusMessage);
                scheduleReconnectIfNeeded();
            }, Qt::QueuedConnection);
        }
    }).detach();
}

void ConnectivityController::disconnectDevice() {
    if (m_daemonRunning && isConnected()) {
        std::string rep, err;
        m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "RESTORE_STATE", rep, err);
    }
    notifyCompanionShutdown();
    m_userDisconnected = true;
    m_reconnectTimer.stop();
    m_transport.disconnect();
    m_daemonRunning = false;
    m_phonePanelOff = false;
    m_companionOnline = false;
    m_companionInstalled = false;
    m_installingCompanion = false;
    m_fsm.transitionTo(SessionState::Idle, "Disconnected");
    m_statusMessage = QStringLiteral("Disconnected");
    appendLog(QStringLiteral("Disconnected by user."));
    if (m_appState) {
        m_appState->notifyDesktop(
            m_appState->isRtl() ? QStringLiteral("اتصال گوشی قطع شد") : QStringLiteral("Phone Disconnected"),
            m_appState->isRtl() ? QStringLiteral("ارتباط SyncFrame با گوشی با موفقیت قطع شد.") : QStringLiteral("SyncFrame session disconnected cleanly."));
    }
    emit daemonChanged();
    emit stateChanged();
}

void ConnectivityController::scheduleReconnectIfNeeded() {
    if (m_userDisconnected || m_fsm.reconnectAttempts() >= 2) return;
    m_fsm.transitionTo(SessionState::Reconnecting, "Auto-retry");
    m_reconnectTimer.start(m_fsm.nextReconnectBackoffMs());
    emit stateChanged();
}

void ConnectivityController::runShellTest(const QString& command) {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect a device first")); return; }
    QString cmd = command.trimmed().isEmpty() ? QStringLiteral("getprop ro.product.model && uname -r") : command.trimmed();
    std::thread([this, cmd]() {
        std::string out, err;
        bool ok = m_transport.runShellCommand(cmd.toStdString(), out, err);
        QMetaObject::invokeMethod(this, [this, ok, out, err]() {
            m_lastShellOutput = ok ? QString::fromStdString(out).trimmed() : QStringLiteral("[ERR] %1").arg(QString::fromStdString(err));
            emit shellOutputChanged();
            emit stateChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::pushTestFile() {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect a device first")); return; }
    std::thread([this]() {
        const std::string pl = "SyncFrame 2.0 Native ADB SYNC push test (Zero adb.exe!)\n";
        std::string err;
        bool ok = m_transport.pushBytes(std::vector<uint8_t>(pl.begin(), pl.end()), "/sdcard/Download/syncframe2_phase1_test.txt", err);
        QMetaObject::invokeMethod(this, [this, ok, err]() {
            QString msg = ok ? QStringLiteral("Pushed /sdcard/Download/syncframe2_phase1_test.txt (Zero adb.exe!)") : QStringLiteral("Push failed: %1").arg(QString::fromStdString(err));
            m_lastShellOutput = msg;
            emit shellOutputChanged();
            emit toastRequested(msg);
        }, Qt::QueuedConnection);
    }).detach();
}

// =====================================================================
// ANDROID 14-17 FIXED DAEMON DEPLOYMENT (Read-Only JAR 0444 + trap '' HUP + full log!)
// =====================================================================
void ConnectivityController::deployAndStartDaemon() {
    if (!isConnected()) {
        emit toastRequested(QStringLiteral("Connect your phone via USB or Wi-Fi first"));
        return;
    }
    QString jarPath = resolveDaemonDexPath();
    if (jarPath.isEmpty()) {
        emit toastRequested(QStringLiteral("assets/daemon/syncframe-daemon.jar not found in bundle"));
        return;
    }

    m_statusMessage = QStringLiteral("Deploying read-only syncframe-daemon.jar (Android 14-17 ART safe)...");
    emit stateChanged();

    std::thread([this, jarPath]() {
        QFile f(jarPath);
        if (!f.open(QIODevice::ReadOnly)) {
            QMetaObject::invokeMethod(this, [this]() { emit toastRequested(QStringLiteral("Cannot open syncframe-daemon.jar")); }, Qt::QueuedConnection);
            return;
        }
        QByteArray raw = f.readAll();
        std::vector<uint8_t> bytes(reinterpret_cast<const uint8_t*>(raw.constData()), reinterpret_cast<const uint8_t*>(raw.constData()) + raw.size());

        std::string err;
        // 1. Remove any stale file first (since chmod 444 read-only file cannot be overwritten directly!)
        std::string shOut, shErr;
        m_transport.runShellCommand("pkill -f com.syncframe.daemon.Server 2>/dev/null; rm -f /data/local/tmp/syncframe-daemon.jar /data/local/tmp/syncframe-daemon.dex /data/local/tmp/syncframe-daemon.log", shOut, shErr);

        // 2. Push syncframe-daemon.jar natively with READ-ONLY mode 0100444 (33060) required by Android 14-17 ART!
        if (!m_transport.pushBytes(bytes, syncframe::daemon::DaemonProtocol::kRemoteDexPath, err, syncframe::daemon::DaemonProtocol::kReadOnlyFileMode)) {
            QMetaObject::invokeMethod(this, [this, err]() {
                m_statusMessage = QStringLiteral("Daemon push failed: %1").arg(QString::fromStdString(err));
                emit stateChanged(); emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
            return;
        }

        // 3. Enforce chmod 444 + detach cleanly via setsid/trap '' HUP (NO reliance on missing `nohup`!)
        const std::string launchCmd =
            "chmod 444 /data/local/tmp/syncframe-daemon.jar && "
            "sh -c 'trap \"\" HUP; "
            "if command -v setsid >/dev/null 2>&1; then "
            "  setsid env CLASSPATH=/data/local/tmp/syncframe-daemon.jar app_process / com.syncframe.daemon.Server >/data/local/tmp/syncframe-daemon.log 2>&1 </dev/null & "
            "else "
            "  (CLASSPATH=/data/local/tmp/syncframe-daemon.jar app_process / com.syncframe.daemon.Server >/data/local/tmp/syncframe-daemon.log 2>&1 </dev/null &) "
            "fi; sleep 0.45; cat /data/local/tmp/syncframe-daemon.log'";
        m_transport.runShellCommand(launchCmd, shOut, shErr);

        // 4. Poll localabstract:syncframe_daemon_v2 for HELLO handshake
        std::string helloReply;
        bool handshaked = false;
        for (int attempt = 0; attempt < 14; ++attempt) {
            if (m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "HELLO", helloReply, err)) {
                handshaked = true;
                break;
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(220));
        }

        if (!handshaked) {
            std::string logOut;
            m_transport.runShellCommand("cat /data/local/tmp/syncframe-daemon.log 2>&1", logOut, shErr);
            std::string combined = !logOut.empty() ? logOut : (!shOut.empty() ? shOut : err);
            QMetaObject::invokeMethod(this, [this, err, combined]() {
                m_daemonRunning = false;
                m_lastShellOutput = QString::fromStdString(combined).trimmed();
                m_statusMessage = QStringLiteral("Daemon failed: %1").arg(QString::fromStdString(err));
                appendLog(QStringLiteral("Daemon boot log: %1").arg(m_lastShellOutput));
                emit daemonChanged(); emit shellOutputChanged(); emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
            return;
        }

        auto caps = syncframe::daemon::DaemonProtocol::parseCapsJson(helloReply);
        std::string telReply;
        m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "TELEMETRY", telReply, err);
        auto tel = syncframe::daemon::DaemonProtocol::parseTelemetryJson(telReply);

        QMetaObject::invokeMethod(this, [this, caps, tel, helloReply]() {
            m_daemonRunning = caps.ok;
            m_daemonVersion = QString::fromStdString(caps.version);
            m_daemonUid = caps.uid;
            QStringList cs;
            if (caps.hasHevc) cs << QStringLiteral("H.265");
            if (caps.hasAv1)  cs << QStringLiteral("AV1");
            if (cs.isEmpty()) cs << QStringLiteral("H.264");
            m_daemonCodecs = cs.join(QStringLiteral(" + ")) + (caps.encoderName.empty() ? QString() : QStringLiteral(" (%1)").arg(QString::fromStdString(caps.encoderName)));
            m_daemonBattery = tel.batteryPercent;
            m_daemonTempC = tel.temperatureC;
            m_phonePanelOff = tel.panelOff;
            m_lastShellOutput = QString::fromStdString(helloReply);
            m_statusMessage = QStringLiteral("Daemon LIVE (UID %1 | %2 | %3% | %4°C)")
                                  .arg(m_daemonUid).arg(m_daemonVersion).arg(m_daemonBattery).arg(m_daemonTempC, 0, 'f', 1);
            appendLog(m_statusMessage);
            emit daemonChanged(); emit shellOutputChanged(); emit stateChanged();
            emit toastRequested(QStringLiteral("syncframe-daemon.jar LIVE under UID %1!").arg(m_daemonUid));
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::stopDaemon() {
    if (!isConnected()) return;
    std::thread([this]() {
        std::string rep, err;
        m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "SHUTDOWN", rep, err);
        QMetaObject::invokeMethod(this, [this]() {
            m_daemonRunning = false;
            m_phonePanelOff = false;
            m_statusMessage = QStringLiteral("Daemon stopped & phone display state restored");
            emit daemonChanged(); emit stateChanged();
            emit toastRequested(m_statusMessage);
        }, Qt::QueuedConnection);
    }).detach();
}

bool ConnectivityController::runShellSync(const std::string& cmd, std::string& outOut, std::string& outErr) {
    return m_transport.runShellCommand(cmd, outOut, outErr);
}
bool ConnectivityController::pushBytesSync(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outErr) {
    return m_transport.pushBytes(data, remotePath, outErr);
}
bool ConnectivityController::pushFileStreamSync(const std::string& localPath, const std::string& remotePath,
                                                const std::function<void(int64_t, int64_t)>& progressCb, std::string& outErr) {
    return m_transport.pushFileStream(localPath, remotePath, progressCb, outErr);
}
bool ConnectivityController::pullBytesSync(const std::string& remotePath, std::vector<uint8_t>& outData, std::string& outErr) {
    return m_transport.pullBytes(remotePath, outData, outErr);
}

bool ConnectivityController::sendDaemonRequestSync(const std::string& cmd, std::string& outResp, std::string& outErr) {
    if (!isConnected()) { outErr = "Not connected"; return false; }
    return m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, cmd, outResp, outErr);
}

void ConnectivityController::sendDaemonCommandDirect(const QString& cmd) {
    if (!isConnected() || cmd.isEmpty()) return;
    std::thread([this, cmd]() {
        std::string rep, err;
        m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, cmd.toStdString(), rep, err);
    }).detach();
}

bool ConnectivityController::runVideoMirrorLoop(const std::atomic<bool>& stopFlag,
                                                const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                                                const std::function<bool(std::string&)>& popControlCmd,
                                                std::string& outError) {
    return m_transport.runMultiplexedVideoSession(
        syncframe::daemon::DaemonProtocol::kVideoSocket,
        syncframe::daemon::DaemonProtocol::kAbstractSocket,
        stopFlag, onVideoBytes, popControlCmd, outError);
}

bool ConnectivityController::runDexVideoLoop(const std::atomic<bool>& stopFlag,
                                             const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                                             const std::function<bool(std::string&)>& popControlCmd,
                                             std::string& outError) {
    return runDexSlotVideoLoop(0, stopFlag, onVideoBytes, popControlCmd, outError);
}

bool ConnectivityController::runDexSlotVideoLoop(int slot,
                                                 const std::atomic<bool>& stopFlag,
                                                 const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                                                 const std::function<bool(std::string&)>& popControlCmd,
                                                 std::string& outError) {
    std::string sockName = (slot <= 0) ? "syncframe_dex_v2" : ("syncframe_dex_v2_" + std::to_string(slot));
    return m_transport.runMultiplexedVideoSession(
        sockName,
        syncframe::daemon::DaemonProtocol::kAbstractSocket,
        stopFlag, onVideoBytes, popControlCmd, outError);
}

bool ConnectivityController::runLivePhoneAudioLoop(const std::atomic<bool>& stopFlag,
                                                   const std::function<void(const uint8_t*, size_t)>& onAudioBytes,
                                                   std::string& outError) {
    return m_transport.runMultiplexedVideoSession(
        "syncframe_audio_v2",
        syncframe::daemon::DaemonProtocol::kAbstractSocket,
        stopFlag, onAudioBytes, nullptr, outError);
}

void ConnectivityController::testPersianInjection(const QString& text) {
    if (!m_daemonRunning) { emit toastRequested(QStringLiteral("Start syncframe-daemon.jar first")); return; }
    QString payload = text.trimmed().isEmpty()
        ? QStringLiteral("سلام SyncFrame 2.0 — گ پ ژ چ و نیم‌فاصله!")
        : text.trimmed();

    std::thread([this, payload]() {
        std::string cmd = syncframe::daemon::DaemonProtocol::buildInjectTextCommand(payload.toUtf8().toStdString());
        std::string rep, err;
        bool ok = m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, cmd, rep, err);
        QMetaObject::invokeMethod(this, [this, ok, rep, err]() {
            m_lastShellOutput = ok ? QString::fromStdString(rep) : QString::fromStdString(err);
            emit shellOutputChanged();
            emit toastRequested(ok ? QStringLiteral("Persian Unicode injected natively via daemon!") : QStringLiteral("Injection error: %1").arg(QString::fromStdString(err)));
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::togglePhoneScreenOff() {
    if (!m_daemonRunning) { emit toastRequested(QStringLiteral("Start syncframe-daemon.jar first")); return; }
    bool wantOff = !m_phonePanelOff;
    std::thread([this, wantOff]() {
        std::string rep, err;
        bool ok = m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket,
                                                       wantOff ? "SCREEN_OFF" : "SCREEN_ON", rep, err);
        QMetaObject::invokeMethod(this, [this, ok, wantOff, rep, err]() {
            bool daemonOk = ok && (rep.find("\"ok\":true") != std::string::npos);
            if (daemonOk) {
                m_phonePanelOff = wantOff;
                emit daemonChanged();
                emit toastRequested(wantOff ? QStringLiteral("Phone panel turned OFF (device stays awake)") : QStringLiteral("Phone panel restored ON"));
            } else {
                emit toastRequested(QStringLiteral("Screen power rejected by ROM: %1").arg(QString::fromStdString(ok ? rep : err)));
            }
            m_lastShellOutput = QString::fromStdString(ok ? rep : err);
            emit shellOutputChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::refreshDaemonTelemetry() {
    if (!m_daemonRunning) return;
    std::thread([this]() {
        std::string rep, err;
        if (!m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "TELEMETRY", rep, err)) return;
        auto tel = syncframe::daemon::DaemonProtocol::parseTelemetryJson(rep);
        QMetaObject::invokeMethod(this, [this, tel]() {
            if (tel.ok) {
                m_daemonBattery = tel.batteryPercent;
                m_daemonTempC = tel.temperatureC;
                m_phonePanelOff = tel.panelOff;
                emit daemonChanged();
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::runE2eSecurityCheck() {
    std::string rep;
    bool ok = syncframe::security::SecureChannel::runSelfTest(rep);
    m_e2eVerified = ok;
    QString rq = QString::fromStdString(rep);
    int idx = rq.indexOf(QStringLiteral("SAS="));
    m_e2eSasCode = (ok && idx >= 0) ? rq.mid(idx + 4, 7) : QStringLiteral("N/A");
    appendLog(QStringLiteral("E2E Self-Test: %1").arg(rq));
    emit securityChanged();
}

void ConnectivityController::probeCompanionApp() {
    QString ip = activePhoneIp();
    if (ip.isEmpty()) return;
    std::thread([this, ip]() {
        QJsonObject obj; QString err;
        bool ok = CompanionClient::requestJson(ip, QStringLiteral("HELLO"), obj, err, 1500);
        QString e2eSasOut;
        if (ok && !m_e2eChannel.isEstablished()) {
            QString e2eErr;
            if (CompanionClient::establishE2E(ip, m_e2eChannel, e2eSasOut, e2eErr, 1800)) CompanionClient::registerGlobalE2EChannel(ip, &m_e2eChannel);
        }
        QMetaObject::invokeMethod(this, [this, ok, obj, e2eSasOut]() {
            m_companionOnline = ok;
            if (ok) {
                int bat = obj.value(QStringLiteral("battery")).toInt(-1);
                double tc = obj.value(QStringLiteral("tempC")).toDouble(0.0);
                if (bat >= 0) { m_daemonBattery = bat; m_daemonTempC = tc; emit daemonChanged(); }
                QString appVer = obj.value(QStringLiteral("version")).toString();
                if (!e2eSasOut.isEmpty()) {
                    m_e2eSasCode = e2eSasOut;
                    emit securityChanged();
                    appendLog(QStringLiteral("E2E Tunnel Established (ECDH-P256 + AES-256-GCM | SAS=%1)").arg(e2eSasOut));
                }
                if (m_appState) syncThemeToCompanion(m_appState->designMode(), m_appState->primaryHex(), m_appState->secondaryHex(), m_appState->language(), m_appState->glassBlurLevel());
                appendLog(QStringLiteral("SyncFrame Link 2.0 App ONLINE (v%1, notifs=%2)")
                              .arg(appVer)
                              .arg(obj.value(QStringLiteral("notifsReady")).toBool() ? "OK" : "NeedPerm"));
                if (appVer != QStringLiteral("1.0.0") && m_autoInstallCompanion && companionApkPresent() && isConnected()) {
                    appendLog(QStringLiteral("Phone Companion App v%1 is outdated — auto-updating to v1.0.0...").arg(appVer));
                    installCompanionApk();
                }
            }
            emit stateChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::logMessage(const QString& line) {
    appendLog(line);
}

void ConnectivityController::clearDiagLog() {
    m_diagLog.clear();
    appendLog(QStringLiteral("Diagnostic log cleared."));
}

void ConnectivityController::launchMagicMouseOnPhone() {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect phone first (USB or Wi-Fi)")); return; }
    std::thread([this]() {
        std::string o, e;
        m_transport.runShellCommand("am start -n com.syncframe.link/.MagicInputActivity >/dev/null 2>&1", o, e);
    }).detach();
    emit toastRequested(QStringLiteral("Opened Magic Mouse & Presenter on phone!"));
}

void ConnectivityController::findMyPhoneRing() {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    std::thread([this]() {
        std::string o, e;
        m_transport.runShellCommand("media volume --stream 3 --set 15 >/dev/null 2>&1; cmd notification post -S messaging -t 'SyncFrame' 'find_tag' 'Find My Phone Alert!' >/dev/null 2>&1; input keyevent KEYCODE_WAKEUP", o, e);
    }).detach();
    emit toastRequested(QStringLiteral("Sent Find My Phone alert!"));
}

void ConnectivityController::wakeCompanionService() {
    if (!isConnected()) return;
    std::thread([this]() {
        std::string out, err;
        m_transport.runShellCommand("am start-foreground-service -n com.syncframe.link/.SyncFrameLinkService >/dev/null 2>&1 || am start -n com.syncframe.link/.MainActivity >/dev/null 2>&1", out, err);
    }).detach();
}

void ConnectivityController::notifyCompanionShutdown() {
    QString ip = activePhoneIp();
    bool wasDaemon = m_daemonRunning && isConnected();
    if (wasDaemon) {
        std::thread([this]() {
            std::string rep, err;
            m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "RESTORE_STATE", rep, err);
        }).detach();
    }
    if (!ip.isEmpty()) {
        std::thread([ip]() {
            QJsonObject dummy; QString err;
            CompanionClient::requestJson(ip, QStringLiteral("PC_BYE"), dummy, err, 250);
        }).detach();
    }
    std::this_thread::sleep_for(std::chrono::milliseconds(80));
}

void ConnectivityController::syncThemeToCompanion(const QString& designMode, const QString& primaryHex, const QString& secondaryHex, const QString& language, double blurLevel) {
    QString ip = activePhoneIp();
    if (ip.isEmpty()) return;
    QString cmd = QStringLiteral("SYNC_THEME %1 %2 %3 %4 %5").arg(designMode, primaryHex, secondaryHex, language).arg(blurLevel, 0, 'f', 2);
    std::thread([this, ip, cmd]() {
        QJsonObject obj; QString err;
        bool ok = m_e2eChannel.isEstablished()
            ? CompanionClient::requestJsonE2E(ip, m_e2eChannel, cmd, obj, err, 1500)
            : CompanionClient::requestJson(ip, cmd, obj, err, 1500);
        if (ok) {
            QMetaObject::invokeMethod(this, [this, cmd]() {
                appendLog(QStringLiteral("Synced theme to phone app -> %1").arg(cmd));
            }, Qt::QueuedConnection);
        }
    }).detach();
}

void ConnectivityController::tryAutoConnectLastDevice() {
    if (isConnected() || !m_appState || !m_appState->autoConnectLastDevice()) return;
    refreshUsbScan();
    if (!m_usbDevices.isEmpty()) {
        appendLog(QStringLiteral("Auto-connect: USB phone detected, connecting WinUSB..."));
        connectUsb(QString());
        return;
    }
    QString ip = m_appState->lastDeviceIp().trimmed();
    int port = m_appState->lastDevicePort();
    if (!ip.isEmpty() && port > 0) {
        appendLog(QStringLiteral("Auto-connect: reconnecting to last phone %1:%2...").arg(ip).arg(port));
        connectWireless(ip, port);
    }
}

void ConnectivityController::testDaemonPing() {
    if (!isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    std::thread([this]() {
        std::string rep, err;
        bool ok = m_transport.sendLocalAbstractRequest(syncframe::daemon::DaemonProtocol::kAbstractSocket, "HELLO", rep, err);
        QMetaObject::invokeMethod(this, [this, ok, rep, err]() {
            QString msg = ok ? QString::fromStdString(rep) : QString::fromStdString(err);
            m_lastShellOutput = msg;
            appendLog(QStringLiteral("Daemon HELLO: %1").arg(msg));
            emit shellOutputChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::launchCompanionApp() {
    if (!isConnected()) return;
    std::thread([this]() {
        std::string out, err;
        m_transport.runShellCommand("am start -n com.syncframe.link/.MainActivity >/dev/null 2>&1", out, err);
        std::this_thread::sleep_for(std::chrono::milliseconds(900));
        QMetaObject::invokeMethod(this, [this]() { probeCompanionApp(); }, Qt::QueuedConnection);
    }).detach();
}

void ConnectivityController::installCompanionApk() {
    if (m_installingCompanion) return;
    if (!isConnected()) {
        emit toastRequested(QStringLiteral("Connect phone (USB or Wi-Fi) first to install SyncFrame Link 2.0"));
        return;
    }
    QString apkPath = resolveCompanionApkPath();
    if (apkPath.isEmpty()) {
        emit toastRequested(QStringLiteral("SyncFrameLink2.apk not found in assets/apk/"));
        return;
    }

    m_installingCompanion = true;
    m_statusMessage = QStringLiteral("Installing SyncFrame Link 2.0 on phone (native push + pm install)...");
    appendLog(QStringLiteral("Installing Companion APK from %1").arg(apkPath));
    emit stateChanged();

    std::thread([this, apkPath]() {
        const std::string remoteApk = "/data/local/tmp/SyncFrameLink2.apk";
        std::string err;
        bool pushed = m_transport.pushFileStream(apkPath.toUtf8().toStdString(), remoteApk, nullptr, err, 33188u);
        if (!pushed) {
            QMetaObject::invokeMethod(this, [this, err]() {
                m_installingCompanion = false;
                m_statusMessage = QStringLiteral("APK push failed: %1").arg(QString::fromStdString(err));
                appendLog(m_statusMessage);
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }, Qt::QueuedConnection);
            return;
        }

        std::string pmOut, pmErr;
        m_transport.runShellCommand("pm install -r -g " + remoteApk + " 2>&1", pmOut, pmErr);
        bool ok = (pmOut.find("Success") != std::string::npos);
        if (!ok) {
            std::string o2, e2;
            m_transport.runShellCommand("pm install -r " + remoteApk + " 2>&1", o2, e2);
            if (o2.find("Success") != std::string::npos) { ok = true; pmOut = o2; }
            else if ((pmOut + o2).find("INSTALL_FAILED_UPDATE_INCOMPATIBLE") != std::string::npos) {
                std::string o3, e3;
                m_transport.runShellCommand("pm uninstall com.syncframe.link >/dev/null 2>&1; pm install -g " + remoteApk + " 2>&1", o3, e3);
                if (o3.find("Success") != std::string::npos) { ok = true; pmOut = o3; }
            }
            if (!ok) {
                std::string o4, e4;
                m_transport.runShellCommand(
                    "mkdir -p /sdcard/Android/data/com.syncframe.link/files/updates && "
                    "cp " + remoteApk + " /sdcard/Android/data/com.syncframe.link/files/updates/SyncFrameLink.apk && "
                    "cp " + remoteApk + " /sdcard/Download/SyncFrameLink.apk", o4, e4);
                QString ipNow = activePhoneIp();
                if (!ipNow.isEmpty()) {
                    QJsonObject uo; QString ue;
                    CompanionClient::requestJson(ipNow, QStringLiteral("CHECK_STAGED_UPDATE"), uo, ue, 1200);
                }
                pmOut = "Staged SyncFrameLink.apk for 1-Tap In-Place Update (check phone notification / SyncFrame Link banner)";
            }
        }
        { std::string rmO, rmE; m_transport.runShellCommand("rm -f " + remoteApk, rmO, rmE); }
        if (ok) {
            std::string wakeOut, wakeErr;
            m_transport.runShellCommand("am start -n com.syncframe.link/.MainActivity >/dev/null 2>&1", wakeOut, wakeErr);
            std::this_thread::sleep_for(std::chrono::milliseconds(1100));
        }

        QMetaObject::invokeMethod(this, [this, ok, pmOut]() {
            m_installingCompanion = false;
            if (ok) {
                m_companionInstalled = true;
                m_statusMessage = QStringLiteral("SyncFrame Link 2.0 installed & launched on phone!");
                appendLog(QStringLiteral("Companion APK installed successfully (pm install -r -g Success)"));
                emit stateChanged();
                emit toastRequested(m_statusMessage);
                probeCompanionApp();
            } else {
                QString reason = QString::fromStdString(pmOut).trimmed();
                m_lastShellOutput = reason;
                m_statusMessage = QStringLiteral("Install blocked by phone (enable 'Install via USB' in Developer Options): %1").arg(reason.left(90));
                appendLog(QStringLiteral("APK install error: %1").arg(reason));
                emit shellOutputChanged();
                emit stateChanged();
                emit toastRequested(m_statusMessage);
            }
        }, Qt::QueuedConnection);
    }).detach();
}

QString ConnectivityController::fullDiagnosticsText() const {
    QString raw = QStringLiteral(
        "=== SyncFrame 1.0.0 Full Diagnostics ===\n"
        "State      : %1 | USB=%2 | TLS1.3=%3 | Latency=%4 ms\n"
        "Companion  : %5 (Port 53560)\n"
        "ADB Key FP : %6 | E2E: %7 (SAS: %8)\n"
        "Device     : %9 | %10 | %11\n"
        "Quirks     : %12\n"
        "Daemon     : %13 (UID %14 | %15 | %16% | %17C | PanelOff=%18)\n"
        "Last Reply : %19\n"
        "--- Event Log (%20 entries) ---\n%21")
        .arg(sessionState())
        .arg(isUsbActive() ? "YES" : "NO")
        .arg(isTlsActive() ? "YES" : "NO")
        .arg(latencyMs())
        .arg(m_companionOnline ? "ONLINE (SyncFrame Link 2.0)" : "Offline (ADB Fallback)")
        .arg(adbKeyFingerprint())
        .arg(m_e2eVerified ? "OK" : "NO")
        .arg(m_e2eSasCode)
        .arg(m_deviceModel, m_deviceAndroid, m_deviceSoc, m_deviceQuirkNote)
        .arg(m_daemonRunning ? m_daemonVersion : QStringLiteral("Stopped"))
        .arg(m_daemonUid)
        .arg(m_daemonCodecs)
        .arg(m_daemonBattery)
        .arg(m_daemonTempC, 0, 'f', 1)
        .arg(m_phonePanelOff ? "YES" : "NO")
        .arg(m_lastShellOutput.left(180))
        .arg(m_diagLog.size())
        .arg(m_diagLog.join(QStringLiteral("\n")));
    return QString::fromStdString(syncframe::security::PrivacyMasker::redact(raw.toStdString()));
}

QString ConnectivityController::copyMaskedDiagnostics() {
    QString masked = fullDiagnosticsText();
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(masked);
    emit toastRequested(QStringLiteral("Privacy-masked diagnostics copied to clipboard"));
    return masked;
}

void ConnectivityController::openGitHubRepository() {
    QDesktopServices::openUrl(QUrl(QStringLiteral("https://github.com/syncframe-project/SyncFrame")));
}

} // namespace syncframe::transport
