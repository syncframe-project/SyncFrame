#include "CompanionClient.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QTcpSocket>
#include <algorithm>
#include <chrono>
#include <cstring>
#include <mutex>

namespace syncframe::transport {
namespace {
std::mutex gE2eRegMutex; QString gE2eHost; syncframe::security::SecureChannel* gE2eChan = nullptr;
bool isE2eSupportedCmd(const QString& cmd) {
    return cmd == QStringLiteral("PING") || cmd == QStringLiteral("HELLO") || cmd == QStringLiteral("HEARTBEAT") ||
           cmd == QStringLiteral("NOTIFS") || cmd == QStringLiteral("CLIP_GET_B64") ||
           cmd.startsWith(QStringLiteral("CLIP_SET_B64 ")) || cmd.startsWith(QStringLiteral("SYNC_THEME ")) ||
           cmd.startsWith(QStringLiteral("DND ")) || cmd.startsWith(QStringLiteral("DISMISS_NOTIF ")) ||
           cmd.startsWith(QStringLiteral("REPLY_NOTIF ")) || cmd.startsWith(QStringLiteral("MKDIR ")) ||
           cmd.startsWith(QStringLiteral("DELETE ")) || cmd.startsWith(QStringLiteral("WIDGET_BIND ")) || cmd.startsWith(QStringLiteral("WIDGET_TAP ")) || cmd.startsWith(QStringLiteral("WIDGET_UNBIND ")) || cmd == QStringLiteral("CHECK_STAGED_UPDATE");
}
} // namespace
void CompanionClient::registerGlobalE2EChannel(const QString& host, syncframe::security::SecureChannel* channel) {
    std::lock_guard<std::mutex> lk(gE2eRegMutex); gE2eHost = host; gE2eChan = channel;
}

namespace {

void configureHighSpeedSocket(QTcpSocket& sock) {
    sock.setSocketOption(QAbstractSocket::LowDelayOption, 1);
    sock.setSocketOption(QAbstractSocket::SendBufferSizeSocketOption, 1048576);
    sock.setSocketOption(QAbstractSocket::ReceiveBufferSizeSocketOption, 1048576);
    sock.setReadBufferSize(2 * 1048576);
}

bool readLineFromSocket(QTcpSocket& sock, QByteArray& outLine, int timeoutMs) {
    outLine.clear();
    while (true) {
        if (sock.canReadLine()) {
            outLine = sock.readLine();
            while (outLine.endsWith('\n') || outLine.endsWith('\r')) outLine.chop(1);
            return true;
        }
        if (!sock.waitForReadyRead(timeoutMs)) return false;
    }
}

bool writeAllFlush(QTcpSocket& sock, const char* data, qint64 len, int timeoutMs) {
    qint64 written = 0;
    while (written < len) {
        qint64 n = sock.write(data + written, len - written);
        if (n < 0) return false;
        written += n;
        if (!sock.waitForBytesWritten(timeoutMs)) return false;
    }
    return true;
}

} // namespace

bool CompanionClient::requestJson(const QString& host, const QString& commandLine,
                                  QJsonObject& outJson, QString& outError, int timeoutMs) {
    if (!commandLine.startsWith(QStringLiteral("E2E_")) && isE2eSupportedCmd(commandLine)) {
        syncframe::security::SecureChannel* ch = nullptr;
        { std::lock_guard<std::mutex> lk(gE2eRegMutex); if (gE2eChan && gE2eChan->isEstablished() && gE2eHost == host) ch = gE2eChan; }
        if (ch) return requestJsonE2E(host, *ch, commandLine, outJson, outError, timeoutMs);
    }
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(timeoutMs)) { outError = sock.errorString(); return false; }
    sock.setSocketOption(QAbstractSocket::LowDelayOption, 1);

    QByteArray req = (commandLine + QStringLiteral("\n")).toUtf8();
    if (!writeAllFlush(sock, req.constData(), req.size(), timeoutMs)) { outError = QStringLiteral("Write failed"); return false; }

    QByteArray respLine;
    if (!readLineFromSocket(sock, respLine, timeoutMs)) { outError = QStringLiteral("Timed out waiting for SyncFrame Link 2.0"); return false; }

    QJsonParseError pe{};
    QJsonDocument doc = QJsonDocument::fromJson(respLine, &pe);
    if (pe.error != QJsonParseError::NoError || !doc.isObject()) { outError = QStringLiteral("Invalid JSON from Companion App"); return false; }
    outJson = doc.object();
    return outJson.value(QStringLiteral("ok")).toBool(false);
}

