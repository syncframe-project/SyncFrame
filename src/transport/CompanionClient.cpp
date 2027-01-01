#include "CompanionClient.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QTcpSocket>
#include <algorithm>
#include <chrono>

namespace syncframe::transport {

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

bool CompanionClient::streamWebcamSfv3(const QString& host,
                                       bool frontLens, int width, int height, bool torch,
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

    QString cmd = QStringLiteral("WEBCAM_START %1 %2 %3 %4\n")
                      .arg(frontLens ? QStringLiteral("front") : QStringLiteral("rear"))
                      .arg(width).arg(height).arg(torch ? 1 : 0);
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
