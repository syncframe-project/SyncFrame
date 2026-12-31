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
#include <initguid.h>
#endif
#ifdef SYNCFRAME_HAS_OPENSSL
#include <openssl/ssl.h>
#include <openssl/err.h>
#endif

namespace syncframe::transport {
namespace {
#ifdef _WIN32
static const GUID kAndroidUsbAdbGuid = { 0xF72FE0D4, 0xCBCB, 0x407D, {0x88,0x14,0x9E,0xD6,0x73,0xD0,0xDD,0x6B} };
struct WinsockInit { WinsockInit() { WSADATA wd{}; WSAStartup(MAKEWORD(2,2), &wd); } };
static WinsockInit gWsaInit;
#endif
}

struct AdbTransport::Impl {
#ifdef _WIN32
    SOCKET sock = INVALID_SOCKET;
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
    SP_DEVICE_INTERFACE_DATA ifData{}; ifData.cbSize = sizeof(ifData);
    for (DWORD idx=0; SetupDiEnumDeviceInterfaces(hInfo, nullptr, &kAndroidUsbAdbGuid, idx, &ifData); ++idx) {
        DWORD reqSize = 0; SetupDiGetDeviceInterfaceDetailW(hInfo, &ifData, nullptr, 0, &reqSize, nullptr);
        if (reqSize == 0) continue;
        std::vector<uint8_t> db(reqSize, 0);
        auto* detail = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(db.data());
        detail->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);
        SP_DEVINFO_DATA devInfo{}; devInfo.cbSize = sizeof(devInfo);
        if (!SetupDiGetDeviceInterfaceDetailW(hInfo, &ifData, detail, reqSize, nullptr, &devInfo)) continue;
        int nP = WideCharToMultiByte(CP_UTF8, 0, detail->DevicePath, -1, nullptr, 0, nullptr, nullptr);
        std::string devPath(std::max(0, nP - 1), '\0');
        if (nP > 1) WideCharToMultiByte(CP_UTF8, 0, detail->DevicePath, -1, devPath.data(), nP, nullptr, nullptr);
        wchar_t dw[256]={}; std::string friendly = "Android USB ADB";
        if (SetupDiGetDeviceRegistryPropertyW(hInfo, &devInfo, SPDRP_FRIENDLYNAME, nullptr, reinterpret_cast<PBYTE>(dw), sizeof(dw), nullptr) ||
            SetupDiGetDeviceRegistryPropertyW(hInfo, &devInfo, SPDRP_DEVICEDESC, nullptr, reinterpret_cast<PBYTE>(dw), sizeof(dw), nullptr)) {
            int nD = WideCharToMultiByte(CP_UTF8, 0, dw, -1, nullptr, 0, nullptr, nullptr);
            if (nD > 1) { friendly.resize(nD - 1); WideCharToMultiByte(CP_UTF8, 0, dw, -1, friendly.data(), nD, nullptr, nullptr); }
        }
        std::string ser = "USB-ADB";
        size_t h1 = devPath.find('#'), h2 = (h1!=std::string::npos)?devPath.find('#', h1+1):std::string::npos;
        size_t h3 = (h2!=std::string::npos)?devPath.find('#', h2+1):std::string::npos;
        if (h2!=std::string::npos && h3!=std::string::npos && h3>h2+1) ser = devPath.substr(h2+1, h3-h2-1);
        list.push_back(UsbAdbDeviceInfo{devPath, friendly, ser});
    }
    SetupDiDestroyDeviceInfoList(hInfo);
#endif
    return list;
}

void AdbTransport::disconnect() { std::lock_guard<std::mutex> lk(m_ioMutex); m_connected=false; m_tlsActive=false; m_impl->closeAll(); }

bool AdbTransport::writeRaw(const uint8_t* data, size_t len) {
    size_t sent = 0;
    while (sent < len) {
#ifdef SYNCFRAME_HAS_OPENSSL
        if (m_impl->ssl) { int n = SSL_write(m_impl->ssl, data+sent, static_cast<int>(len-sent)); if (n<=0) return false; sent += n; continue; }
#endif
#ifdef _WIN32
        int n = ::send(m_impl->sock, reinterpret_cast<const char*>(data+sent), static_cast<int>(len-sent), 0); if (n<=0) return false; sent += n;
#else
        return false;
#endif
    }
    return true;
}

bool AdbTransport::readExact(uint8_t* dst, size_t len) {
    size_t got = 0;
    while (got < len) {
#ifdef SYNCFRAME_HAS_OPENSSL
        if (m_impl->ssl) { int n = SSL_read(m_impl->ssl, dst+got, static_cast<int>(len-got)); if (n<=0) return false; got += n; continue; }
#endif
#ifdef _WIN32
        int n = ::recv(m_impl->sock, reinterpret_cast<char*>(dst+got), static_cast<int>(len-got), 0); if (n<=0) return false; got += n;
#else
        return false;
#endif
    }
    return true;
}

bool AdbTransport::sendPacket(const AdbPacket& pkt) { auto b = AdbWire::serialize(pkt); return writeRaw(b.data(), b.size()); }

