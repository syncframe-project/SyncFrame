#include "MirrorController.hpp"
#include "../input/MagicInputInjector.hpp"
#include "MirrorVideoItem.hpp"

#include <QDateTime>
#include <QDir>
#include <QHash>
#include <QClipboard>
#include <QFile>
#include <QGuiApplication>
#include <QStandardPaths>
#include <Qt>
#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstdio>

namespace syncframe::video {

namespace {

QString mapIsiri9147Char(int qtKey, bool shift) {
    if (qtKey == Qt::Key_Space && shift) return QString(QChar(0x200C));
    if (qtKey == Qt::Key_Space) return QStringLiteral(" ");

    static const QHash<int, QString> kNormal = {
        {Qt::Key_Q, QStringLiteral("ض")}, {Qt::Key_W, QStringLiteral("ص")}, {Qt::Key_E, QStringLiteral("ث")},
        {Qt::Key_R, QStringLiteral("ق")}, {Qt::Key_T, QStringLiteral("ف")}, {Qt::Key_Y, QStringLiteral("غ")},
        {Qt::Key_U, QStringLiteral("ع")}, {Qt::Key_I, QStringLiteral("ه")}, {Qt::Key_O, QStringLiteral("خ")},
        {Qt::Key_P, QStringLiteral("ح")}, {Qt::Key_BracketLeft, QStringLiteral("ج")}, {Qt::Key_BracketRight, QStringLiteral("چ")},
        {Qt::Key_A, QStringLiteral("ش")}, {Qt::Key_S, QStringLiteral("س")}, {Qt::Key_D, QStringLiteral("ی")},
        {Qt::Key_F, QStringLiteral("ب")}, {Qt::Key_G, QStringLiteral("ل")}, {Qt::Key_H, QStringLiteral("ا")},
        {Qt::Key_J, QStringLiteral("ت")}, {Qt::Key_K, QStringLiteral("ن")}, {Qt::Key_L, QStringLiteral("م")},
        {Qt::Key_Semicolon, QStringLiteral("ک")}, {Qt::Key_Apostrophe, QStringLiteral("گ")}, {Qt::Key_Backslash, QStringLiteral("پ")},
        {Qt::Key_Z, QStringLiteral("ظ")}, {Qt::Key_X, QStringLiteral("ط")}, {Qt::Key_C, QStringLiteral("ز")},
        {Qt::Key_V, QStringLiteral("ر")}, {Qt::Key_B, QStringLiteral("ذ")}, {Qt::Key_N, QStringLiteral("د")},
        {Qt::Key_M, QStringLiteral("ئ")}, {Qt::Key_Comma, QStringLiteral("و")}, {Qt::Key_Period, QStringLiteral(".")},
        {Qt::Key_Slash, QStringLiteral("/")},
        {Qt::Key_0, QStringLiteral("۰")}, {Qt::Key_1, QStringLiteral("۱")}, {Qt::Key_2, QStringLiteral("۲")},
        {Qt::Key_3, QStringLiteral("۳")}, {Qt::Key_4, QStringLiteral("۴")}, {Qt::Key_5, QStringLiteral("۵")},
        {Qt::Key_6, QStringLiteral("۶")}, {Qt::Key_7, QStringLiteral("۷")}, {Qt::Key_8, QStringLiteral("۸")},
        {Qt::Key_9, QStringLiteral("۹")}
    };
    static const QHash<int, QString> kShift = {
        {Qt::Key_C, QStringLiteral("ژ")}, {Qt::Key_H, QStringLiteral("آ")}, {Qt::Key_M, QStringLiteral("ء")},
        {Qt::Key_N, QStringLiteral("أ")}, {Qt::Key_G, QStringLiteral("أ")}, {Qt::Key_V, QStringLiteral("ؤ")},
        {Qt::Key_D, QStringLiteral("ي")}, {Qt::Key_T, QStringLiteral("،")}, {Qt::Key_Y, QStringLiteral("؛")},
        {Qt::Key_Slash, QStringLiteral("؟")}, {Qt::Key_B, QString(QChar(0x200C))}
    };
    if (shift && kShift.contains(qtKey)) return kShift.value(qtKey);
    if (kNormal.contains(qtKey)) return kNormal.value(qtKey);
    return QString();
}

int qtSpecialKeyToAndroid(int qtKey) {
    switch (qtKey) {
        case Qt::Key_Return:
        case Qt::Key_Enter:     return 66;
        case Qt::Key_Backspace: return 67;
        case Qt::Key_Delete:    return 112;
        case Qt::Key_Escape:    return 4;
        case Qt::Key_Tab:       return 61;
        case Qt::Key_Up:        return 19;
        case Qt::Key_Down:      return 20;
        case Qt::Key_Left:      return 21;
        case Qt::Key_Right:     return 22;
        case Qt::Key_Home:      return 122;
        case Qt::Key_End:       return 123;
        case Qt::Key_PageUp:    return 92;
        case Qt::Key_PageDown:  return 93;
        default:                return 0;
    }
}

int qtAsciiKeyToAndroid(int qtKey) {
    if (qtKey >= Qt::Key_A && qtKey <= Qt::Key_Z) return 29 + (qtKey - Qt::Key_A);
    if (qtKey >= Qt::Key_0 && qtKey <= Qt::Key_9) return 7 + (qtKey - Qt::Key_0);
    switch (qtKey) {
        case Qt::Key_Space:        return 62;
        case Qt::Key_Comma:        return 55;
        case Qt::Key_Period:       return 56;
        case Qt::Key_Minus:        return 69;
        case Qt::Key_Equal:        return 70;
        case Qt::Key_BracketLeft:  return 71;
        case Qt::Key_BracketRight: return 72;
        case Qt::Key_Backslash:    return 73;
        case Qt::Key_Semicolon:    return 74;
        case Qt::Key_Apostrophe:   return 75;
        case Qt::Key_Slash:        return 76;
        case Qt::Key_At:           return 77;
        case Qt::Key_Plus:         return 81;
        default:                   return 0;
    }
}

} // namespace

MirrorController::MirrorController(syncframe::transport::ConnectivityController* netCtrl,
                                   syncframe::core::AppState* appState,
                                   QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_appState(appState) {
    connect(&m_magicUdp, &QUdpSocket::readyRead, this, &MirrorController::onMagicUdpPacket);
    m_keepAwakeTimer.setInterval(15000);
    connect(&m_keepAwakeTimer, &QTimer::timeout, this, [this]() {
        if (m_streaming.load()) enqueueControlCommand("STAY_AWAKE_PULSE", false);
    });
}

MirrorController::~MirrorController() { stopAllDexSlots(); stopMirror(); m_magicUdp.close(); }

void MirrorController::setPersianKeyboardMode(bool v) {
    if (m_persianKbMode == v) return;
    m_persianKbMode = v;
    emit mirrorChanged();
    emit toastRequested(v ? QStringLiteral("Physical Keyboard: Persian ISIRI-9147 (گ پ ژ چ)")
                          : QStringLiteral("Physical Keyboard: System Layout (EN / Windows FA)"));
}

void MirrorController::joinWorkerThread() {
    m_stopFlag = true;
    ++m_sessionId;
    std::thread old;
    { std::lock_guard<std::mutex> lk(m_workerMutex); old = std::move(m_worker); }
    if (old.joinable()) old.join();
}

void MirrorController::enqueueControlCommand(const std::string& cmd, bool coalesceMove) {
    if (m_streaming.load()) {
        std::lock_guard<std::mutex> lk(m_cmdMutex);
        if (coalesceMove && !m_cmdQueue.empty() && m_cmdQueue.back().rfind("INJECT_TOUCH 2 ", 0) == 0) {
            m_cmdQueue.back() = cmd;
            return;
        }
        if (m_cmdQueue.size() < 64) m_cmdQueue.push_back(cmd);
    } else if (m_netCtrl && m_netCtrl->isConnected()) {
        m_netCtrl->sendDaemonCommandDirect(QString::fromStdString(cmd));
    }
}

void MirrorController::startMirror(const QString& targetChannel) {
    QString chan = targetChannel.isEmpty() ? QStringLiteral("mirror") : targetChannel;
    if (m_streaming.load() && m_targetChannel == chan) return;
    if (!m_netCtrl || !m_netCtrl->isConnected()) {
        emit toastRequested(QStringLiteral("Connect phone (USB or Wi-Fi) & start Daemon first"));
        return;
    }
    if (!m_netCtrl->daemonRunning()) {
        emit toastRequested(QStringLiteral("Deploy & start syncframe-daemon.jar first"));
        return;
    }

    joinWorkerThread();
    {
        std::lock_guard<std::mutex> lk(m_cmdMutex);
        m_cmdQueue.clear();
        m_cmdQueue.push_back("STAY_AWAKE_ON");
        if (chan == QStringLiteral("mirror") && m_appState && m_appState->autoScreenOffOnMirror()) {
            m_cmdQueue.push_back("SCREEN_OFF");
            m_localPanelOff = true;
            m_autoDimmedPanel = true;
        } else {
            m_localPanelOff = m_netCtrl->phonePanelOff();
            m_autoDimmedPanel = false;
        }
    }

    const uint64_t mySession = ++m_sessionId;
    m_targetChannel = chan;
    m_stopFlag = false;
    m_streaming = true;
    m_streamFps = 0;
    m_keepAwakeTimer.start();
    m_mirrorStatus = QStringLiteral("Connecting native H.265/AV1 GPU stream...");
    emit mirrorChanged();

    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, mySession, chan]() {
        VideoDecoder decoder;
        decoder.initialize(VideoCodecId::Hevc, true);
        VideoCodecId lastCodec = VideoCodecId::Hevc;
        bool announcedBackend = false;

        VideoStreamAssembler assembler;
        int frameCount = 0;
        auto fpsWinStart = std::chrono::steady_clock::now();

        std::string err;
        auto onVidBytes = [&](const uint8_t* bytes, size_t len) {
                if (m_sessionId.load() != mySession) return;
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
                    if (m_sessionId.load() != mySession) return;
                    m_lastCodec = au.codec;
                    if (m_recording.load()) m_mp4Recorder.writeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), static_cast<int64_t>(au.ptsUs), (au.flags & 2) != 0, (au.flags & 1) != 0);
                    QImage rgba;
                    if (decoder.decodeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
                        if (auto* item = MirrorVideoItem::instanceForChannel(chan)) item->presentFrameThreadSafe(rgba);
                        if (!announcedBackend || lastCodec != au.codec) {
                            announcedBackend = true; lastCodec = au.codec;
                            QString decName = QString::fromStdString(decoder.activeDecoderName());
                            QMetaObject::invokeMethod(this, [this, mySession, decName]() {
                                if (m_sessionId.load() != mySession) return;
                                m_decoderBackend = decName; m_mirrorStatus = QStringLiteral("Live ") + decName;
                                emit mirrorChanged();
                            }, Qt::QueuedConnection);
                        }
                        ++frameCount;
                        int fw = rgba.width(), fh = rgba.height();
                        auto now = std::chrono::steady_clock::now();
                        auto elapsedMs = std::chrono::duration_cast<std::chrono::milliseconds>(now - fpsWinStart).count();
                        int nextFps = -1;
                        if (elapsedMs >= 1000) {
                            nextFps = static_cast<int>(std::lround(frameCount * 1000.0 / static_cast<double>(elapsedMs)));
                            frameCount = 0; fpsWinStart = now;
                        }
                        if (nextFps >= 0 || fw != m_videoW || fh != m_videoH) {
                            QMetaObject::invokeMethod(this, [this, mySession, fw, fh, nextFps]() {
                                if (m_sessionId.load() != mySession) return;
                                bool stChanged = (m_videoW != fw || m_videoH != fh);
                                m_videoW = fw; m_videoH = fh;
                                if (nextFps >= 0) { m_streamFps = nextFps; stChanged = true; }
                                if (stChanged) emit statsChanged();
                            }, Qt::QueuedConnection);
                        }
                    }
                }
        };
        auto popCmd = [&](std::string& outCmd) -> bool {
            std::lock_guard<std::mutex> lkCmd(m_cmdMutex);
            if (m_cmdQueue.empty()) return false;
            outCmd = std::move(m_cmdQueue.front()); m_cmdQueue.pop_front();
            return true;
        };
        if (chan == QStringLiteral("dex_app")) {
            m_netCtrl->runDexVideoLoop(m_stopFlag, onVidBytes, popCmd, err);
        } else {
            m_netCtrl->runVideoMirrorLoop(m_stopFlag, onVidBytes, popCmd, err);
        }

        QMetaObject::invokeMethod(this, [this, mySession, err]() {
            if (m_sessionId.load() != mySession) return;
            m_streaming = false; m_streamFps = 0;
            m_mirrorStatus = m_stopFlag.load() ? QStringLiteral("Mirror stopped") : QStringLiteral("Mirror ended: %1").arg(QString::fromStdString(err));
            emit mirrorChanged(); emit statsChanged();
        }, Qt::QueuedConnection);
    });
}