bool CompanionClient::pullBinaryToFile(const QString& host, const QString& commandLine,
                                       const QString& localDestDir, QString& outSavedPath,
                                       const std::function<void(int64_t, int64_t)>& progressCb,
                                       QString& outError) {
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(3500)) { outError = sock.errorString(); return false; }
    configureHighSpeedSocket(sock);

    QByteArray req = (commandLine + QStringLiteral("\n")).toUtf8();
    if (!writeAllFlush(sock, req.constData(), req.size(), 3500)) { outError = QStringLiteral("Send failed"); return false; }

    QByteArray hdrLine;
    if (!readLineFromSocket(sock, hdrLine, 5000)) { outError = QStringLiteral("No response"); return false; }
    QJsonObject hdr = QJsonDocument::fromJson(hdrLine).object();
    if (!hdr.value(QStringLiteral("ok")).toBool(false)) {
        outError = hdr.value(QStringLiteral("error")).toString(QStringLiteral("Phone returned error"));
        return false;
    }

    int64_t totalSize = static_cast<int64_t>(hdr.value(QStringLiteral("size")).toDouble(0));
    QString fileName = hdr.value(QStringLiteral("name")).toString(QStringLiteral("downloaded_file.bin"));
    QDir().mkpath(localDestDir);
    outSavedPath = QDir(localDestDir).filePath(fileName);

    QFile outFile(outSavedPath);
    if (!outFile.open(QIODevice::WriteOnly | QIODevice::Truncate)) { outError = QStringLiteral("Cannot create local file"); return false; }

    int64_t received = 0;
    auto lastCb = std::chrono::steady_clock::now();
    while (received < totalSize) {
        if (sock.bytesAvailable() == 0 && !sock.waitForReadyRead(10000)) { outError = QStringLiteral("Transfer interrupted"); return false; }
        qint64 want = std::min<qint64>(524288, totalSize - received);
        QByteArray chunk = sock.read(want);
        if (chunk.isEmpty()) continue;
        outFile.write(chunk);
        received += chunk.size();
        if (progressCb) {
            auto now = std::chrono::steady_clock::now();
            if (received == totalSize || std::chrono::duration_cast<std::chrono::milliseconds>(now - lastCb).count() >= 90) {
                lastCb = now;
                progressCb(received, std::max<int64_t>(1, totalSize));
            }
        }
    }
    outFile.flush();
    return true;
}

bool CompanionClient::pullBinaryToBytes(const QString& host, const QString& commandLine,
                                        QByteArray& outBytes,
                                        const std::function<void(int64_t, int64_t)>& progressCb,
                                        QString& outError) {
    outBytes.clear();
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(3500)) { outError = sock.errorString(); return false; }
    configureHighSpeedSocket(sock);

    QByteArray req = (commandLine + QStringLiteral("\n")).toUtf8();
    if (!writeAllFlush(sock, req.constData(), req.size(), 3500)) { outError = QStringLiteral("Send failed"); return false; }

    QByteArray hdrLine;
    if (!readLineFromSocket(sock, hdrLine, 5000)) { outError = QStringLiteral("No response"); return false; }
    QJsonObject hdr = QJsonDocument::fromJson(hdrLine).object();
    if (!hdr.value(QStringLiteral("ok")).toBool(false)) {
        outError = hdr.value(QStringLiteral("error")).toString(QStringLiteral("Phone returned error"));
        return false;
    }

    int64_t totalSize = static_cast<int64_t>(hdr.value(QStringLiteral("size")).toDouble(0));
    if (totalSize > 0 && totalSize < 512LL * 1024LL * 1024LL) outBytes.reserve(static_cast<int>(totalSize));

    int64_t received = 0;
    auto lastCb = std::chrono::steady_clock::now();
    while (received < totalSize) {
        if (sock.bytesAvailable() == 0 && !sock.waitForReadyRead(10000)) { outError = QStringLiteral("Transfer interrupted"); return false; }
        qint64 want = std::min<qint64>(524288, totalSize - received);
        QByteArray chunk = sock.read(want);
        if (chunk.isEmpty()) continue;
        outBytes.append(chunk);
        received += chunk.size();
        if (progressCb) {
            auto now = std::chrono::steady_clock::now();
            if (received == totalSize || std::chrono::duration_cast<std::chrono::milliseconds>(now - lastCb).count() >= 90) {
                lastCb = now;
                progressCb(received, std::max<int64_t>(1, totalSize));
            }
        }
    }
    return true;
}

