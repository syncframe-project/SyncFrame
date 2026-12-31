#pragma once
#include "AdbCrypto.hpp"
#include "AdbPacket.hpp"
#include <atomic>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

namespace syncframe::transport {
struct UsbAdbDeviceInfo { std::string devicePath, friendlyName, serialHint; };
class AdbTransport {
public:
    AdbTransport();
    ~AdbTransport();
    static std::vector<UsbAdbDeviceInfo> scanConnectedUsbAdbDevices();
    bool connectTcpOrTls(const std::string& host, uint16_t port, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError);
    void disconnect();
    bool isConnected() const { return m_connected.load(); }
    bool isTlsActive() const { return m_tlsActive.load(); }
    std::string remoteBanner() const { return m_remoteBanner; }
    int lastLatencyMs() const { return m_lastLatencyMs.load(); }
    bool runShellCommand(const std::string& cmd, std::string& outOutput, std::string& outError);
    bool pushBytes(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outError);
private:
    bool writeRaw(const uint8_t* data, size_t len);
    bool readExact(uint8_t* dst, size_t len);
    bool sendPacket(const AdbPacket& pkt);
    bool recvPacket(AdbPacket& outPkt);
    bool upgradeToTls13(const AdbCrypto& crypto, std::string& outError);
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    mutable std::mutex m_ioMutex;
    std::atomic<bool> m_connected{false}, m_tlsActive{false};
    std::atomic<int> m_lastLatencyMs{0};
    uint32_t m_nextLocalId = 1, m_maxPayload = 65536;
    std::string m_remoteBanner;
};
} // namespace syncframe::transport