void MirrorController::stopMirror(bool restorePanel) {
    if (m_recording.load()) { m_recording.store(false); m_mp4Recorder.stop(); }
    m_keepAwakeTimer.stop();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("UHID_OFF"));
    bool shouldRestorePanel = restorePanel && (m_autoDimmedPanel || m_localPanelOff);
    m_autoDimmedPanel = false; m_localPanelOff = false;
    joinWorkerThread();
    m_streaming = false; m_streamFps = 0;
    if (auto* item = MirrorVideoItem::instanceForChannel(m_targetChannel)) item->clearFrame();
    if (shouldRestorePanel && m_netCtrl && m_netCtrl->isConnected() && m_netCtrl->daemonRunning()) {
        m_netCtrl->sendDaemonCommandDirect(QStringLiteral("SCREEN_ON"));
    }
    emit mirrorChanged(); emit statsChanged();
}

void MirrorController::rotateDisplay() { m_rotTurns = (m_rotTurns + 1) % 4; emit mirrorChanged(); }
void MirrorController::sendKey(int androidKeyCode) { enqueueControlCommand("INJECT_KEY " + std::to_string(androidKeyCode), false); }

void MirrorController::sendPersianText(const QString& text) {
    if (text.isEmpty()) return;
    QByteArray b64 = text.toUtf8().toBase64();
    enqueueControlCommand("INJECT_TEXT_B64 " + std::string(b64.constData(), static_cast<size_t>(b64.size())), false);
}