bool CompanionClient::streamBinaryProgressive(const QString& host, const QString& commandLine,
                                              const std::atomic<bool>& stopFlag,
                                              const std::function<void(int64_t)>& onHeader,
                                              const std::function<void(const uint8_t*, size_t)>& onChunk,
                                              QString& outError) {
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(3500)) { outError = sock.errorString(); return false; }
    configureHighSpeedSocket(sock);

    QByteArray req = (commandLine + QStringLiteral("\n")).toUtf8();
    if (!writeAllFlush(sock, req.constData(), req.size(), 3500)) { outError = QStringLiteral("Send failed"); return false; }

    QByteArray hdrLine;
    if (!readLineFromSocket(sock, hdrLine, 5000)) { outError = QStringLiteral("No response"); return false; }
    QJsonObject hdr = QJsonDocument::fromJson(hdrLine).object();
    if (!hdr.value(QStringLiteral("ok")).toBool(false)) {
        outError = hdr.value(QStringLiteral("error")).toString(QStringLiteral("Phone returned error"));
        return false;
    }

    int64_t totalSize = static_cast<int64_t>(hdr.value(QStringLiteral("size")).toDouble(0));
    if (onHeader) onHeader(totalSize);

    int64_t received = 0;
    while (received < totalSize && !stopFlag.load()) {
        if (sock.bytesAvailable() == 0 && !sock.waitForReadyRead(120)) {
            if (sock.state() != QAbstractSocket::ConnectedState) break;
            continue;
        }
        qint64 want = std::min<qint64>(262144, totalSize - received);
        QByteArray chunk = sock.read(want);
        if (chunk.isEmpty()) continue;
        if (onChunk) onChunk(reinterpret_cast<const uint8_t*>(chunk.constData()), static_cast<size_t>(chunk.size()));
        received += chunk.size();
    }
    return received >= totalSize || stopFlag.load();
}

bool CompanionClient::pushFileStream(const QString& host, const QString& localFilePath,
                                     const QString& remoteDestPath,
                                     const std::function<void(int64_t, int64_t)>& progressCb,
                                     QString& outError) {
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QFile inFile(localFilePath);
    if (!inFile.open(QIODevice::ReadOnly)) { outError = QStringLiteral("Cannot open local file"); return false; }
    int64_t totalSize = inFile.size();

    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(3500)) { outError = sock.errorString(); return false; }
    configureHighSpeedSocket(sock);

    QString cmd = QStringLiteral("PUSH_FILE %1 %2\n").arg(totalSize).arg(remoteDestPath);
    QByteArray cmdBytes = cmd.toUtf8();
    if (!writeAllFlush(sock, cmdBytes.constData(), cmdBytes.size(), 3500)) { outError = QStringLiteral("Header send failed"); return false; }

    QByteArray readyLine;
    if (!readLineFromSocket(sock, readyLine, 4000)) { outError = QStringLiteral("Phone not ready"); return false; }
    if (!QJsonDocument::fromJson(readyLine).object().value(QStringLiteral("ok")).toBool(false)) { outError = QStringLiteral("Phone rejected upload"); return false; }

    int64_t sent = 0;
    auto lastCb = std::chrono::steady_clock::now();
    while (!inFile.atEnd()) {
        QByteArray buf = inFile.read(524288);
        if (buf.isEmpty()) break;
        if (sock.write(buf) < 0) { outError = QStringLiteral("Upload write failed"); return false; }
        sent += buf.size();
        while (sock.bytesToWrite() > 1048576) {
            if (!sock.waitForBytesWritten(8000)) { outError = QStringLiteral("Upload stalled"); return false; }
        }
        if (progressCb) {
            auto now = std::chrono::steady_clock::now();
            if (sent == totalSize || std::chrono::duration_cast<std::chrono::milliseconds>(now - lastCb).count() >= 90) {
                lastCb = now;
                progressCb(sent, std::max<int64_t>(1, totalSize));
            }
        }
    }
    while (sock.bytesToWrite() > 0) {
        if (!sock.waitForBytesWritten(10000)) { outError = QStringLiteral("Flush stalled"); return false; }
    }

    QByteArray doneLine;
    if (!readLineFromSocket(sock, doneLine, 8000)) { outError = QStringLiteral("No completion ack"); return false; }
    return QJsonDocument::fromJson(doneLine).object().value(QStringLiteral("ok")).toBool(false);
}

bool CompanionClient::establishE2E(const QString& host, syncframe::security::SecureChannel& channel,
                                     QString& outSas, QString& outError, int timeoutMs) {
    std::vector<uint8_t> pubBytes; std::string err;
    if (!channel.generateKeyPair(pubBytes, err)) { outError = QString::fromStdString(err); return false; }
    QString pubB64 = QString::fromLatin1(QByteArray(reinterpret_cast<const char*>(pubBytes.data()), static_cast<int>(pubBytes.size())).toBase64());
    QJsonObject obj;
    if (!requestJson(host, QStringLiteral("E2E_HELLO ") + pubB64, obj, outError, timeoutMs)) return false;
    QByteArray peerRaw = QByteArray::fromBase64(obj.value(QStringLiteral("pub")).toString().toLatin1());
    std::vector<uint8_t> peerVec(peerRaw.begin(), peerRaw.end());
    if (!channel.deriveSession(peerVec, err)) { outError = QString::fromStdString(err); return false; }
    outSas = QString::fromStdString(channel.sasCode());
    return true;
}

