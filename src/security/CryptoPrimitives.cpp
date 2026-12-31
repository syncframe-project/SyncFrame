#include "CryptoPrimitives.hpp"
#include <algorithm>
#include <cstdio>
#include <cstring>

namespace syncframe::security {
namespace {
inline uint32_t rotr(uint32_t x, uint32_t n) { return (x >> n) | (x << (32 - n)); }
constexpr uint32_t kSha256K[64] = {
    0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
    0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
    0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
    0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
    0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
    0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
    0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
    0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u
};
void sha256Transform(uint32_t state[8], const uint8_t block[64]) {
    uint32_t w[64];
    for (int i = 0; i < 16; ++i) {
        w[i] = (static_cast<uint32_t>(block[i*4]) << 24) | (static_cast<uint32_t>(block[i*4+1]) << 16) |
               (static_cast<uint32_t>(block[i*4+2]) << 8) | static_cast<uint32_t>(block[i*4+3]);
    }
    for (int i = 16; i < 64; ++i) {
        uint32_t s0 = rotr(w[i-15], 7) ^ rotr(w[i-15], 18) ^ (w[i-15] >> 3);
        uint32_t s1 = rotr(w[i-2], 17) ^ rotr(w[i-2], 19) ^ (w[i-2] >> 10);
        w[i] = w[i-16] + s0 + w[i-7] + s1;
    }
    uint32_t a=state[0], b=state[1], c=state[2], d=state[3], e=state[4], f=state[5], g=state[6], h=state[7];
    for (int i = 0; i < 64; ++i) {
        uint32_t S1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25);
        uint32_t ch = (e & f) ^ ((~e) & g);
        uint32_t temp1 = h + S1 + ch + kSha256K[i] + w[i];
        uint32_t S0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22);
        uint32_t maj = (a & b) ^ (a & c) ^ (b & c);
        uint32_t temp2 = S0 + maj;
        h = g; g = f; f = e; e = d + temp1; d = c; c = b; b = a; a = temp1 + temp2;
    }
    state[0]+=a; state[1]+=b; state[2]+=c; state[3]+=d; state[4]+=e; state[5]+=f; state[6]+=g; state[7]+=h;
}
} // namespace

std::array<uint8_t, 32> CryptoPrimitives::sha256(const uint8_t* data, size_t len) {
    uint32_t state[8] = { 0x6a09e667u, 0xbb67ae85u, 0x3c6ef372u, 0xa54ff53au, 0x510e527fu, 0x9b05688cu, 0x1f83d9abu, 0x5be0cd19u };
    size_t pos = 0;
    while (len - pos >= 64) { sha256Transform(state, data + pos); pos += 64; }
    uint8_t tail[128]{};
    size_t rem = len - pos;
    if (rem > 0 && data) std::memcpy(tail, data + pos, rem);
    tail[rem] = 0x80;
    size_t totalBlocks = (rem + 9 <= 64) ? 1 : 2;
    uint64_t bitLen = static_cast<uint64_t>(len) * 8ULL;
    size_t lenOff = totalBlocks * 64 - 8;
    for (int i = 0; i < 8; ++i) tail[lenOff + i] = static_cast<uint8_t>((bitLen >> (56 - i * 8)) & 0xFFu);
    sha256Transform(state, tail);
    if (totalBlocks == 2) sha256Transform(state, tail + 64);
    std::array<uint8_t, 32> out{};
    for (int i = 0; i < 8; ++i) {
        out[i*4]   = static_cast<uint8_t>((state[i] >> 24) & 0xFFu);
        out[i*4+1] = static_cast<uint8_t>((state[i] >> 16) & 0xFFu);
        out[i*4+2] = static_cast<uint8_t>((state[i] >> 8) & 0xFFu);
        out[i*4+3] = static_cast<uint8_t>(state[i] & 0xFFu);
    }
    return out;
}
std::array<uint8_t, 32> CryptoPrimitives::sha256(const std::vector<uint8_t>& d) { return sha256(d.data(), d.size()); }
std::array<uint8_t, 32> CryptoPrimitives::sha256(const std::string& t) { return sha256(reinterpret_cast<const uint8_t*>(t.data()), t.size()); }

std::array<uint8_t, 32> CryptoPrimitives::hmacSha256(const uint8_t* key, size_t keyLen, const uint8_t* data, size_t dataLen) {
    uint8_t kPad[64]{};
    if (keyLen > 64) { auto h = sha256(key, keyLen); std::memcpy(kPad, h.data(), 32); }
    else if (key && keyLen > 0) { std::memcpy(kPad, key, keyLen); }
    std::vector<uint8_t> inner(64 + dataLen);
    for (int i = 0; i < 64; ++i) inner[i] = kPad[i] ^ 0x36u;
    if (data && dataLen > 0) std::memcpy(inner.data() + 64, data, dataLen);
    auto ih = sha256(inner);
    uint8_t outer[96];
    for (int i = 0; i < 64; ++i) outer[i] = kPad[i] ^ 0x5cu;
    std::memcpy(outer + 64, ih.data(), 32);
    return sha256(outer, sizeof(outer));
}