int MirrorController::qtKeyToHidUsage(int qtKey) {
    if (qtKey >= Qt::Key_A && qtKey <= Qt::Key_Z) return 0x04 + (qtKey - Qt::Key_A);
    if (qtKey >= Qt::Key_1 && qtKey <= Qt::Key_9) return 0x1E + (qtKey - Qt::Key_1);
    switch (qtKey) {
        case Qt::Key_0:            return 0x27;
        case Qt::Key_Return:
        case Qt::Key_Enter:        return 0x28;
        case Qt::Key_Escape:       return 0x29;
        case Qt::Key_Backspace:    return 0x2A;
        case Qt::Key_Tab:          return 0x2B;
        case Qt::Key_Space:        return 0x2C;
        case Qt::Key_Minus:        return 0x2D;
        case Qt::Key_Equal:        return 0x2E;
        case Qt::Key_BracketLeft:  return 0x2F;
        case Qt::Key_BracketRight: return 0x30;
        case Qt::Key_Backslash:    return 0x31;
        case Qt::Key_Semicolon:    return 0x33;
        case Qt::Key_Apostrophe:   return 0x34;
        case Qt::Key_Comma:        return 0x36;
        case Qt::Key_Period:       return 0x37;
        case Qt::Key_Slash:        return 0x38;
        case Qt::Key_Delete:       return 0x4C;
        case Qt::Key_Right:        return 0x4F;
        case Qt::Key_Left:         return 0x50;
        case Qt::Key_Down:         return 0x51;
        case Qt::Key_Up:           return 0x52;
        default:                   return 0;
    }
}

