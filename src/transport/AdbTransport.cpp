#include <filesystem>
#include <fstream>
#include "AdbTransport.hpp"
#include <algorithm>
#include <chrono>
#include <cstring>
#include <ctime>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <setupapi.h>
#include <winusb.h>
#include <initguid.h>
#endif

#ifdef SYNCFRAME_HAS_OPENSSL
#include <openssl/ssl.h>
#include <openssl/err.h>
#endif

namespace syncframe::transport {
namespace {
#ifdef _WIN32
static const GUID kAndroidUsbAdbGuid = {
    0xF72FE0D4, 0xCBCB, 0x407D, {0x88, 0x14, 0x9E, 0xD6, 0x73, 0xD0, 0xDD, 0x6B}
};
struct WinsockInit {
    WinsockInit() { WSADATA wd{}; WSAStartup(MAKEWORD(2, 2), &wd); }
};
static WinsockInit gWsaInit;
#endif
} // namespace

struct AdbTransport::Impl {
#ifdef _WIN32
    SOCKET sock = INVALID_SOCKET;
    HANDLE usbFile = INVALID_HANDLE_VALUE;
    WINUSB_INTERFACE_HANDLE winUsb = nullptr;
    UCHAR bulkInPipe = 0;
    UCHAR bulkOutPipe = 0;
    USHORT bulkOutMaxPkt = 512;
#else
    int sock = -1;
#endif
#ifdef SYNCFRAME_HAS_OPENSSL
    SSL_CTX* sslCtx = nullptr;
    SSL* ssl = nullptr;
#endif

    void closeAll() {
#ifdef SYNCFRAME_HAS_OPENSSL
        if (ssl) { SSL_shutdown(ssl); SSL_free(ssl); ssl = nullptr; }
        if (sslCtx) { SSL_CTX_free(sslCtx); sslCtx = nullptr; }
#endif
#ifdef _WIN32
        if (winUsb) { WinUsb_Free(winUsb); winUsb = nullptr; }
        if (usbFile != INVALID_HANDLE_VALUE) { CloseHandle(usbFile); usbFile = INVALID_HANDLE_VALUE; }
        bulkInPipe = 0;
        bulkOutPipe = 0;
        if (sock != INVALID_SOCKET) { closesocket(sock); sock = INVALID_SOCKET; }
#endif
    }

