#pragma once
#include <array>
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::security {
class CryptoPrimitives {
public:
    static std::array<uint8_t, 32> sha256(const uint8_t* data, size_t len);
    static std::array<uint8_t, 32> sha256(const std::vector<uint8_t>& data);
    static std::array<uint8_t, 32> sha256(const std::string& text);
    static std::array<uint8_t, 32> hmacSha256(const uint8_t* key, size_t keyLen, const uint8_t* data, size_t dataLen);
    static std::vector<uint8_t> hkdfSha256(const std::vector<uint8_t>& ikm, const std::vector<uint8_t>& salt, const std::vector<uint8_t>& info, size_t outLen);
    static uint32_t crc32c(const uint8_t* data, size_t len);
    static std::string base64Encode(const uint8_t* data, size_t len);
    static std::vector<uint8_t> base64Decode(const std::string& b64);
    static std::string toHex(const uint8_t* data, size_t len);
    static bool constantTimeEquals(const uint8_t* a, const uint8_t* b, size_t len);
    static std::string deriveSas6Digits(const std::array<uint8_t, 32>& sharedSecret);
};
} // namespace syncframe::security