bool MirrorController::handlePhysicalKeyPress(int qtKey, int qtModifiers, const QString& text) {
    if (!m_netCtrl || !m_netCtrl->isConnected()) return false;
    const bool ctrl  = (qtModifiers & Qt::ControlModifier) != 0;
    const bool shift = (qtModifiers & Qt::ShiftModifier) != 0;
    const bool alt   = (qtModifiers & Qt::AltModifier) != 0;

    if (ctrl && shift && qtKey == Qt::Key_P) { setPersianKeyboardMode(!m_persianKbMode); return true; }

    int hidUsage = qtKeyToHidUsage(qtKey);
    if (m_uhidFocused.load() && hidUsage > 0 && !m_persianKbMode) {
        int modMask = (ctrl ? 0x01 : 0) | (shift ? 0x02 : 0) | (alt ? 0x04 : 0);
        bool isAsciiOrControl = text.isEmpty() || text.at(0).unicode() < 128;
        if (isAsciiOrControl) {
            enqueueControlCommand("UHID_KEY " + std::to_string(modMask) + " " + std::to_string(hidUsage), false);
            return true;
        }
    }

    int specialKc = qtSpecialKeyToAndroid(qtKey);
    if (specialKc > 0) { enqueueControlCommand("INJECT_KEY " + std::to_string(specialKc), false); return true; }

    if (ctrl && !alt) {
        int kc = qtAsciiKeyToAndroid(qtKey);
        if (kc > 0) {
            constexpr int kMetaCtrl = 0x1000 | 0x2000;
            enqueueControlCommand("INJECT_KEY_META " + std::to_string(kc) + " " + std::to_string(kMetaCtrl), false);
            return true;
        }
    }

    if (m_persianKbMode && !ctrl && !alt) {
        QString faChar = mapIsiri9147Char(qtKey, shift);
        if (!faChar.isEmpty()) { sendPersianText(faChar); return true; }
    }

    if (!text.isEmpty() && !ctrl && !alt) {
        QChar ch = text.at(0);
        if (ch.unicode() >= 128 || ch.unicode() == 0x200C) { sendPersianText(text); return true; }
        if (ch.isPrint()) {
            int kc = qtAsciiKeyToAndroid(qtKey);
            if (kc > 0) {
                int meta = (shift || ch.isUpper()) ? (0x01 | 0x40) : 0;
                if (meta != 0) enqueueControlCommand("INJECT_KEY_META " + std::to_string(kc) + " " + std::to_string(meta), false);
                else enqueueControlCommand("INJECT_KEY " + std::to_string(kc), false);
                return true;
            }
            sendPersianText(text);
            return true;
        }
    }
    return false;
}