    ~Impl() { closeAll(); }
};

AdbTransport::AdbTransport() : m_impl(std::make_unique<Impl>()) {}
AdbTransport::~AdbTransport() { disconnect(); }

std::vector<UsbAdbDeviceInfo> AdbTransport::scanConnectedUsbAdbDevices() {
    std::vector<UsbAdbDeviceInfo> list;
#ifdef _WIN32
    HDEVINFO hInfo = SetupDiGetClassDevsW(&kAndroidUsbAdbGuid, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (hInfo == INVALID_HANDLE_VALUE) return list;

    SP_DEVICE_INTERFACE_DATA ifData{};
    ifData.cbSize = sizeof(ifData);
    for (DWORD idx = 0; SetupDiEnumDeviceInterfaces(hInfo, nullptr, &kAndroidUsbAdbGuid, idx, &ifData); ++idx) {
        DWORD reqSize = 0;
        SetupDiGetDeviceInterfaceDetailW(hInfo, &ifData, nullptr, 0, &reqSize, nullptr);
        if (reqSize == 0) continue;

        std::vector<uint8_t> db(reqSize, 0);
        auto* detail = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(db.data());
        detail->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);

        SP_DEVINFO_DATA devInfo{};
        devInfo.cbSize = sizeof(devInfo);
        if (!SetupDiGetDeviceInterfaceDetailW(hInfo, &ifData, detail, reqSize, nullptr, &devInfo)) continue;

        int nP = WideCharToMultiByte(CP_UTF8, 0, detail->DevicePath, -1, nullptr, 0, nullptr, nullptr);
        std::string devPath(std::max(0, nP - 1), '\0');
        if (nP > 1) WideCharToMultiByte(CP_UTF8, 0, detail->DevicePath, -1, devPath.data(), nP, nullptr, nullptr);

        wchar_t dw[256] = {};
        std::string friendly = "Android USB ADB";
        if (SetupDiGetDeviceRegistryPropertyW(hInfo, &devInfo, SPDRP_FRIENDLYNAME, nullptr, reinterpret_cast<PBYTE>(dw), sizeof(dw), nullptr) ||
            SetupDiGetDeviceRegistryPropertyW(hInfo, &devInfo, SPDRP_DEVICEDESC, nullptr, reinterpret_cast<PBYTE>(dw), sizeof(dw), nullptr)) {
            int nD = WideCharToMultiByte(CP_UTF8, 0, dw, -1, nullptr, 0, nullptr, nullptr);
            if (nD > 1) {
                friendly.resize(nD - 1);
                WideCharToMultiByte(CP_UTF8, 0, dw, -1, friendly.data(), nD, nullptr, nullptr);
            }
        }

        std::string ser = "USB-ADB";
        size_t h1 = devPath.find('#');
        size_t h2 = (h1 != std::string::npos) ? devPath.find('#', h1 + 1) : std::string::npos;
        size_t h3 = (h2 != std::string::npos) ? devPath.find('#', h2 + 1) : std::string::npos;
        if (h2 != std::string::npos && h3 != std::string::npos && h3 > h2 + 1) {
            ser = devPath.substr(h2 + 1, h3 - h2 - 1);
        }
        list.push_back(UsbAdbDeviceInfo{devPath, friendly, ser});
    }
    SetupDiDestroyDeviceInfoList(hInfo);
#endif
    return list;
}

int AdbTransport::pollReadableMs(int timeoutMs) {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (m_impl->ssl && SSL_pending(m_impl->ssl) > 0) return 1;
#endif
#ifdef _WIN32
    if (m_impl->winUsb) {
        return 1; // WinUSB uses short pipe timeout policy during mux reader loop
    }
    if (m_impl->sock == INVALID_SOCKET) return -1;
    fd_set rfds;
    FD_ZERO(&rfds);
    FD_SET(m_impl->sock, &rfds);
    timeval tv{ timeoutMs / 1000, (timeoutMs % 1000) * 1000 };
    int r = ::select(0, &rfds, nullptr, nullptr, &tv);
    return (r > 0) ? 1 : ((r == 0) ? 0 : -1);
#else
    (void)timeoutMs;
    return -1;
#endif
}

void AdbTransport::startMuxReader() {
    stopMuxReader();
    m_muxRunning = true;
#ifdef _WIN32
    if (m_impl->winUsb) {
        ULONG fastTmo = 100;
        WinUsb_SetPipePolicy(m_impl->winUsb, m_impl->bulkInPipe, PIPE_TRANSFER_TIMEOUT, sizeof(fastTmo), &fastTmo);
    }
#endif
    m_muxThread = std::thread([this]() {
        while (m_muxRunning.load() && m_connected.load()) {
            if (!m_usbActive.load()) {
                int pr = pollReadableMs(15);
                if (pr == 0) continue;
                if (pr < 0) break;
            }
            AdbPacket pkt;
            if (!recvPacketRaw(pkt)) {
                if (!m_muxRunning.load() || !m_connected.load()) break;
#ifdef _WIN32
                if (m_impl->winUsb && GetLastError() == ERROR_SEM_TIMEOUT) continue;
#endif
                break;
            }
            std::shared_ptr<MuxChannel> ch;
            {
                std::lock_guard<std::mutex> mlk(m_muxMapMutex);
                auto it = m_muxChannels.find(pkt.header.arg1);
                if (it != m_muxChannels.end()) ch = it->second;
            }
            if (ch) {
                std::lock_guard<std::mutex> clk(ch->mtx);
                if (ch->queue.size() < 2048) ch->queue.push_back(std::move(pkt));
                ch->cv.notify_one();
            } else if (pkt.cmd() == AdbCommand::WRTE && pkt.header.arg0 != 0) {
                sendPacket(AdbWire::makePacket(AdbCommand::CLSE, pkt.header.arg1, pkt.header.arg0));
            }
        }
        std::lock_guard<std::mutex> mlk(m_muxMapMutex);
        for (auto& kv : m_muxChannels) {
            std::lock_guard<std::mutex> clk(kv.second->mtx);
            kv.second->closed = true;
            kv.second->cv.notify_all();
        }
    });
}

void AdbTransport::stopMuxReader() {
    m_muxRunning = false;
    {
        std::lock_guard<std::mutex> mlk(m_muxMapMutex);
        for (auto& kv : m_muxChannels) {
            std::lock_guard<std::mutex> clk(kv.second->mtx);
            kv.second->closed = true;
            kv.second->cv.notify_all();
        }
    }
    if (m_muxThread.joinable()) m_muxThread.join();
    std::lock_guard<std::mutex> mlk(m_muxMapMutex);
    m_muxChannels.clear();
}

std::shared_ptr<AdbTransport::MuxChannel> AdbTransport::registerChannel(uint32_t lid) {
    auto ch = std::make_shared<MuxChannel>();
    std::lock_guard<std::mutex> mlk(m_muxMapMutex);
    m_muxChannels[lid] = ch;
    return ch;
}

void AdbTransport::unregisterChannel(uint32_t lid) {
    std::lock_guard<std::mutex> mlk(m_muxMapMutex);
    auto it = m_muxChannels.find(lid);
    if (it != m_muxChannels.end()) {
        std::lock_guard<std::mutex> clk(it->second->mtx);
        it->second->closed = true;
        it->second->cv.notify_all();
        m_muxChannels.erase(it);
    }
}

bool AdbTransport::popChannelPacket(const std::shared_ptr<MuxChannel>& ch, AdbPacket& outPkt, int timeoutMs) {
    if (!ch) return false;
    std::unique_lock<std::mutex> clk(ch->mtx);
    if (ch->queue.empty() && !ch->closed) {
        ch->cv.wait_for(clk, std::chrono::milliseconds(timeoutMs), [&]() { return !ch->queue.empty() || ch->closed; });
    }
    if (ch->queue.empty()) return false;
    outPkt = std::move(ch->queue.front());
    ch->queue.pop_front();
    return true;
}

void AdbTransport::disconnect() {
    m_connected = false;
    m_muxRunning = false;
    {
        std::lock_guard<std::mutex> lk(m_ioMutex);
        m_impl->closeAll();
    }
    stopMuxReader();
    m_usbActive = false;
    m_tlsActive = false;
}

bool AdbTransport::writeRaw(const uint8_t* data, size_t len) {
#ifdef _WIN32
    if (m_impl->winUsb) {
        size_t sent = 0;
        while (sent < len) {
            ULONG chunk = static_cast<ULONG>(std::min<size_t>(65536, len - sent));
            ULONG written = 0;
            if (!WinUsb_WritePipe(m_impl->winUsb, m_impl->bulkOutPipe, const_cast<PUCHAR>(data + sent), chunk, &written, nullptr) || written == 0) {
                return false;
            }
            sent += written;
        }
        // ADB USB Zero-Length Packet (ZLP) rule when transfer is exact multiple of endpoint wMaxPacketSize
        if (len > 0 && m_impl->bulkOutMaxPkt > 0 && (len % m_impl->bulkOutMaxPkt) == 0) {
            ULONG z = 0;
            WinUsb_WritePipe(m_impl->winUsb, m_impl->bulkOutPipe, nullptr, 0, &z, nullptr);
        }
        return true;
    }
#endif
    size_t sent = 0;
    while (sent < len) {
#ifdef SYNCFRAME_HAS_OPENSSL
        if (m_impl->ssl) {
            int n = SSL_write(m_impl->ssl, data + sent, static_cast<int>(len - sent));
            if (n <= 0) return false;
            sent += static_cast<size_t>(n);
            continue;
        }
#endif
#ifdef _WIN32
        int n = ::send(m_impl->sock, reinterpret_cast<const char*>(data + sent), static_cast<int>(len - sent), 0);
        if (n <= 0) return false;
        sent += static_cast<size_t>(n);
#else
        (void)data;
        return false;
#endif
    }
    return true;
}

bool AdbTransport::readExact(uint8_t* dst, size_t len) {
#ifdef _WIN32
    if (m_impl->winUsb) {
        size_t got = 0;
        int midRetries = 0;
        while (got < len) {
            ULONG chunk = static_cast<ULONG>(std::min<size_t>(65536, len - got));
            ULONG nRead = 0;
            if (!WinUsb_ReadPipe(m_impl->winUsb, m_impl->bulkInPipe, dst + got, chunk, &nRead, nullptr)) {
                DWORD err = GetLastError();
                if (got > 0 && err == ERROR_SEM_TIMEOUT && ++midRetries < 30 && m_connected.load()) continue;
                return false;
            }
            midRetries = 0;
            got += nRead;
        }
        return true;
    }
#endif
    size_t got = 0;
    while (got < len) {
#ifdef SYNCFRAME_HAS_OPENSSL
        if (m_impl->ssl) {
            int n = SSL_read(m_impl->ssl, dst + got, static_cast<int>(len - got));
            if (n <= 0) return false;
            got += static_cast<size_t>(n);
            continue;
        }
#endif
#ifdef _WIN32
        int n = ::recv(m_impl->sock, reinterpret_cast<char*>(dst + got), static_cast<int>(len - got), 0);
        if (n <= 0) return false;
        got += static_cast<size_t>(n);
#else
        (void)dst;
        return false;
#endif
    }
    return true;
}

bool AdbTransport::sendPacket(const AdbPacket& pkt) {
    auto b = AdbWire::serialize(pkt);
#ifdef _WIN32
    if (m_impl->winUsb) {
        // USB ADB transport requires header (24 bytes) and payload as two distinct bulk transfers
        if (!writeRaw(b.data(), AdbWire::kHeaderSize)) return false;
        if (b.size() > AdbWire::kHeaderSize) {
            return writeRaw(b.data() + AdbWire::kHeaderSize, b.size() - AdbWire::kHeaderSize);
        }
        return true;
    }
#endif
    return writeRaw(b.data(), b.size());
}

bool AdbTransport::recvPacketRaw(AdbPacket& outPkt) {
    uint8_t hb[AdbWire::kHeaderSize];
    if (!readExact(hb, sizeof(hb)) || !AdbWire::parseHeader(hb, sizeof(hb), outPkt.header)) return false;
    outPkt.payload.resize(outPkt.header.dataLength);
    if (outPkt.header.dataLength > 0 && !readExact(outPkt.payload.data(), outPkt.header.dataLength)) return false;
    return AdbWire::verifyPayload(outPkt.header, outPkt.payload, true);
}

bool AdbTransport::upgradeToTls13(const AdbCrypto& crypto, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    m_impl->sslCtx = crypto.createAdbTlsClientContext(outError);
    if (!m_impl->sslCtx) return false;
    m_impl->ssl = SSL_new(m_impl->sslCtx);
    if (!m_impl->ssl) { outError = "SSL_new failed"; return false; }
    SSL_set_fd(m_impl->ssl, static_cast<int>(m_impl->sock));
    if (SSL_connect(m_impl->ssl) != 1) {
        char eb[256] = {};
        ERR_error_string_n(ERR_get_error(), eb, sizeof(eb));
        outError = std::string("Wireless TLS 1.3 rejected (pair first or use USB 1-Click Wireless): ") + eb;
        return false;
    }
    m_tlsActive = true;
    return true;
#else
    (void)crypto;
    outError = "OpenSSL disabled";
    return false;
#endif
}

bool AdbTransport::performAdbHandshake(const AdbCrypto& crypto, bool allowTlsUpgrade, std::string& outBanner, std::string& outError) {
    auto t0 = std::chrono::steady_clock::now();
    const std::string cnxn = "host::features=shell_v2,cmd,stat_v2,ls_v2,fixed_push_mkdir,apex,abb,abb_exec,sendrecv_v2";
    if (!sendPacket(AdbWire::makePacket(AdbCommand::CNXN, kAdbVersion, kAdbMaxPayload, cnxn, true))) {
        outError = "Failed to send ADB CNXN packet";
        return false;
    }

    bool sentSig = false;
    for (int step = 0; step < 6; ++step) {
        AdbPacket resp;
        if (!recvPacketRaw(resp)) {
            outError = "Device closed ADB handshake (tap 'Allow USB Debugging' on phone screen and retry)";
            return false;
        }
        if (resp.cmd() == AdbCommand::CNXN) {
            m_maxPayload = std::max<uint32_t>(4096, std::min<uint32_t>(kAdbMaxPayload, resp.header.arg1));
            m_remoteBanner = resp.payloadAsString();
            outBanner = m_remoteBanner;
            m_connected = true;
            m_lastLatencyMs = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - t0).count());
            startMuxReader();
            return true;
        }
        if (allowTlsUpgrade && resp.cmd() == AdbCommand::STLS) {
            if (!sendPacket(AdbWire::makePacket(AdbCommand::STLS, kAdbStlsVersion, 0)) || !upgradeToTls13(crypto, outError)) {
                return false;
            }
            continue;
        }
        if (resp.cmd() == AdbCommand::AUTH && resp.header.arg0 == kAdbAuthToken) {
            if (!sentSig) {
                std::vector<uint8_t> sig;
                if (!crypto.signAdbToken(resp.payload, sig, outError)) return false;
                sentSig = true;
                if (!sendPacket(AdbWire::makePacket(AdbCommand::AUTH, kAdbAuthSignature, 0, sig))) {
                    outError = "Failed to send ADB RSA signature";
                    return false;
                }
            } else {
#ifdef _WIN32
                ULONG authWait = 25000;
                if (m_impl->winUsb) {
                    WinUsb_SetPipePolicy(m_impl->winUsb, m_impl->bulkInPipe, PIPE_TRANSFER_TIMEOUT, sizeof(authWait), &authWait);
                } else if (m_impl->sock != INVALID_SOCKET) {
                    DWORD aw = 25000;
                    setsockopt(m_impl->sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&aw), sizeof(aw));
                }
#endif
                if (!sendPacket(AdbWire::makePacket(AdbCommand::AUTH, kAdbAuthRsaPublicKey, 0, crypto.androidPublicKeyPayload(), true))) {
                    outError = "Failed to send ADB RSA public key";
                    return false;
                }
            }
        }
    }
    outError = "ADB handshake exceeded step limit";
    return false;
}