bool AdbTransport::recvPacket(AdbPacket& outPkt) {
    uint8_t hb[AdbWire::kHeaderSize];
    if (!readExact(hb, sizeof(hb)) || !AdbWire::parseHeader(hb, sizeof(hb), outPkt.header)) return false;
    outPkt.payload.resize(outPkt.header.dataLength);
    if (outPkt.header.dataLength > 0 && !readExact(outPkt.payload.data(), outPkt.header.dataLength)) return false;
    return AdbWire::verifyPayload(outPkt.header, outPkt.payload, true);
}

bool AdbTransport::upgradeToTls13(const AdbCrypto& crypto, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    m_impl->sslCtx = crypto.createAdbTlsClientContext(outError); if (!m_impl->sslCtx) return false;
    m_impl->ssl = SSL_new(m_impl->sslCtx); if (!m_impl->ssl) { outError = "SSL_new failed"; return false; }
    SSL_set_fd(m_impl->ssl, static_cast<int>(m_impl->sock));
    if (SSL_connect(m_impl->ssl) != 1) {
        char eb[256]={}; ERR_error_string_n(ERR_get_error(), eb, sizeof(eb));
        outError = std::string("TLS 1.3 handshake failed: ") + eb; return false;
    }
    m_tlsActive = true; return true;
#else
    (void)crypto; outError = "OpenSSL disabled"; return false;
#endif
}

bool AdbTransport::connectTcpOrTls(const std::string& host, uint16_t port, const AdbCrypto& crypto, int timeoutMs, std::string& outBanner, std::string& outError) {
    std::lock_guard<std::mutex> lk(m_ioMutex);
    m_connected = false; m_tlsActive = false; m_impl->closeAll();
#ifndef _WIN32
    (void)host; (void)port; (void)crypto; (void)timeoutMs; (void)outBanner; outError = "Win32 socket required"; return false;
#else
    auto t0 = std::chrono::steady_clock::now();
    addrinfo hints{}; hints.ai_family=AF_INET; hints.ai_socktype=SOCK_STREAM; hints.ai_protocol=IPPROTO_TCP;
    addrinfo* res = nullptr; std::string ps = std::to_string(port);
    if (getaddrinfo(host.c_str(), ps.c_str(), &hints, &res) != 0 || !res) { outError = "Cannot resolve " + host; return false; }
    SOCKET s = ::socket(res->ai_family, res->ai_socktype, res->ai_protocol);
    if (s == INVALID_SOCKET) { freeaddrinfo(res); outError = "Socket failed"; return false; }
    u_long nb = 1; ioctlsocket(s, FIONBIO, &nb); ::connect(s, res->ai_addr, static_cast<int>(res->ai_addrlen)); freeaddrinfo(res);
    fd_set wfds; FD_ZERO(&wfds); FD_SET(s, &wfds);
    timeval tv{ timeoutMs / 1000, (timeoutMs % 1000) * 1000 };
    if (::select(0, nullptr, &wfds, nullptr, &tv) <= 0) { closesocket(s); outError = "Timed out: " + host + ":" + ps; return false; }
    int soErr = 0, soLen = sizeof(soErr); getsockopt(s, SOL_SOCKET, SO_ERROR, reinterpret_cast<char*>(&soErr), &soLen);
    if (soErr != 0) { closesocket(s); outError = "Refused: " + host + ":" + ps; return false; }
    nb = 0; ioctlsocket(s, FIONBIO, &nb);
    DWORD ioT = static_cast<DWORD>(std::max(3000, timeoutMs));
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&ioT), sizeof(ioT));
    setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char*>(&ioT), sizeof(ioT));
    int nd = 1; setsockopt(s, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&nd), sizeof(nd));
    m_impl->sock = s;

    const std::string cnxn = "host::features=shell_v2,cmd,stat_v2,ls_v2,fixed_push_mkdir,apex,abb,abb_exec,sendrecv_v2";
    if (!sendPacket(AdbWire::makePacket(AdbCommand::CNXN, kAdbVersion, kAdbMaxPayload, cnxn, true))) { m_impl->closeAll(); outError="Send CNXN failed"; return false; }
    bool sentSig = false;
    for (int step=0; step<6; ++step) {
        AdbPacket resp;
        if (!recvPacket(resp)) { m_impl->closeAll(); outError="Device closed handshake (confirm prompt on phone)"; return false; }
        if (resp.cmd() == AdbCommand::CNXN) {
            m_maxPayload = std::max<uint32_t>(4096, std::min<uint32_t>(kAdbMaxPayload, resp.header.arg1));
            m_remoteBanner = resp.payloadAsString(); outBanner = m_remoteBanner; m_connected = true;
            m_lastLatencyMs = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now()-t0).count());
            return true;
        }
        if (resp.cmd() == AdbCommand::STLS) {
            if (!sendPacket(AdbWire::makePacket(AdbCommand::STLS, kAdbStlsVersion, 0)) || !upgradeToTls13(crypto, outError)) { m_impl->closeAll(); return false; }
            continue;
        }
        if (resp.cmd() == AdbCommand::AUTH && resp.header.arg0 == kAdbAuthToken) {
            if (!sentSig) {
                std::vector<uint8_t> sig;
                if (!crypto.signAdbToken(resp.payload, sig, outError)) { m_impl->closeAll(); return false; }
                sentSig = true;
                if (!sendPacket(AdbWire::makePacket(AdbCommand::AUTH, kAdbAuthSignature, 0, sig))) { m_impl->closeAll(); outError="Send AUTH sig failed"; return false; }
            } else {
                DWORD aw = 25000; setsockopt(m_impl->sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&aw), sizeof(aw));
                if (!sendPacket(AdbWire::makePacket(AdbCommand::AUTH, kAdbAuthRsaPublicKey, 0, crypto.androidPublicKeyPayload(), true))) { m_impl->closeAll(); outError="Send pubkey failed"; return false; }
            }
        }
    }
    m_impl->closeAll(); outError = "ADB handshake step limit"; return false;
