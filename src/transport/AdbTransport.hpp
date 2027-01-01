#pragma once
#include "AdbCrypto.hpp"
#include "AdbPacket.hpp"
#include <atomic>
#include <cstdint>
#include <functional>
#include <memory>
#include <condition_variable>
#include <deque>
#include <mutex>
#include <thread>
#include <unordered_map>
#include <string>
#include <vector>

namespace syncframe::transport {

struct UsbAdbDeviceInfo {
    std::string devicePath;
    std::string friendlyName;
    std::string serialHint;
};

class AdbTransport {
public:
    AdbTransport();
    ~AdbTransport();

    static std::vector<UsbAdbDeviceInfo> scanConnectedUsbAdbDevices();

    bool connectUsb(const std::string& devicePath, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError);
    bool connectTcpOrTls(const std::string& host, uint16_t port, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError);

    void disconnect();
    bool isConnected() const { return m_connected.load(); }
    bool isUsbActive() const { return m_usbActive.load(); }
    bool isTlsActive() const { return m_tlsActive.load(); }
    std::string remoteBanner() const { return m_remoteBanner; }
    int lastLatencyMs() const { return m_lastLatencyMs.load(); }

    bool runShellCommand(const std::string& cmd, std::string& outOutput, std::string& outError);
    bool enableTcpIp5555(std::string& outReply, std::string& outError);
    bool pushBytes(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outError, uint32_t posixMode = 33188u);
    bool pushFileStream(const std::string& localPath, const std::string& remotePath,
                        const std::function<void(int64_t, int64_t)>& progressCb,
                        std::string& outError, uint32_t posixMode = 33188u);
    bool pullBytes(const std::string& remotePath, std::vector<uint8_t>& outData, std::string& outError);
    bool sendLocalAbstractRequest(const std::string& socketName, const std::string& requestLine, std::string& outResponseLine, std::string& outError);

    bool runMultiplexedVideoSession(const std::string& videoSocket,
                                    const std::string& ctrlSocket,
                                    const std::atomic<bool>& stopFlag,
                                    const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                                    const std::function<bool(std::string&)>& popControlCmd,
                                    std::string& outError);

private:
    bool performAdbHandshake(const AdbCrypto& crypto, bool allowTlsUpgrade, std::string& outBanner, std::string& outError);
    bool writeRaw(const uint8_t* data, size_t len);
    bool readExact(uint8_t* dst, size_t len);
    int pollReadableMs(int timeoutMs); // 1=ready, 0=idle timeout, -1=error
    struct MuxChannel {
        std::mutex mtx;
        std::condition_variable cv;
        std::deque<AdbPacket> queue;
        bool closed = false;
    };

    void startMuxReader();
    void stopMuxReader();
    std::shared_ptr<MuxChannel> registerChannel(uint32_t lid);
    void unregisterChannel(uint32_t lid);
    bool popChannelPacket(const std::shared_ptr<MuxChannel>& ch, AdbPacket& outPkt, int timeoutMs);

    bool sendPacket(const AdbPacket& pkt);
    bool recvPacketRaw(AdbPacket& outPkt);
    bool upgradeToTls13(const AdbCrypto& crypto, std::string& outError);

    struct Impl;
    std::unique_ptr<Impl> m_impl;
    mutable std::mutex m_ioMutex;
    mutable std::mutex m_writeMutex;
    mutable std::mutex m_muxMapMutex;
    std::unordered_map<uint32_t, std::shared_ptr<MuxChannel>> m_muxChannels;
    std::atomic<bool> m_muxRunning{false};
    std::thread m_muxThread;
    std::atomic<bool> m_connected{false};
    std::atomic<bool> m_usbActive{false};
    std::atomic<bool> m_tlsActive{false};
    std::atomic<int> m_lastLatencyMs{0};
    std::atomic<uint32_t> m_nextLocalId{1};
    uint32_t m_maxPayload = 65536;
    std::string m_remoteBanner;
};

} // namespace syncframe::transport