bool AdbTransport::connectUsb(const std::string& devicePath, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError) {
    std::lock_guard<std::mutex> lk(m_ioMutex);
    m_connected = false; m_usbActive = false; m_tlsActive = false;
    m_impl->closeAll();

#ifndef _WIN32
    (void)devicePath; (void)crypto; (void)timeoutMs; (void)outBanner;
    outError = "Native WinUSB transport requires Windows";
    return false;
#else
    int wLen = MultiByteToWideChar(CP_UTF8, 0, devicePath.c_str(), -1, nullptr, 0);
    std::wstring wPath(std::max(0, wLen - 1), L'\0');
    if (wLen > 1) MultiByteToWideChar(CP_UTF8, 0, devicePath.c_str(), -1, wPath.data(), wLen);

    HANDLE hDev = CreateFileW(wPath.c_str(), GENERIC_WRITE | GENERIC_READ, FILE_SHARE_WRITE | FILE_SHARE_READ,
                              nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OVERLAPPED, nullptr);
    if (hDev == INVALID_HANDLE_VALUE) {
        DWORD e = GetLastError();
        outError = (e == ERROR_ACCESS_DENIED)
            ? "USB ADB interface busy (close any background adb.exe or scrcpy process and retry)"
            : ("Cannot open WinUSB device (Win32 error " + std::to_string(e) + ")");
        return false;
    }

    WINUSB_INTERFACE_HANDLE hUsb = nullptr;
    if (!WinUsb_Initialize(hDev, &hUsb)) {
        DWORD e = GetLastError();
        CloseHandle(hDev);
        outError = "WinUsb_Initialize failed (error " + std::to_string(e) + " - ensure Android WinUSB driver is installed)";
        return false;
    }

    USB_INTERFACE_DESCRIPTOR ifDesc{};
    if (!WinUsb_QueryInterfaceSettings(hUsb, 0, &ifDesc)) {
        WinUsb_Free(hUsb); CloseHandle(hDev);
        outError = "WinUsb_QueryInterfaceSettings failed";
        return false;
    }

    UCHAR inPipe = 0, outPipe = 0;
    USHORT outMaxPkt = 512;
    for (UCHAR i = 0; i < ifDesc.bNumEndpoints; ++i) {
        WINUSB_PIPE_INFORMATION pipe{};
        if (WinUsb_QueryPipe(hUsb, 0, i, &pipe) && pipe.PipeType == UsbdPipeTypeBulk) {
            if (USB_ENDPOINT_DIRECTION_IN(pipe.PipeId)) {
                inPipe = pipe.PipeId;
            } else {
                outPipe = pipe.PipeId;
                outMaxPkt = pipe.MaximumPacketSize;
            }
        }
    }

    if (inPipe == 0 || outPipe == 0) {
        WinUsb_Free(hUsb); CloseHandle(hDev);
        outError = "Android ADB Bulk IN/OUT endpoints not found on USB interface";
        return false;
    }

    ULONG tmo = static_cast<ULONG>(std::max(4000, timeoutMs));
    WinUsb_SetPipePolicy(hUsb, inPipe, PIPE_TRANSFER_TIMEOUT, sizeof(tmo), &tmo);
    WinUsb_SetPipePolicy(hUsb, outPipe, PIPE_TRANSFER_TIMEOUT, sizeof(tmo), &tmo);
    UCHAR autoClear = 1;
    WinUsb_SetPipePolicy(hUsb, inPipe, AUTO_CLEAR_STALL, sizeof(autoClear), &autoClear);
    WinUsb_SetPipePolicy(hUsb, outPipe, AUTO_CLEAR_STALL, sizeof(autoClear), &autoClear);

    m_impl->usbFile = hDev;
    m_impl->winUsb = hUsb;
    m_impl->bulkInPipe = inPipe;
    m_impl->bulkOutPipe = outPipe;
    m_impl->bulkOutMaxPkt = outMaxPkt;

    if (!performAdbHandshake(crypto, false, outBanner, outError)) {
        m_impl->closeAll();
        return false;
    }
    m_usbActive = true;
    return true;
#endif
}