#endif
}

bool AdbTransport::runShellCommand(const std::string& cmd, std::string& outOutput, std::string& outError) {
    std::lock_guard<std::mutex> lk(m_ioMutex); outOutput.clear();
    if (!m_connected) { outError = "Not connected"; return false; }
    auto t0 = std::chrono::steady_clock::now();
    uint32_t lid = m_nextLocalId++, rid = 0;
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "shell:" + cmd, true))) { m_connected=false; outError="OPEN shell failed"; return false; }
    while (true) {
        AdbPacket pkt; if (!recvPacket(pkt)) { m_connected=false; outError="Disconnected"; return false; }
        if (pkt.cmd()==AdbCommand::OKAY && pkt.header.arg1==lid) rid = pkt.header.arg0;
        else if (pkt.cmd()==AdbCommand::WRTE && pkt.header.arg1==lid) { rid = pkt.header.arg0; outOutput.append(reinterpret_cast<const char*>(pkt.payload.data()), pkt.payload.size()); sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid)); }
        else if (pkt.cmd()==AdbCommand::CLSE && pkt.header.arg1==lid) { if (rid) sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid)); break; }
    }
    m_lastLatencyMs = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now()-t0).count());
    return true;
}

bool AdbTransport::pushBytes(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outError) {
    std::lock_guard<std::mutex> lk(m_ioMutex);
    if (!m_connected) { outError = "Not connected"; return false; }
    uint32_t lid = m_nextLocalId++, rid = 0;
    if (!sendPacket(AdbWire::makePacket(AdbCommand::OPEN, lid, 0, "sync:", true))) { outError="OPEN sync: failed"; return false; }
    AdbPacket okP;
    while (true) {
        if (!recvPacket(okP)) { outError="sync: OKAY wait failed"; return false; }
        if (okP.cmd()==AdbCommand::OKAY && okP.header.arg1==lid) { rid = okP.header.arg0; break; }
        if (okP.cmd()==AdbCommand::CLSE && okP.header.arg1==lid) { outError="sync: rejected"; return false; }
    }
    auto wr = [&](const std::vector<uint8_t>& b) -> bool {
        if (!sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, b))) return false;
        AdbPacket a; while (recvPacket(a)) { if (a.cmd()==AdbCommand::OKAY && a.header.arg1==lid) return true; if (a.cmd()==AdbCommand::CLSE && a.header.arg1==lid) return false; }
        return false;
    };
    if (!wr(AdbWire::makeSyncRequest("SEND", remotePath + ",33188"))) { outError="SEND failed"; return false; }
    size_t lim = std::min<size_t>(65536, std::max<size_t>(4096, m_maxPayload - 16)), off = 0;
    while (off < data.size()) {
        uint32_t tk = static_cast<uint32_t>(std::min(lim, data.size()-off));
        if (!wr(AdbWire::makeSyncDataChunk(data.data()+off, tk))) { outError="DATA failed"; return false; }
        off += tk;
    }
    if (!wr(AdbWire::makeSyncDone(static_cast<uint32_t>(std::time(nullptr))))) { outError="DONE failed"; return false; }
    bool syncOk = false; AdbPacket rp;
    while (recvPacket(rp)) {
        if (rp.cmd()==AdbCommand::WRTE && rp.header.arg1==lid) {
            sendPacket(AdbWire::makePacket(AdbCommand::OKAY, lid, rid));
            if (rp.payload.size()>=4 && std::memcmp(rp.payload.data(),"OKAY",4)==0) syncOk = true;
            else outError = "SYNC FAIL: " + rp.payloadAsString();
            break;
        }
        if (rp.cmd()==AdbCommand::CLSE && rp.header.arg1==lid) break;
    }
    sendPacket(AdbWire::makePacket(AdbCommand::WRTE, lid, rid, AdbWire::makeSyncQuit()));
    sendPacket(AdbWire::makePacket(AdbCommand::CLSE, lid, rid));
    return syncOk;
}
} // namespace syncframe::transport