void MirrorController::handlePointerEvent(int action, double mouseX, double mouseY, double viewW, double viewH) {
    bool clampOutside = (action != 0);
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns, clampOutside);
    if (!mp.inside) return;
    char buf[96];
    std::snprintf(buf, sizeof(buf), (m_targetChannel == QStringLiteral("dex_app")) ? "INJECT_TOUCH %d %.5f %.5f dex" : "INJECT_TOUCH %d %.5f %.5f", action, mp.normX, mp.normY);
    enqueueControlCommand(buf, action == 2);
}

void MirrorController::handleWheelScroll(double mouseX, double mouseY, double viewW, double viewH, double deltaY) {
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns);
    if (!mp.inside) return;
    double vScroll = (deltaY > 0) ? 1.5 : -1.5;
    char buf[96];
    std::snprintf(buf, sizeof(buf), (m_targetChannel == QStringLiteral("dex_app")) ? "INJECT_SCROLL %.5f %.5f %.2f dex" : "INJECT_SCROLL %.5f %.5f %.2f", mp.normX, mp.normY, vScroll);
    enqueueControlCommand(buf, false);
}

void MirrorController::togglePhonePanelOff() {
    if (!m_netCtrl) return;
    if (m_streaming.load()) {
        m_localPanelOff = !m_localPanelOff;
        enqueueControlCommand(m_localPanelOff ? "SCREEN_OFF" : "SCREEN_ON", false);
        emit toastRequested(m_localPanelOff ? QStringLiteral("Sent Screen OFF via live stream") : QStringLiteral("Sent Screen ON via live stream"));
    } else {
        m_netCtrl->togglePhoneScreenOff();
    }
}