bool CompanionClient::requestJsonE2E(const QString& host, syncframe::security::SecureChannel& channel,
                                     const QString& commandLine, QJsonObject& outJson, QString& outError, int timeoutMs) {
    if (!channel.isEstablished()) return requestJson(host, commandLine, outJson, outError, timeoutMs);
    QByteArray plain = commandLine.toUtf8();
    std::vector<uint8_t> pVec(plain.begin(), plain.end());
    const std::string aadStr = "sf2|ctrl";
    std::vector<uint8_t> aad(aadStr.begin(), aadStr.end());
    syncframe::security::EncryptedFrame ef; std::string err;
    if (!channel.encrypt(pVec, aad, ef, err)) { outError = QString::fromStdString(err); return false; }
    QString nB64 = QString::fromLatin1(QByteArray(reinterpret_cast<const char*>(ef.nonce.data()), 12).toBase64());
    QString tB64 = QString::fromLatin1(QByteArray(reinterpret_cast<const char*>(ef.tag.data()), 16).toBase64());
    QString cB64 = QString::fromLatin1(QByteArray(reinterpret_cast<const char*>(ef.ciphertext.data()), static_cast<int>(ef.ciphertext.size())).toBase64());
    QJsonObject wrap;
    if (!requestJson(host, QStringLiteral("E2E_REQ %1 %2 %3").arg(nB64, tB64, cB64), wrap, outError, timeoutMs)) return false;
    if (!wrap.value(QStringLiteral("e2e")).toBool(false)) { outJson = wrap; return true; }
    QByteArray rn = QByteArray::fromBase64(wrap.value(QStringLiteral("n")).toString().toLatin1());
    QByteArray rt = QByteArray::fromBase64(wrap.value(QStringLiteral("t")).toString().toLatin1());
    QByteArray rc = QByteArray::fromBase64(wrap.value(QStringLiteral("c")).toString().toLatin1());
    if (rn.size() != 12 || rt.size() != 16) { outError = QStringLiteral("Invalid E2E reply frame"); return false; }
    syncframe::security::EncryptedFrame rf;
    std::memcpy(rf.nonce.data(), rn.constData(), 12);
    std::memcpy(rf.tag.data(), rt.constData(), 16);
    rf.ciphertext.assign(rc.begin(), rc.end());
    std::vector<uint8_t> dec;
    if (!channel.decrypt(rf, aad, dec, err)) { outError = QString::fromStdString(err); return false; }
    outJson = QJsonDocument::fromJson(QByteArray(reinterpret_cast<const char*>(dec.data()), static_cast<int>(dec.size()))).object();
    return outJson.value(QStringLiteral("ok")).toBool(true);
}

bool CompanionClient::streamWebcamSfv3(const QString& host,
                                       bool frontLens, int width, int height, int fps, bool torch,
                                       const std::atomic<bool>& stopFlag,
                                       const std::function<void(const uint8_t*, size_t)>& onBytes,
                                       QString& outError) {
    if (host.trimmed().isEmpty()) { outError = QStringLiteral("No phone IP"); return false; }
    QTcpSocket sock;
    sock.connectToHost(host.trimmed(), kDefaultPort);
    if (!sock.waitForConnected(3500)) {
        outError = QStringLiteral("Open SyncFrame Link 2.0 on phone (port 53560): ") + sock.errorString();
        return false;
    }
    configureHighSpeedSocket(sock);

    QString cmd = QStringLiteral("WEBCAM_START %1 %2 %3 %4 %5\n")
                      .arg(frontLens ? QStringLiteral("front") : QStringLiteral("rear"))
                      .arg(width).arg(height).arg(fps).arg(torch ? 1 : 0);
    QByteArray cmdBytes = cmd.toUtf8();
    if (!writeAllFlush(sock, cmdBytes.constData(), cmdBytes.size(), 3000)) { outError = QStringLiteral("Failed to start Camera2 stream"); return false; }

    while (!stopFlag.load()) {
        if (sock.bytesAvailable() == 0) {
            if (!sock.waitForReadyRead(80)) {
                if (sock.state() != QAbstractSocket::ConnectedState) { outError = QStringLiteral("Camera2 stream closed by phone"); return false; }
                continue;
            }
        }
        QByteArray chunk = sock.read(131072);
        if (!chunk.isEmpty() && onBytes) {
            onBytes(reinterpret_cast<const uint8_t*>(chunk.constData()), static_cast<size_t>(chunk.size()));
        }
    }

    QJsonObject dummy; QString dErr;
    requestJson(host, QStringLiteral("WEBCAM_STOP"), dummy, dErr, 800);
    sock.close();
    return true;
}

} // namespace syncframe::transport