bool AdbTransport::connectTcpOrTls(const std::string& host, uint16_t port, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError) {
    std::lock_guard<std::mutex> lk(m_ioMutex);
    m_connected = false; m_usbActive = false; m_tlsActive = false;
    m_impl->closeAll();

#ifndef _WIN32
    (void)host; (void)port; (void)crypto; (void)timeoutMs; (void)outBanner;
    outError = "Win32 socket required";
    return false;
#else
    addrinfo hints{}; hints.ai_family = AF_INET; hints.ai_socktype = SOCK_STREAM; hints.ai_protocol = IPPROTO_TCP;
    addrinfo* res = nullptr; std::string ps = std::to_string(port);
    if (getaddrinfo(host.c_str(), ps.c_str(), &hints, &res) != 0 || !res) { outError = "Cannot resolve " + host; return false; }

    SOCKET s = ::socket(res->ai_family, res->ai_socktype, res->ai_protocol);
    if (s == INVALID_SOCKET) { freeaddrinfo(res); outError = "Socket failed"; return false; }

    u_long nb = 1; ioctlsocket(s, FIONBIO, &nb);
    ::connect(s, res->ai_addr, static_cast<int>(res->ai_addrlen));
    freeaddrinfo(res);

    fd_set wfds; FD_ZERO(&wfds); FD_SET(s, &wfds);
    timeval tv{ timeoutMs / 1000, (timeoutMs % 1000) * 1000 };
    if (::select(0, nullptr, &wfds, nullptr, &tv) <= 0) {
        closesocket(s);
        outError = "Timed out (" + host + ":" + ps + ") — stale port or enable Wireless via USB first";
        return false;
    }
    int soErr = 0, soLen = sizeof(soErr);
    getsockopt(s, SOL_SOCKET, SO_ERROR, reinterpret_cast<char*>(&soErr), &soLen);
    if (soErr != 0) { closesocket(s); outError = "Connection refused (" + host + ":" + ps + ")"; return false; }

    nb = 0; ioctlsocket(s, FIONBIO, &nb);
    DWORD ioT = static_cast<DWORD>(std::max(12000, timeoutMs));
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&ioT), sizeof(ioT));
    setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char*>(&ioT), sizeof(ioT));
    int nd = 1; setsockopt(s, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&nd), sizeof(nd));
    m_impl->sock = s;

    if (!performAdbHandshake(crypto, true, outBanner, outError)) {
        m_impl->closeAll();
        return false;
    }
    return true;