void MirrorController::takeScreenshot() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) return;
    std::thread([this]() {
        std::string shOut, shErr; std::vector<uint8_t> bytes;
        bool ok = m_netCtrl->runShellSync("screencap -p /data/local/tmp/sf_mirror_shot.png", shOut, shErr) &&
                  m_netCtrl->pullBytesSync("/data/local/tmp/sf_mirror_shot.png", bytes, shErr);
        QMetaObject::invokeMethod(this, [this, ok, bytes]() {
            if (!ok || bytes.empty()) { emit toastRequested(QStringLiteral("Screenshot failed")); return; }
            QImage img; img.loadFromData(bytes.data(), static_cast<int>(bytes.size()));
            if (!img.isNull() && QGuiApplication::clipboard()) QGuiApplication::clipboard()->setImage(img);
            QString picDir = QStandardPaths::writableLocation(QStandardPaths::PicturesLocation);
            if (picDir.isEmpty()) picDir = QDir::homePath();
            QString outDir = QDir(picDir).filePath(QStringLiteral("SyncFrame_Screenshots"));
            QDir().mkpath(outDir);
            QString outPath = QDir(outDir).filePath(QStringLiteral("SyncFrame_%1.png").arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
            img.save(outPath);
            emit toastRequested(QStringLiteral("Screenshot copied to Clipboard & saved!"));
        }, Qt::QueuedConnection);
    }).detach();
}

void MirrorController::expandPhoneNotifications() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) return;
    std::thread([this]() { std::string o, e; m_netCtrl->runShellSync("cmd statusbar expand-notifications", o, e); }).detach();
}

void MirrorController::expandPhoneQuickSettings() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) return;
    std::thread([this]() { std::string o, e; m_netCtrl->runShellSync("cmd statusbar expand-settings", o, e); }).detach();
}

