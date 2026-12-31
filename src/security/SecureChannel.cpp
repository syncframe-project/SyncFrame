#include "SecureChannel.hpp"
#include "CryptoPrimitives.hpp"
#include <cstring>
#ifdef SYNCFRAME_HAS_OPENSSL
#include <openssl/evp.h>
#include <openssl/ec.h>
#include <openssl/rand.h>
#include <openssl/core_names.h>
#include <openssl/param_build.h>
#endif

namespace syncframe::security {
struct SecureChannel::Impl {
#ifdef SYNCFRAME_HAS_OPENSSL
    EVP_PKEY* keyPair = nullptr;
    ~Impl() { if (keyPair) EVP_PKEY_free(keyPair); }
#endif
    std::vector<uint8_t> pubKeyBytes;
};
SecureChannel::SecureChannel() : m_impl(std::make_unique<Impl>()) {}
SecureChannel::~SecureChannel() = default;

bool SecureChannel::generateKeyPair(std::vector<uint8_t>& outPublicKey, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (m_impl->keyPair) { EVP_PKEY_free(m_impl->keyPair); m_impl->keyPair = nullptr; }
    EVP_PKEY_CTX* pctx = EVP_PKEY_CTX_new_id(EVP_PKEY_EC, nullptr);
    if (!pctx) { outError = "EVP_PKEY_CTX_new_id failed"; return false; }
    bool ok = (EVP_PKEY_keygen_init(pctx) == 1) &&
              (EVP_PKEY_CTX_set_ec_paramgen_curve_nid(pctx, NID_X9_62_prime256v1) == 1) &&
              (EVP_PKEY_keygen(pctx, &m_impl->keyPair) == 1);
    EVP_PKEY_CTX_free(pctx);
    if (!ok || !m_impl->keyPair) { outError = "ECDH-P256 keygen failed"; return false; }
    size_t pubLen = 0;
    if (EVP_PKEY_get_octet_string_param(m_impl->keyPair, OSSL_PKEY_PARAM_PUB_KEY, nullptr, 0, &pubLen) != 1 || pubLen == 0) {
        outError = "Query P-256 pubkey length failed"; return false;
    }
    outPublicKey.resize(pubLen);
    if (EVP_PKEY_get_octet_string_param(m_impl->keyPair, OSSL_PKEY_PARAM_PUB_KEY, outPublicKey.data(), pubLen, &pubLen) != 1) {
        outError = "Export P-256 pubkey failed"; return false;
    }
    m_impl->pubKeyBytes = outPublicKey;
    return true;
#else
    outPublicKey.assign(65, 0x04); outError = "Built without OpenSSL"; return false;
#endif
}

bool SecureChannel::deriveSession(const std::vector<uint8_t>& peerPublicKey, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (!m_impl->keyPair || peerPublicKey.empty()) { outError = "Missing keys"; return false; }
    OSSL_PARAM_BLD* bld = OSSL_PARAM_BLD_new();
    if (!bld) { outError = "OSSL_PARAM_BLD_new failed"; return false; }
    OSSL_PARAM_BLD_push_utf8_string(bld, OSSL_PKEY_PARAM_GROUP_NAME, "prime256v1", 0);
    OSSL_PARAM_BLD_push_octet_string(bld, OSSL_PKEY_PARAM_PUB_KEY, peerPublicKey.data(), peerPublicKey.size());
    OSSL_PARAM* params = OSSL_PARAM_BLD_to_param(bld);
    OSSL_PARAM_BLD_free(bld);
    EVP_PKEY_CTX* fromCtx = EVP_PKEY_CTX_new_from_name(nullptr, "EC", nullptr);
    EVP_PKEY* peerKey = nullptr;
    bool loadedPeer = fromCtx && params && (EVP_PKEY_fromdata_init(fromCtx) == 1) &&
                      (EVP_PKEY_fromdata(fromCtx, &peerKey, EVP_PKEY_PUBLIC_KEY, params) == 1);
    if (params) OSSL_PARAM_free(params);
    if (fromCtx) EVP_PKEY_CTX_free(fromCtx);
    if (!loadedPeer || !peerKey) { outError = "Invalid peer P-256 key"; return false; }
    EVP_PKEY_CTX* dctx = EVP_PKEY_CTX_new(m_impl->keyPair, nullptr);
    size_t secretLen = 0; std::vector<uint8_t> rawSecret;
    bool ok = dctx && (EVP_PKEY_derive_init(dctx) == 1) && (EVP_PKEY_derive_set_peer(dctx, peerKey) == 1) &&
              (EVP_PKEY_derive(dctx, nullptr, &secretLen) == 1);
    if (ok && secretLen > 0) { rawSecret.resize(secretLen); ok = (EVP_PKEY_derive(dctx, rawSecret.data(), &secretLen) == 1); }
    if (dctx) EVP_PKEY_CTX_free(dctx);
    EVP_PKEY_free(peerKey);
    if (!ok || rawSecret.empty()) { outError = "ECDH derive failed"; return false; }
    const std::string infoStr = "SyncFrame-STP3-E2E-v2";
    auto keyBytes = CryptoPrimitives::hkdfSha256(rawSecret, {}, std::vector<uint8_t>(infoStr.begin(), infoStr.end()), 32);
    std::memcpy(m_sessionKey.data(), keyBytes.data(), 32);
    m_sasCode = CryptoPrimitives::deriveSas6Digits(m_sessionKey);
    auto fp = CryptoPrimitives::sha256(m_sessionKey.data(), m_sessionKey.size());
    m_fingerprintHex = CryptoPrimitives::toHex(fp.data(), 8);
    m_established = true;
    return true;
#else
    (void)peerPublicKey; outError = "Built without OpenSSL"; return false;
#endif
}

bool SecureChannel::encrypt(const std::vector<uint8_t>& plaintext, const std::vector<uint8_t>& aad, EncryptedFrame& outFrame, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (!m_established) { outError = "Not established"; return false; }
    if (RAND_bytes(outFrame.nonce.data(), 4) != 1) { outError = "RAND_bytes failed"; return false; }
    uint64_t ctr = m_txCounter++;
    for (int i = 0; i < 8; ++i) outFrame.nonce[4 + i] = static_cast<uint8_t>((ctr >> (56 - i * 8)) & 0xFFu);
    EVP_CIPHER_CTX* ctx = EVP_CIPHER_CTX_new();
    if (!ctx) { outError = "EVP_CIPHER_CTX_new failed"; return false; }
    outFrame.ciphertext.resize(plaintext.size());
    int len = 0, total = 0;
    bool ok = (EVP_EncryptInit_ex(ctx, EVP_aes_256_gcm(), nullptr, nullptr, nullptr) == 1) &&
              (EVP_CIPHER_CTX_ctrl(ctx, EVP_CTRL_GCM_SET_IVLEN, 12, nullptr) == 1) &&
              (EVP_EncryptInit_ex(ctx, nullptr, nullptr, m_sessionKey.data(), outFrame.nonce.data()) == 1);
    if (ok && !aad.empty()) ok = (EVP_EncryptUpdate(ctx, nullptr, &len, aad.data(), static_cast<int>(aad.size())) == 1);
    if (ok && !plaintext.empty()) { ok = (EVP_EncryptUpdate(ctx, outFrame.ciphertext.data(), &len, plaintext.data(), static_cast<int>(plaintext.size())) == 1); total += len; }
    if (ok) { ok = (EVP_EncryptFinal_ex(ctx, outFrame.ciphertext.data() + total, &len) == 1); total += len; outFrame.ciphertext.resize(static_cast<size_t>(total)); }
    if (ok) ok = (EVP_CIPHER_CTX_ctrl(ctx, EVP_CTRL_GCM_GET_TAG, 16, outFrame.tag.data()) == 1);
    EVP_CIPHER_CTX_free(ctx);
    if (!ok) outError = "AES-256-GCM encrypt failed";
    return ok;
#else
    (void)plaintext; (void)aad; (void)outFrame; outError = "Built without OpenSSL"; return false;
#endif
}

bool SecureChannel::decrypt(const EncryptedFrame& frame, const std::vector<uint8_t>& aad, std::vector<uint8_t>& outPlaintext, std::string& outError) const {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (!m_established) { outError = "Not established"; return false; }
    EVP_CIPHER_CTX* ctx = EVP_CIPHER_CTX_new();
    if (!ctx) { outError = "EVP_CIPHER_CTX_new failed"; return false; }
    outPlaintext.resize(frame.ciphertext.size());
    int len = 0, total = 0;
    bool ok = (EVP_DecryptInit_ex(ctx, EVP_aes_256_gcm(), nullptr, nullptr, nullptr) == 1) &&
              (EVP_CIPHER_CTX_ctrl(ctx, EVP_CTRL_GCM_SET_IVLEN, 12, nullptr) == 1) &&
              (EVP_DecryptInit_ex(ctx, nullptr, nullptr, m_sessionKey.data(), frame.nonce.data()) == 1);
    if (ok && !aad.empty()) ok = (EVP_DecryptUpdate(ctx, nullptr, &len, aad.data(), static_cast<int>(aad.size())) == 1);
    if (ok && !frame.ciphertext.empty()) { ok = (EVP_DecryptUpdate(ctx, outPlaintext.data(), &len, frame.ciphertext.data(), static_cast<int>(frame.ciphertext.size())) == 1); total += len; }
    if (ok) { ok = (EVP_CIPHER_CTX_ctrl(ctx, EVP_CTRL_GCM_SET_TAG, 16, const_cast<uint8_t*>(frame.tag.data())) == 1) && (EVP_DecryptFinal_ex(ctx, outPlaintext.data() + total, &len) == 1); total += len; outPlaintext.resize(static_cast<size_t>(total)); }
    EVP_CIPHER_CTX_free(ctx);
    if (!ok) outError = "AES-256-GCM auth failed";
    return ok;
#else
    (void)frame; (void)aad; (void)outPlaintext; outError = "Built without OpenSSL"; return false;
#endif
}

bool SecureChannel::runSelfTest(std::string& outReport) {
    SecureChannel pc, phone;
    std::vector<uint8_t> pcPub, phonePub;
    std::string err;
    if (!pc.generateKeyPair(pcPub, err) || !phone.generateKeyPair(phonePub, err)) { outReport = "KeyGen: " + err; return false; }
    if (!pc.deriveSession(phonePub, err) || !phone.deriveSession(pcPub, err)) { outReport = "ECDH: " + err; return false; }
    if (pc.sasCode() != phone.sasCode()) { outReport = "SAS mismatch"; return false; }
    const std::string msg = "SyncFrame 2.0 E2E STP/3 Self-Test";
    std::vector<uint8_t> pt(msg.begin(), msg.end()), aad{'S','F','3',0}, dec, bad;
    EncryptedFrame ef;
    if (!pc.encrypt(pt, aad, ef, err) || !phone.decrypt(ef, aad, dec, err) || dec != pt) { outReport = "GCM: " + err; return false; }
    ef.ciphertext[0] ^= 0x55;
    if (phone.decrypt(ef, aad, bad, err)) { outReport = "Tamper not rejected"; return false; }
    outReport = "ECDH-P256 + AES-256-GCM OK (SAS=" + pc.sasCode() + ")";
    return true;
}
} // namespace syncframe::security
