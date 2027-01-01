#pragma once
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
struct ssl_ctx_st;
using SSL_CTX = ssl_ctx_st;

namespace syncframe::transport {
class AdbCrypto {
public:
    AdbCrypto();
    ~AdbCrypto();
    bool ensureKeyPair(const std::string& keyPath, std::string& outError);
    bool isReady() const { return m_ready; }
    std::string androidPublicKeyPayload() const { return m_androidPubKey; }
    std::string keyFingerprint() const { return m_fingerprint; }
    bool signAdbToken(const std::vector<uint8_t>& token, std::vector<uint8_t>& outSig, std::string& outError) const;
    SSL_CTX* createAdbTlsClientContext(std::string& outError) const;
    static bool runSelfTest(std::string& outReport);
private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    bool m_ready = false;
    std::string m_androidPubKey;
    std::string m_fingerprint;
};
} // namespace syncframe::transport