void MirrorController::toggleRecording() {
    if (m_recording.load()) {
        m_recording.store(false); m_mp4Recorder.stop(); emit mirrorChanged();
        emit toastRequested(QStringLiteral("MP4 Recording saved to Videos/SyncFrameRecordings!"));
    } else {
        if (!m_streaming.load()) { emit toastRequested(QStringLiteral("Start Mirror first to record MP4")); return; }
        QString vids = QStandardPaths::writableLocation(QStandardPaths::MoviesLocation);
        if (vids.isEmpty()) vids = QDir::homePath();
        QString outDir = QDir(vids).filePath(QStringLiteral("SyncFrameRecordings")); QDir().mkpath(outDir);
        QString outPath = QDir(outDir).filePath(QStringLiteral("Mirror_%1.mp4").arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
        if (m_mp4Recorder.start(outPath, m_lastCodec, std::max(720, m_videoW), std::max(720, m_videoH), 60)) {
            m_recording.store(true); emit toastRequested(QStringLiteral("Recording real MP4 video -> Videos/SyncFrameRecordings"));
        } else { emit toastRequested(QStringLiteral("Failed to start MP4 recorder")); }
        emit mirrorChanged();
    }
}

void MirrorController::cycleDockEdge() { m_dockEdge = (m_dockEdge + 1) % 4; emit mirrorChanged(); }

void MirrorController::setUhidFocus(bool focused) {
    m_uhidFocused.store(focused);
    if (!m_netCtrl || !m_netCtrl->daemonRunning()) return;
    enqueueControlCommand(focused ? "UHID_ON" : "UHID_OFF", false);
}

void MirrorController::startDexSlot(int slot) {
    if (slot < 0 || slot >= 3) return;
    if (!m_netCtrl || !m_netCtrl->isConnected() || !m_netCtrl->daemonRunning()) return;
    stopDexSlot(slot);

    std::lock_guard<std::mutex> lk(m_dexSlotsMutex);
    auto& st = m_dexSlots[slot];
    st.stopFlag = false; st.active = true;
    QString chanId = QStringLiteral("dex_app_%1").arg(slot);

    st.worker = std::thread([this, slot, chanId]() {
        VideoDecoder decoder;
        decoder.initialize(VideoCodecId::Hevc, true);
        VideoStreamAssembler assembler;
        std::string err;
        m_netCtrl->runDexSlotVideoLoop(
            slot, m_dexSlots[slot].stopFlag,
            [this, slot, chanId, &decoder, &assembler](const uint8_t* bytes, size_t len) {
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
                    QImage rgba;
                    if (decoder.decodeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
                        m_dexSlots[slot].videoW.store(rgba.width());
                        m_dexSlots[slot].videoH.store(rgba.height());
                        if (auto* item = MirrorVideoItem::instanceForChannel(chanId)) item->presentFrameThreadSafe(rgba);
                    }
                }
            },
            nullptr, err);
        m_dexSlots[slot].active = false;
    });
}

void MirrorController::stopDexSlot(int slot) {
    if (slot < 0 || slot >= 3) return;
    std::thread old;
    { std::lock_guard<std::mutex> lk(m_dexSlotsMutex); m_dexSlots[slot].stopFlag = true; old = std::move(m_dexSlots[slot].worker); }
    if (old.joinable()) old.join();
    m_dexSlots[slot].active = false;
    if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("dex_app_%1").arg(slot))) item->clearFrame();
}

void MirrorController::stopAllDexSlots() { for (int s = 0; s < 3; ++s) stopDexSlot(s); }

void MirrorController::handleDexSlotPointer(int slot, int action, double mouseX, double mouseY, double viewW, double viewH) {
    if (slot < 0 || slot >= 3 || !m_netCtrl || !m_netCtrl->daemonRunning()) return;
    int vw = m_dexSlots[slot].videoW.load(), vh = m_dexSlots[slot].videoH.load();
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, vw, vh, 0, action != 0);
    if (!mp.inside) return;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_TOUCH %d %.5f %.5f dex:%d", action, mp.normX, mp.normY, slot);
    m_netCtrl->sendDaemonCommandDirect(QString::fromLatin1(buf));
}

void MirrorController::handleDexSlotScroll(int slot, double mouseX, double mouseY, double viewW, double viewH, double deltaY) {
    if (slot < 0 || slot >= 3 || !m_netCtrl || !m_netCtrl->daemonRunning()) return;
    int vw = m_dexSlots[slot].videoW.load(), vh = m_dexSlots[slot].videoH.load();
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, vw, vh, 0);
    if (!mp.inside) return;
    double vScroll = (deltaY > 0) ? 1.5 : -1.5;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_SCROLL %.5f %.5f %.2f dex:%d", mp.normX, mp.normY, vScroll, slot);
    m_netCtrl->sendDaemonCommandDirect(QString::fromLatin1(buf));
}

