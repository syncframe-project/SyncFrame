#pragma once

#include <QByteArray>
#include <QJsonDocument>
#include <QJsonObject>
#include "../security/SecureChannel.hpp"
#include <QString>
#include <atomic>
#include <cstdint>
#include <functional>

namespace syncframe::transport {

class CompanionClient {
public:
    static constexpr uint16_t kDefaultPort = 53560;

    static bool requestJson(const QString& host, const QString& commandLine,
                            QJsonObject& outJson, QString& outError, int timeoutMs = 2500);

    static bool establishE2E(const QString& host, syncframe::security::SecureChannel& channel,
                             QString& outSas, QString& outError, int timeoutMs = 2500);

    static bool requestJsonE2E(const QString& host, syncframe::security::SecureChannel& channel,
                               const QString& commandLine, QJsonObject& outJson, QString& outError, int timeoutMs = 2500);
    static void registerGlobalE2EChannel(const QString& host, syncframe::security::SecureChannel* channel);

    static bool pullBinaryToFile(const QString& host, const QString& commandLine,
                                 const QString& localDestDir, QString& outSavedPath,
                                 const std::function<void(int64_t, int64_t)>& progressCb,
                                 QString& outError);

    static bool pullBinaryToBytes(const QString& host, const QString& commandLine,
                                  QByteArray& outBytes,
                                  const std::function<void(int64_t, int64_t)>& progressCb,
                                  QString& outError);

    static bool streamBinaryProgressive(const QString& host, const QString& commandLine,
                                        const std::atomic<bool>& stopFlag,
                                        const std::function<void(int64_t totalSize)>& onHeader,
                                        const std::function<void(const uint8_t*, size_t)>& onChunk,
                                        QString& outError);

    static bool pushFileStream(const QString& host, const QString& localFilePath,
                               const QString& remoteDestPath,
                               const std::function<void(int64_t, int64_t)>& progressCb,
                               QString& outError);

    static bool streamWebcamSfv3(const QString& host,
                                 bool frontLens, int width, int height, int fps, bool torch,
                                 const std::atomic<bool>& stopFlag,
                                 const std::function<void(const uint8_t*, size_t)>& onBytes,
                                 QString& outError);
};

} // namespace syncframe::transport
