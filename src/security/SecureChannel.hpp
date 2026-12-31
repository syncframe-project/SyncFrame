#pragma once
#include <array>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace syncframe::security {
struct EncryptedFrame {
    std::array<uint8_t, 12> nonce{};
    std::vector<uint8_t> ciphertext;
    std::array<uint8_t, 16> tag{};
};
class SecureChannel {
public:
    SecureChannel();
    ~SecureChannel();
    bool generateKeyPair(std::vector<uint8_t>& outPublicKey, std::string& outError);
    bool deriveSession(const std::vector<uint8_t>& peerPublicKey, std::string& outError);
    bool isEstablished() const { return m_established; }
    std::string sasCode() const { return m_sasCode; }
    std::string fingerprintHex() const { return m_fingerprintHex; }
    bool encrypt(const std::vector<uint8_t>& plaintext, const std::vector<uint8_t>& aad, EncryptedFrame& outFrame, std::string& outError);
    bool decrypt(const EncryptedFrame& frame, const std::vector<uint8_t>& aad, std::vector<uint8_t>& outPlaintext, std::string& outError) const;
    static bool runSelfTest(std::string& outReport);
private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    std::array<uint8_t, 32> m_sessionKey{};
    uint64_t m_txCounter = 1;
    bool m_established = false;
    std::string m_sasCode;
    std::string m_fingerprintHex;
};
} // namespace syncframe::security