#endif
}

bool AdbTransport::runShellCommand(const std::string& cmd, std::string& outOutput, std::string& outError) {
    outOutput.clear();
    if (!m_connected.load()) { outError = "Not connected"; return false; }

    auto t0 = std::chrono::steady_clock::now();
    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "shell:" + cmd, true))) {
        unregisterChannel(lid); outError = "OPEN shell failed"; return false;
    }

    bool ok = false;
    while (m_connected.load()) {
        AdbPacket pkt;
        if (!popChannelPacket(ch, pkt, 5000)) {
            if (!m_connected.load() || ch->closed) { outError = "Shell timed out / closed"; break; }
            break;
        }
        if (pkt.cmd() == AdbCommand::OKAY) { rid = pkt.header.arg0; ok = true; }
        else if (pkt.cmd() == AdbCommand::WRTE) {
            rid = pkt.header.arg0; ok = true;
            outOutput.append(reinterpret_cast<const char*>(pkt.payload.data()), pkt.payload.size());
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
        } else if (pkt.cmd() == AdbCommand::CLSE) {
            if (rid != 0) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
            ok = true; break;
        }
    }
    unregisterChannel(lid);
    m_lastLatencyMs = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - t0).count());
    return ok;
}

bool AdbTransport::enableTcpIp5555(std::string& outReply, std::string& outError) {
    outReply.clear();
    if (!m_connected.load()) { outError = "Not connected"; return false; }
    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "tcpip:5555", true))) {
        unregisterChannel(lid); outError = "OPEN tcpip:5555 failed"; return false;
    }
    bool gotAny = false;
    while (m_connected.load()) {
        AdbPacket pkt;
        if (!popChannelPacket(ch, pkt, 3500)) break;
        if (pkt.cmd() == AdbCommand::OKAY) { rid = pkt.header.arg0; gotAny = true; }
        else if (pkt.cmd() == AdbCommand::WRTE) {
            rid = pkt.header.arg0; gotAny = true;
            outReply += pkt.payloadAsString();
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
        } else if (pkt.cmd() == AdbCommand::CLSE) {
            if (rid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
            break;
        }
    }
    unregisterChannel(lid);
    return gotAny;
}

