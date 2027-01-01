#pragma once
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::transport {
enum class AdbCommand : uint32_t {
    SYNC = 0x434E5953u, CNXN = 0x4E584E43u, AUTH = 0x48545541u,
    OPEN = 0x4E45504Fu, OKAY = 0x59414B4Fu, CLSE = 0x45534C43u,
    WRTE = 0x45545257u, STLS = 0x534C5453u
};
constexpr uint32_t kAdbVersion = 0x01000001u;
constexpr uint32_t kAdbMaxPayload = 256 * 1024;
constexpr uint32_t kAdbAuthToken = 1;
constexpr uint32_t kAdbAuthSignature = 2;
constexpr uint32_t kAdbAuthRsaPublicKey = 3;
constexpr uint32_t kAdbStlsVersion = 0x01000000u;

struct AdbHeader { uint32_t command=0, arg0=0, arg1=0, dataLength=0, dataCrc32=0, magic=0; };
struct AdbPacket {
    AdbHeader header;
    std::vector<uint8_t> payload;
    AdbCommand cmd() const { return static_cast<AdbCommand>(header.command); }
    std::string payloadAsString() const;
};
class AdbWire {
public:
    static constexpr size_t kHeaderSize = 24;
    static uint32_t payloadChecksum(const uint8_t* data, size_t len);
    static AdbPacket makePacket(AdbCommand cmd, uint32_t arg0, uint32_t arg1, const std::vector<uint8_t>& payload = {});
    static AdbPacket makePacket(AdbCommand cmd, uint32_t arg0, uint32_t arg1, const std::string& textPayload, bool nullTerminate = false);
    static std::vector<uint8_t> serialize(const AdbPacket& pkt);
    static bool parseHeader(const uint8_t* bytes, size_t len, AdbHeader& outHeader);
    static bool verifyPayload(const AdbHeader& header, const std::vector<uint8_t>& payload, bool allowZeroChecksum = true);
    static std::vector<uint8_t> makeSyncRequest(const char id[4], const std::string& pathWithMode);
    static std::vector<uint8_t> makeSyncDataChunk(const uint8_t* data, uint32_t len);
    static std::vector<uint8_t> makeSyncDone(uint32_t mtimeUnixSec);
    static std::vector<uint8_t> makeSyncQuit();
};
} // namespace syncframe::transport