std::vector<uint8_t> CryptoPrimitives::hkdfSha256(const std::vector<uint8_t>& ikm, const std::vector<uint8_t>& salt, const std::vector<uint8_t>& info, size_t outLen) {
    std::vector<uint8_t> realSalt = salt.empty() ? std::vector<uint8_t>(32, 0) : salt;
    auto prk = hmacSha256(realSalt.data(), realSalt.size(), ikm.data(), ikm.size());
    std::vector<uint8_t> okm, prev;
    okm.reserve(outLen);
    uint8_t counter = 1;
    while (okm.size() < outLen) {
        std::vector<uint8_t> buf;
        buf.insert(buf.end(), prev.begin(), prev.end());
        buf.insert(buf.end(), info.begin(), info.end());
        buf.push_back(counter++);
        auto t = hmacSha256(prk.data(), prk.size(), buf.data(), buf.size());
        prev.assign(t.begin(), t.end());
        size_t take = std::min(outLen - okm.size(), t.size());
        okm.insert(okm.end(), t.begin(), t.begin() + take);
    }
    return okm;
}

uint32_t CryptoPrimitives::crc32c(const uint8_t* data, size_t len) {
    uint32_t crc = 0xFFFFFFFFu;
    for (size_t i = 0; i < len; ++i) {
        crc ^= data[i];
        for (int b = 0; b < 8; ++b) crc = (crc & 1u) ? ((crc >> 1) ^ 0x82F63B78u) : (crc >> 1);
    }
    return ~crc;
}

std::string CryptoPrimitives::base64Encode(const uint8_t* data, size_t len) {
    static constexpr char kTab[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    std::string out; out.reserve(((len + 2) / 3) * 4);
    for (size_t i = 0; i < len; i += 3) {
        uint32_t n = static_cast<uint32_t>(data[i]) << 16;
        if (i + 1 < len) n |= static_cast<uint32_t>(data[i + 1]) << 8;
        if (i + 2 < len) n |= static_cast<uint32_t>(data[i + 2]);
        out.push_back(kTab[(n >> 18) & 63]);
        out.push_back(kTab[(n >> 12) & 63]);
        out.push_back((i + 1 < len) ? kTab[(n >> 6) & 63] : '=');
        out.push_back((i + 2 < len) ? kTab[n & 63] : '=');
    }
    return out;
}

std::vector<uint8_t> CryptoPrimitives::base64Decode(const std::string& b64) {
    auto val = [](char c) -> int {
        if (c >= 'A' && c <= 'Z') return c - 'A';
        if (c >= 'a' && c <= 'z') return c - 'a' + 26;
        if (c >= '0' && c <= '9') return c - '0' + 52;
        if (c == '+') return 62;
        if (c == '/') return 63;
        return -1;
    };
    std::vector<uint8_t> out;
    int buf = 0, bits = -8;
    for (char c : b64) {
        if (c == '=') break;
        int v = val(c);
        if (v < 0) continue;
        buf = (buf << 6) | v;
        bits += 6;
        if (bits >= 0) { out.push_back(static_cast<uint8_t>((buf >> bits) & 0xFF)); bits -= 8; }
    }
    return out;
}

std::string CryptoPrimitives::toHex(const uint8_t* data, size_t len) {
    static constexpr char kHex[] = "0123456789abcdef";
    std::string out; out.reserve(len * 2);
    for (size_t i = 0; i < len; ++i) { out.push_back(kHex[(data[i] >> 4) & 0xF]); out.push_back(kHex[data[i] & 0xF]); }
    return out;
}

bool CryptoPrimitives::constantTimeEquals(const uint8_t* a, const uint8_t* b, size_t len) {
    uint8_t diff = 0;
    for (size_t i = 0; i < len; ++i) diff |= (a[i] ^ b[i]);
    return diff == 0;
}

std::string CryptoPrimitives::deriveSas6Digits(const std::array<uint8_t, 32>& sharedSecret) {
    auto h = sha256(sharedSecret.data(), sharedSecret.size());
    uint32_t num = (static_cast<uint32_t>(h[0]) << 24) | (static_cast<uint32_t>(h[1]) << 16) |
                   (static_cast<uint32_t>(h[2]) << 8) | static_cast<uint32_t>(h[3]);
    uint32_t code = num % 1000000u;
    char buf[16];
    std::snprintf(buf, sizeof(buf), "%03u %03u", code / 1000u, code % 1000u);
    return std::string(buf);
}
} // namespace syncframe::security