bool AdbTransport::sendLocalAbstractRequest(const std::string& socketName,
                                            const std::string& requestLine,
                                            std::string& outResponseLine,
                                            std::string& outError) {
    outResponseLine.clear();
    if (!m_connected.load()) { outError = "Not connected"; return false; }

    auto t0 = std::chrono::steady_clock::now();
    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "localabstract:" + socketName, true))) {
        unregisterChannel(lid); outError = "Failed to OPEN localabstract:" + socketName; return false;
    }

    bool opened = false, sentReq = false;
    while (m_connected.load()) {
        AdbPacket pkt;
        if (!popChannelPacket(ch, pkt, 3500)) { outError = "Daemon reply timed out"; break; }
        if (pkt.cmd() == AdbCommand::OKAY) {
            rid = pkt.header.arg0;
            if (!opened) {
                opened = true;
                std::string payload = requestLine;
                if (payload.empty() || payload.back() != '\n') payload.push_back('\n');
                if (!sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, payload, false))) { outError = "Failed to write request"; break; }
                sentReq = true;
            }
        } else if (pkt.cmd() == AdbCommand::WRTE) {
            rid = pkt.header.arg0;
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
            outResponseLine.append(reinterpret_cast<const char*>(pkt.payload.data()), pkt.payload.size());
            if (outResponseLine.find('\n') != std::string::npos) {
                sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid)); break;
            }
        } else if (pkt.cmd() == AdbCommand::CLSE) {
            if (rid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
            break;
        }
    }
    unregisterChannel(lid);
    while (!outResponseLine.empty() && (outResponseLine.back() == '\n' || outResponseLine.back() == '\r')) outResponseLine.pop_back();
    m_lastLatencyMs = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - t0).count());
    if (!opened && outError.empty()) outError = "Daemon socket refused (start daemon first)";
    return sentReq && !outResponseLine.empty();
}

bool AdbTransport::pushBytes(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outError, uint32_t posixMode) {
    if (!m_connected.load()) { outError = "Not connected"; return false; }
    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "sync:", true))) {
        unregisterChannel(lid); outError = "OPEN sync: failed"; return false;
    }

    auto waitOkay = [&]() -> bool {
        while (m_connected.load()) {
            AdbPacket p;
            if (!popChannelPacket(ch, p, 5000)) return false;
            if (p.cmd() == AdbCommand::OKAY) { rid = p.header.arg0; return true; }
            if (p.cmd() == AdbCommand::CLSE) return false;
        }
        return false;
    };
    if (!waitOkay()) { unregisterChannel(lid); outError = "sync: rejected"; return false; }

    auto sendSyncChunk = [&](const std::vector<uint8_t>& chunk) -> bool {
        size_t off = 0;
        while (off < chunk.size()) {
            size_t n = std::min<size_t>(m_maxPayload, chunk.size() - off);
            std::vector<uint8_t> sub(chunk.begin() + static_cast<ptrdiff_t>(off), chunk.begin() + static_cast<ptrdiff_t>(off + n));
            if (!sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, sub))) return false;
            if (!waitOkay()) return false;
            off += n;
        }
        return true;
    };

    if (!sendSyncChunk(AdbWire::makeSyncRequest("SEND", remotePath + "," + std::to_string(posixMode)))) { unregisterChannel(lid); outError = "SYNC SEND header failed"; return false; }
    size_t pos = 0;
    while (pos < data.size()) {
        uint32_t n = static_cast<uint32_t>(std::min<size_t>(65536, data.size() - pos));
        if (!sendSyncChunk(AdbWire::makeSyncDataChunk(data.data() + pos, n))) { unregisterChannel(lid); outError = "SYNC DATA failed"; return false; }
        pos += n;
    }
    if (!sendSyncChunk(AdbWire::makeSyncDone(static_cast<uint32_t>(std::time(nullptr))))) { unregisterChannel(lid); outError = "SYNC DONE failed"; return false; }

    bool syncOk = false;
    while (m_connected.load()) {
        AdbPacket rp;
        if (!popChannelPacket(ch, rp, 5000)) break;
        if (rp.cmd() == AdbCommand::WRTE) {
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
            if (rp.payload.size() >= 4 && std::memcmp(rp.payload.data(), "OKAY", 4) == 0) syncOk = true;
            else outError = "SYNC FAIL: " + rp.payloadAsString();
            break;
        }
        if (rp.cmd() == AdbCommand::CLSE) break;
    }
    sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, AdbWire::makeSyncQuit()));
    sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
    unregisterChannel(lid);
    return syncOk;
}