void MirrorController::toggleMagicInput() {
    m_magicActive = !m_magicActive;
    if (m_magicActive) {
        if (m_magicUdp.state() != QAbstractSocket::BoundState) m_magicUdp.bind(QHostAddress::AnyIPv4, 53555, QUdpSocket::ShareAddress);
        emit toastRequested(QStringLiteral("MagicUDP active on port 53555"));
    } else {
        m_magicUdp.close();
        emit toastRequested(QStringLiteral("Magic Input paused"));
    }
    emit exclusiveChanged();
}

void MirrorController::applyFourPointCalibration(double x0, double y0, double x1, double y1,
                                                 double x2, double y2, double x3, double y3) {
    std::array<syncframe::input::Point2D, 4> src = {{{0.0, 0.0}, {1.0, 0.0}, {1.0, 1.0}, {0.0, 1.0}}};
    std::array<syncframe::input::Point2D, 4> dst = {{{x0, y0}, {x1, y1}, {x2, y2}, {x3, y3}}};
    if (m_homography.calibrate(src, dst)) {
        emit exclusiveChanged();
        emit toastRequested(QStringLiteral("Magic Input 4-point Homography calibrated!"));
    } else {
        emit toastRequested(QStringLiteral("Invalid calibration points"));
    }
}

void MirrorController::setLaserActive(bool v) { if (m_laserActive == v) return; m_laserActive = v; emit exclusiveChanged(); }
void MirrorController::updateLaserPointer(double normX, double normY) { m_laserX = std::clamp(normX, 0.0, 1.0); m_laserY = std::clamp(normY, 0.0, 1.0); emit laserMoved(); }

void MirrorController::onMagicUdpPacket() {
    while (m_magicUdp.hasPendingDatagrams()) {
        QByteArray dg;
        dg.resize(static_cast<int>(m_magicUdp.pendingDatagramSize()));
        m_magicUdp.readDatagram(dg.data(), dg.size());
        QString s = QString::fromUtf8(dg).trimmed();
        QStringList parts = s.split(' ', Qt::SkipEmptyParts);
        if (parts.size() >= 3 && parts[0] == QStringLiteral("LASER")) {
            auto p = m_homography.project({parts[1].toDouble(), parts[2].toDouble()});
            updateLaserPointer(p.x, p.y); if (!m_laserActive) setLaserActive(true);
        } else if (parts.size() >= 1 && parts[0] == QStringLiteral("LASER_ON")) setLaserActive(true);
        else if (parts.size() >= 1 && parts[0] == QStringLiteral("LASER_OFF")) setLaserActive(false);
        else if (m_appState && !m_appState->magicInputEnabled()) continue;
        else if (parts.size() >= 3 && parts[0] == QStringLiteral("MOVE")) syncframe::input::MagicInputInjector::moveMouseRelative(parts[1].toDouble(), parts[2].toDouble(), m_appState ? m_appState->magicSensitivity() : 1.2);
        else if (parts.size() >= 2 && parts[0] == QStringLiteral("CLICK")) syncframe::input::MagicInputInjector::clickMouse(parts[1] == QStringLiteral("right"), false);
        else if (parts.size() >= 2 && parts[0] == QStringLiteral("DBLCLICK")) syncframe::input::MagicInputInjector::clickMouse(parts[1] == QStringLiteral("right"), true);
        else if (parts.size() >= 2 && parts[0] == QStringLiteral("SCROLL")) syncframe::input::MagicInputInjector::scrollWheel(parts[1].toInt());
        else if (parts.size() >= 2 && parts[0] == QStringLiteral("SLIDE")) { if (!m_appState || m_appState->magicVolSlides()) syncframe::input::MagicInputInjector::sendPresenterSlideKey(parts[1] == QStringLiteral("next")); }
    }
}

} // namespace syncframe::video
