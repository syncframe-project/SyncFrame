#pragma once

#include <QByteArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QString>
#include <atomic>
#include <cstdint>
#include <functional>

namespace syncframe::transport {

class CompanionClient {
public:
    static constexpr uint16_t kDefaultPort = 53560;

    // Sends a single line command and parses the JSON line response (fast 2.5s timeout, independent TCP socket!)
    static bool requestJson(const QString& host, const QString& commandLine,
                            QJsonObject& outJson, QString& outError, int timeoutMs = 2500);

    // Downloads a file or latest screenshot directly from Companion App (64KB streaming)
    static bool pullBinaryToFile(const QString& host, const QString& commandLine,
                                 const QString& localDestDir, QString& outSavedPath,
                                 const std::function<void(int64_t, int64_t)>& progressCb,
                                 QString& outError);

    // Uploads a local Windows file directly to Companion App (64KB streaming + instant Android Gallery MediaScanner!)
    static bool pushFileStream(const QString& host, const QString& localFilePath,
                               const QString& remoteDestPath,
                               const std::function<void(int64_t, int64_t)>& progressCb,
                               QString& outError);

    // Streams raw Camera2 SFV3 H.265/H.264 frames directly from Companion App until stopFlag is set!
    static bool streamWebcamSfv3(const QString& host,
                                 bool frontLens, int width, int height, bool torch,
                                 const std::atomic<bool>& stopFlag,
                                 const std::function<void(const uint8_t*, size_t)>& onBytes,
                                 QString& outError);
};

} // namespace syncframe::transport