bool AdbTransport::pushFileStream(const std::string& localPath, const std::string& remotePath,
                                  const std::function<void(int64_t, int64_t)>& progressCb,
                                  std::string& outError, uint32_t posixMode) {
    if (!m_connected.load()) { outError = "Not connected"; return false; }
    std::u8string u8(reinterpret_cast<const char8_t*>(localPath.data()), localPath.size());
    std::filesystem::path fsPath(u8);
    std::ifstream ifs(fsPath, std::ios::binary);
    if (!ifs) { outError = "Cannot open local file"; return false; }
    std::error_code ec;
    int64_t totalSize = static_cast<int64_t>(std::filesystem::file_size(fsPath, ec));

    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "sync:", true))) {
        unregisterChannel(lid); outError = "OPEN sync: failed"; return false;
    }
    auto waitOkay = [&]() -> bool {
        while (m_connected.load()) {
            AdbPacket p;
            if (!popChannelPacket(ch, p, 8000)) return false;
            if (p.cmd() == AdbCommand::OKAY) { rid = p.header.arg0; return true; }
            if (p.cmd() == AdbCommand::CLSE) return false;
        }
        return false;
    };
    if (!waitOkay()) { unregisterChannel(lid); outError = "sync: rejected"; return false; }

    auto sendSyncChunk = [&](const std::vector<uint8_t>& chunk) -> bool {
        size_t off = 0;
        while (off < chunk.size()) {
            size_t n = std::min<size_t>(m_maxPayload, chunk.size() - off);
            std::vector<uint8_t> sub(chunk.begin() + static_cast<ptrdiff_t>(off), chunk.begin() + static_cast<ptrdiff_t>(off + n));
            if (!sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, sub))) return false;
            if (!waitOkay()) return false;
            off += n;
        }
        return true;
    };

    if (!sendSyncChunk(AdbWire::makeSyncRequest("SEND", remotePath + "," + std::to_string(posixMode)))) { unregisterChannel(lid); outError = "SYNC SEND header failed"; return false; }
    std::vector<uint8_t> buf(65536);
    int64_t sent = 0;
    while (ifs) {
        ifs.read(reinterpret_cast<char*>(buf.data()), static_cast<std::streamsize>(buf.size()));
        std::streamsize got = ifs.gcount();
        if (got <= 0) break;
        if (!sendSyncChunk(AdbWire::makeSyncDataChunk(buf.data(), static_cast<uint32_t>(got)))) { unregisterChannel(lid); outError = "SYNC DATA failed"; return false; }
        sent += got;
        if (progressCb) progressCb(sent, std::max<int64_t>(1, totalSize));
    }
    if (!sendSyncChunk(AdbWire::makeSyncDone(static_cast<uint32_t>(std::time(nullptr))))) { unregisterChannel(lid); outError = "SYNC DONE failed"; return false; }

    bool syncOk = false;
    while (m_connected.load()) {
        AdbPacket rp;
        if (!popChannelPacket(ch, rp, 8000)) break;
        if (rp.cmd() == AdbCommand::WRTE) {
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
            if (rp.payload.size() >= 4 && std::memcmp(rp.payload.data(), "OKAY", 4) == 0) syncOk = true;
            else outError = "SYNC FAIL: " + rp.payloadAsString();
            break;
        }
        if (rp.cmd() == AdbCommand::CLSE) break;
    }
    sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, AdbWire::makeSyncQuit()));
    sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
    unregisterChannel(lid);
    return syncOk;
}

