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

    // Direct Native WinUSB Bulk Transport over USB cable (ZERO adb.exe!)
    bool connectUsb(const std::string& devicePath,
                    const AdbCrypto& crypto,
                    int timeoutMs,
                    std::string& outBanner,
                    std::string& outError);

    // Direct Native TCP / Android 11-17 Wireless TLS 1.3 Transport (ZERO adb.exe!)
    bool connectTcpOrTls(const std::string& host,
                         uint16_t port,
                         const AdbCrypto& crypto,
                         int timeoutMs,
                         std::string& outBanner,
                         std::string& outError);

    void disconnect();
    bool isConnected() const { return m_connected.load(); }
    bool isUsbActive() const { return m_usbActive.load(); }
    bool isTlsActive() const { return m_tlsActive.load(); }
    std::string remoteBanner() const { return m_remoteBanner; }
    int lastLatencyMs() const { return m_lastLatencyMs.load(); }

    // Runs Android shell command natively (`OPEN shell:<cmd>`)
    bool runShellCommand(const std::string& cmd, std::string& outOutput, std::string& outError);

    // Enables Wireless ADB TCP/IP on port 5555 natively over USB (`OPEN tcpip:5555`)
    bool enableTcpIp5555(std::string& outReply, std::string& outError);

    // Pushes raw bytes via native ADB `sync:` (`SEND` / `DATA` / `DONE`)
    bool pushBytes(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outError);

    // Sends a single request line to an abstract Unix socket (`OPEN localabstract:<name>`) and reads 1 reply line
    bool sendLocalAbstractRequest(const std::string& socketName,
                                  const std::string& requestLine,
                                  std::string& outResponseLine,
                                  std::string& outError);

private:
    bool performAdbHandshake(const AdbCrypto& crypto, bool allowTlsUpgrade, std::string& outBanner, std::string& outError);
    bool writeRaw(const uint8_t* data, size_t len);
    bool readExact(uint8_t* dst, size_t len);
    bool sendPacket(const AdbPacket& pkt);
    bool recvPacket(AdbPacket& outPkt);
    bool upgradeToTls13(const AdbCrypto& crypto, std::string& outError);

    struct Impl;
    std::unique_ptr<Impl> m_impl;
    mutable std::mutex m_ioMutex;
    std::atomic<bool> m_connected{false};
    std::atomic<bool> m_usbActive{false};
    std::atomic<bool> m_tlsActive{false};
    std::atomic<int> m_lastLatencyMs{0};
    uint32_t m_nextLocalId = 1;
    uint32_t m_maxPayload = 65536;
    std::string m_remoteBanner;
};

} // namespace syncframe::transport
