#pragma once
#include <cstddef>
#include <cstdint>
#include <vector>

namespace syncframe::transport {
enum class Stp3Channel : uint8_t { Control=1, Video=2, Audio=3, File=4, Clipboard=5, Input=6, Telemetry=7, Pairing=8 };
enum Stp3Flags : uint8_t { Stp3FlagNone=0, Stp3FlagEncrypted=1, Stp3FlagCompressed=2, Stp3FlagAck=4, Stp3FlagEndStream=8 };
struct Stp3Frame { Stp3Channel channel=Stp3Channel::Control; uint8_t flags=0; uint16_t streamId=0; uint32_t sequence=0; std::vector<uint8_t> payload; };
class Stp3Codec {
public:
    static constexpr size_t kHeaderSize = 20;
    static constexpr uint32_t kMaxPayloadBytes = 16 * 1024 * 1024;
    static std::vector<uint8_t> encode(const Stp3Frame& frame);
    static bool decodeSingle(const uint8_t* bytes, size_t len, Stp3Frame& outFrame, size_t& outConsumed);
};
class Stp3StreamDecoder {
public:
    void feed(const uint8_t* data, size_t len);
    bool popFrame(Stp3Frame& outFrame);
    size_t bufferedBytes() const { return m_buf.size(); }
    void clear() { m_buf.clear(); }
private:
    std::vector<uint8_t> m_buf;
};
} // namespace syncframe::transport