bool AdbTransport::pullBytes(const std::string& remotePath, std::vector<uint8_t>& outData, std::string& outError) {
    outData.clear();
    if (!m_connected.load()) { outError = "Not connected"; return false; }
    uint32_t lid = m_nextLocalId.fetch_add(1), rid = 0;
    auto ch = registerChannel(lid);
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "sync:", true))) {
        unregisterChannel(lid); outError = "OPEN sync: failed"; return false;
    }
    bool opened = false;
    while (m_connected.load()) {
        AdbPacket p;
        if (!popChannelPacket(ch, p, 5000)) break;
        if (p.cmd() == AdbCommand::OKAY) { rid = p.header.arg0; opened = true; break; }
        if (p.cmd() == AdbCommand::CLSE) break;
    }
    if (!opened) { unregisterChannel(lid); outError = "sync: rejected"; return false; }

    if (!sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, AdbWire::makeSyncRequest("RECV", remotePath)))) {
        unregisterChannel(lid); outError = "RECV send failed"; return false;
    }

    std::vector<uint8_t> streamBuf;
    bool done = false;
    while (m_connected.load() && !done) {
        AdbPacket p;
        if (!popChannelPacket(ch, p, 8000)) break;
        if (p.cmd() == AdbCommand::WRTE) {
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
            streamBuf.insert(streamBuf.end(), p.payload.begin(), p.payload.end());
            size_t pos = 0;
            while (pos + 8 <= streamBuf.size()) {
                const uint8_t* h = streamBuf.data() + pos;
                uint32_t sz = static_cast<uint32_t>(h[4]) | (static_cast<uint32_t>(h[5]) << 8) |
                              (static_cast<uint32_t>(h[6]) << 16) | (static_cast<uint32_t>(h[7]) << 24);
                if (std::memcmp(h, "DATA", 4) == 0) {
                    if (pos + 8 + sz > streamBuf.size()) break;
                    outData.insert(outData.end(), h + 8, h + 8 + sz);
                    pos += 8 + sz;
                } else if (std::memcmp(h, "DONE", 4) == 0) {
                    done = true; pos += 8; break;
                } else if (std::memcmp(h, "FAIL", 4) == 0) {
                    outError = "SYNC RECV FAIL"; done = true; pos += 8; break;
                } else { break; }
            }
            if (pos > 0) streamBuf.erase(streamBuf.begin(), streamBuf.begin() + static_cast<ptrdiff_t>(pos));
        } else if (p.cmd() == AdbCommand::CLSE) { break; }
    }
    sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, AdbWire::makeSyncQuit()));
    sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
    unregisterChannel(lid);
    return done && outError.empty();
}

bool AdbTransport::runMultiplexedVideoSession(const std::string& videoSocket,
                                              const std::string& ctrlSocket,
                                              const std::atomic<bool>& stopFlag,
                                              const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                                              const std::function<bool(std::string&)>& popControlCmd,
                                              std::string& outError) {
    if (!m_connected.load()) { outError = "Not connected"; return false; }

    uint32_t vidLid = m_nextLocalId.fetch_add(1), vidRid = 0;
    auto vidCh = registerChannel(vidLid);

    uint32_t ctrlLid = 0, ctrlRid = 0;
    std::shared_ptr<MuxChannel> ctrlCh;
    bool ctrlReadyForWrite = false;
    bool useCtrl = !ctrlSocket.empty() && static_cast<bool>(popControlCmd);

    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, vidLid, 0, "localabstract:" + videoSocket, true))) {
        unregisterChannel(vidLid); outError = "Failed to open video stream"; return false;
    }
    if (useCtrl) {
        ctrlLid = m_nextLocalId.fetch_add(1);
        ctrlCh = registerChannel(ctrlLid);
        sendPacket(AdbWire::makePacket(AdbCommand::OPEN, ctrlLid, 0, "localabstract:" + ctrlSocket, true));
    }

    auto flushNextControl = [&]() {
        if (!useCtrl || !ctrlReadyForWrite || ctrlRid == 0) return;
        std::string batch, cmd;
        int count = 0;
        while (count < 16 && popControlCmd(cmd)) {
            if (!cmd.empty()) { batch += cmd; batch.push_back('\n'); ++count; }
        }
        if (!batch.empty()) {
            ctrlReadyForWrite = false;
            sendPacket(AdbWire::makePacket(AdbCommand::WRTE, ctrlLid, ctrlRid, batch, false));
        }
    };

    while (!stopFlag.load() && m_connected.load()) {
        if (useCtrl && ctrlCh) {
            AdbPacket cp;
            while (popChannelPacket(ctrlCh, cp, 0)) {
                if (cp.cmd() == AdbCommand::OKAY) { ctrlRid = cp.header.arg0; ctrlReadyForWrite = true; }
                else if (cp.cmd() == AdbCommand::WRTE) { ctrlRid = cp.header.arg0; sendPacket(AdbWire::makePacket(AdbCommand::OKAY, ctrlLid, ctrlRid)); }
                else if (cp.cmd() == AdbCommand::CLSE) {
                    ctrlRid = 0; ctrlReadyForWrite = false;
                    unregisterChannel(ctrlLid);
                    ctrlLid = m_nextLocalId.fetch_add(1);
                    ctrlCh = registerChannel(ctrlLid);
                    sendPacket(AdbWire::makePacket(AdbCommand::OPEN, ctrlLid, 0, "localabstract:" + ctrlSocket, true));
                    break;
                }
            }
            flushNextControl();
        }

        AdbPacket pkt;
        if (!popChannelPacket(vidCh, pkt, 10)) {
            if (vidCh->closed) { outError = "Video stream closed"; break; }
            continue;
        }
        if (pkt.cmd() == AdbCommand::OKAY) { vidRid = pkt.header.arg0; }
        else if (pkt.cmd() == AdbCommand::WRTE) {
            vidRid = pkt.header.arg0;
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, vidLid, vidRid));
            if (onVideoBytes && !pkt.payload.empty()) onVideoBytes(pkt.payload.data(), pkt.payload.size());
        } else if (pkt.cmd() == AdbCommand::CLSE) {
            if (vidRid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, vidLid, vidRid));
            outError = "Daemon ended stream"; break;
        }
    }

    if (vidRid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, vidLid, vidRid));
    unregisterChannel(vidLid);
    if (useCtrl) {
        if (ctrlRid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, ctrlLid, ctrlRid));
        unregisterChannel(ctrlLid);
    }
    return stopFlag.load();
}

} // namespace syncframe::transport
