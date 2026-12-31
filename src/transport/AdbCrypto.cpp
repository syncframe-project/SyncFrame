#include "AdbCrypto.hpp"
#include "../security/CryptoPrimitives.hpp"
#include <cstring>
#include <filesystem>
#include <fstream>
#include <sstream>
#ifdef SYNCFRAME_HAS_OPENSSL
#include <openssl/bio.h>
#include <openssl/bn.h>
#include <openssl/core_names.h>
#include <openssl/evp.h>
#include <openssl/pem.h>
#include <openssl/rsa.h>
#include <openssl/ssl.h>
#include <openssl/x509.h>
#endif

namespace syncframe::transport {
namespace {
#ifdef SYNCFRAME_HAS_OPENSSL
inline void writeLe32(uint8_t* p, uint32_t v) {
    p[0] = static_cast<uint8_t>(v & 0xFFu);
    p[1] = static_cast<uint8_t>((v >> 8) & 0xFFu);
    p[2] = static_cast<uint8_t>((v >> 16) & 0xFFu);
    p[3] = static_cast<uint8_t>((v >> 24) & 0xFFu);
}

bool encodeAndroidRsaPubKey(EVP_PKEY* pkey, std::string& outB64, std::string& outFp) {
    BIGNUM* n = nullptr;
    BIGNUM* e = nullptr;
    if (EVP_PKEY_get_bn_param(pkey, OSSL_PKEY_PARAM_RSA_N, &n) != 1 ||
        EVP_PKEY_get_bn_param(pkey, OSSL_PKEY_PARAM_RSA_E, &e) != 1 || !n || !e) {
        if (n) BN_free(n);
        if (e) BN_free(e);
        return false;
    }
    constexpr uint32_t kNumWords = 64;
    BN_CTX* ctx = BN_CTX_new();
    BIGNUM* r32 = BN_new();
    BIGNUM* r = BN_new();
    BIGNUM* rr = BN_new();
    BIGNUM* n0invBn = BN_new();
    BIGNUM* rem = BN_new();
    BIGNUM* nCopy = BN_dup(n);
    BN_set_bit(r32, 32);
    BN_set_bit(r, 2048);
    BN_mod_sqr(rr, r, n, ctx);
    BN_mod(rem, n, r32, ctx);
    BN_mod_inverse(n0invBn, rem, r32, ctx);
    BN_sub(n0invBn, r32, n0invBn);
    uint32_t n0inv = static_cast<uint32_t>(BN_get_word(n0invBn));
    uint32_t exp = static_cast<uint32_t>(BN_get_word(e));
    std::vector<uint8_t> blob(524, 0);
    writeLe32(blob.data(), kNumWords);
    writeLe32(blob.data() + 4, n0inv);
    for (uint32_t i = 0; i < kNumWords; ++i) {
        BN_div(nCopy, rem, nCopy, r32, ctx);
        writeLe32(blob.data() + 8 + i * 4, static_cast<uint32_t>(BN_get_word(rem)));
    }
    for (uint32_t i = 0; i < kNumWords; ++i) {
        BN_div(rr, rem, rr, r32, ctx);
        writeLe32(blob.data() + 264 + i * 4, static_cast<uint32_t>(BN_get_word(rem)));
    }
    writeLe32(blob.data() + 520, exp);
    BN_free(n); BN_free(e); BN_free(r32); BN_free(r); BN_free(rr);
    BN_free(n0invBn); BN_free(rem); BN_free(nCopy); BN_CTX_free(ctx);

    outB64 = security::CryptoPrimitives::base64Encode(blob.data(), blob.size()) + " syncframe@pc";
    auto h = security::CryptoPrimitives::sha256(blob);
    outFp = security::CryptoPrimitives::toHex(h.data(), 8);
    return true;
}

// Pure C++20 file I/O + OpenSSL memory BIO (NEVER passes FILE* across Windows DLL CRT boundary!)
EVP_PKEY* readPrivateKeyFromFile(const std::filesystem::path& filePath) {
    std::ifstream ifs(filePath, std::ios::binary);
    if (!ifs.is_open()) return nullptr;
    std::ostringstream ss;
    ss << ifs.rdbuf();
    std::string pem = ss.str();
    if (pem.empty()) return nullptr;

    BIO* bio = BIO_new_mem_buf(pem.data(), static_cast<int>(pem.size()));
    if (!bio) return nullptr;
    EVP_PKEY* pkey = PEM_read_bio_PrivateKey(bio, nullptr, nullptr, nullptr);
    BIO_free(bio);
    return pkey;
}

bool writePrivateKeyToFile(const std::filesystem::path& filePath, EVP_PKEY* pkey) {
    if (!pkey) return false;
    BIO* bio = BIO_new(BIO_s_mem());
    if (!bio) return false;
    bool ok = (PEM_write_bio_PrivateKey(bio, pkey, nullptr, nullptr, 0, nullptr, nullptr) == 1);
    if (!ok) {
        BIO_free(bio);
        return false;
    }
    char* dataPtr = nullptr;
    long dataLen = BIO_get_mem_data(bio, &dataPtr);
    if (!dataPtr || dataLen <= 0) {
        BIO_free(bio);
        return false;
    }
    try {
        if (filePath.has_parent_path()) {
            std::filesystem::create_directories(filePath.parent_path());
        }
        std::ofstream ofs(filePath, std::ios::binary | std::ios::trunc);
        if (!ofs.is_open()) {
            BIO_free(bio);
            return false;
        }
        ofs.write(dataPtr, static_cast<std::streamsize>(dataLen));
        ofs.flush();
        ok = ofs.good();
    } catch (...) {
        ok = false;
    }
    BIO_free(bio);
    return ok;
}
#endif
} // namespace

struct AdbCrypto::Impl {
#ifdef SYNCFRAME_HAS_OPENSSL
    EVP_PKEY* pkey = nullptr;
    ~Impl() { if (pkey) EVP_PKEY_free(pkey); }
#endif
};

AdbCrypto::AdbCrypto() : m_impl(std::make_unique<Impl>()) {}
AdbCrypto::~AdbCrypto() = default;

bool AdbCrypto::ensureKeyPair(const std::string& keyPath, std::string& outError) {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (m_impl->pkey) { EVP_PKEY_free(m_impl->pkey); m_impl->pkey = nullptr; }
    m_ready = false;

    std::filesystem::path fsPath;
    if (!keyPath.empty()) {
        std::u8string u8(reinterpret_cast<const char8_t*>(keyPath.data()), keyPath.size());
        fsPath = std::filesystem::path(u8);
        std::error_code ec;
        if (std::filesystem::exists(fsPath, ec)) {
            m_impl->pkey = readPrivateKeyFromFile(fsPath);
        }
    }

    if (!m_impl->pkey) {
        EVP_PKEY_CTX* kctx = EVP_PKEY_CTX_new_id(EVP_PKEY_RSA, nullptr);
        if (!kctx) { outError = "EVP_PKEY_CTX_new_id(RSA) failed"; return false; }
        bool ok = (EVP_PKEY_keygen_init(kctx) == 1) &&
                  (EVP_PKEY_CTX_set_rsa_keygen_bits(kctx, 2048) == 1) &&
                  (EVP_PKEY_keygen(kctx, &m_impl->pkey) == 1);
        EVP_PKEY_CTX_free(kctx);
        if (!ok || !m_impl->pkey) { outError = "RSA-2048 keygen failed"; return false; }

        if (!fsPath.empty()) {
            writePrivateKeyToFile(fsPath, m_impl->pkey);
        }
    }

    if (!encodeAndroidRsaPubKey(m_impl->pkey, m_androidPubKey, m_fingerprint)) {
        outError = "RSAPublicKey encode failed";
        return false;
    }
    m_ready = true;
    return true;
#else
    (void)keyPath;
    outError = "Built without OpenSSL";
    return false;
#endif
}

bool AdbCrypto::signAdbToken(const std::vector<uint8_t>& token, std::vector<uint8_t>& outSig, std::string& outError) const {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (!m_ready || !m_impl->pkey || token.size() != 20) { outError = "Invalid token/key"; return false; }
    EVP_PKEY_CTX* sctx = EVP_PKEY_CTX_new(m_impl->pkey, nullptr);
    if (!sctx) { outError = "EVP_PKEY_CTX_new failed"; return false; }
    size_t sigLen = 0;
    bool ok = (EVP_PKEY_sign_init(sctx) == 1) &&
              (EVP_PKEY_CTX_set_rsa_padding(sctx, RSA_PKCS1_PADDING) == 1) &&
              (EVP_PKEY_CTX_set_signature_md(sctx, EVP_sha1()) == 1) &&
              (EVP_PKEY_sign(sctx, nullptr, &sigLen, token.data(), token.size()) == 1);
    if (ok && sigLen > 0) {
        outSig.resize(sigLen);
        ok = (EVP_PKEY_sign(sctx, outSig.data(), &sigLen, token.data(), token.size()) == 1);
        outSig.resize(sigLen);
    }
    EVP_PKEY_CTX_free(sctx);
    if (!ok) outError = "RSA sign failed";
    return ok;
#else
    (void)token; (void)outSig;
    outError = "Built without OpenSSL";
    return false;
#endif
}

SSL_CTX* AdbCrypto::createAdbTlsClientContext(std::string& outError) const {
#ifdef SYNCFRAME_HAS_OPENSSL
    if (!m_ready || !m_impl->pkey) { outError = "RSA key not ready"; return nullptr; }
    X509* cert = X509_new();
    if (!cert) { outError = "X509_new failed"; return nullptr; }
    X509_set_version(cert, 2);
    ASN1_INTEGER_set(X509_get_serialNumber(cert), 1);
    X509_gmtime_adj(X509_getm_notBefore(cert), -86400);
    X509_gmtime_adj(X509_getm_notAfter(cert), 315360000L);
    X509_set_pubkey(cert, m_impl->pkey);
    X509_NAME* name = X509_get_subject_name(cert);
    X509_NAME_add_entry_by_txt(name, "C", MBSTRING_ASC, reinterpret_cast<const unsigned char*>("US"), -1, -1, 0);
    X509_NAME_add_entry_by_txt(name, "O", MBSTRING_ASC, reinterpret_cast<const unsigned char*>("SyncFrame"), -1, -1, 0);
    X509_NAME_add_entry_by_txt(name, "CN", MBSTRING_ASC, reinterpret_cast<const unsigned char*>("syncframe@pc"), -1, -1, 0);
    X509_set_issuer_name(cert, name);
    if (X509_sign(cert, m_impl->pkey, EVP_sha256()) == 0) { X509_free(cert); outError = "X509_sign failed"; return nullptr; }

    SSL_CTX* ctx = SSL_CTX_new(TLS_client_method());
    if (!ctx) { X509_free(cert); outError = "SSL_CTX_new failed"; return nullptr; }
    SSL_CTX_set_min_proto_version(ctx, TLS1_3_VERSION);
    SSL_CTX_set_max_proto_version(ctx, TLS1_3_VERSION);
    SSL_CTX_set_verify(ctx, SSL_VERIFY_NONE, nullptr);
    bool ok = (SSL_CTX_use_certificate(ctx, cert) == 1) && (SSL_CTX_use_PrivateKey(ctx, m_impl->pkey) == 1);
    X509_free(cert);
    if (!ok) { SSL_CTX_free(ctx); outError = "Bind TLS cert failed"; return nullptr; }
    return ctx;
#else
    outError = "Built without OpenSSL";
    return nullptr;
#endif
}

bool AdbCrypto::runSelfTest(std::string& outReport) {
    // Exercise BOTH PEM disk-write AND PEM disk-read via Memory-BIO (prevents any Windows Applink regressions!)
    std::error_code ec;
    auto tmpPath = std::filesystem::temp_directory_path(ec) / "syncframe_selftest_adbkey.pem";
    std::filesystem::remove(tmpPath, ec);
    auto u8 = tmpPath.u8string();
    std::string pathStr(reinterpret_cast<const char*>(u8.data()), u8.size());

    AdbCrypto c1, c2;
    std::string err;
    if (!c1.ensureKeyPair(pathStr, err)) {
        std::filesystem::remove(tmpPath, ec);
        outReport = "RSA write: " + err;
        return false;
    }
    if (!c2.ensureKeyPair(pathStr, err) || c1.keyFingerprint() != c2.keyFingerprint()) {
        std::filesystem::remove(tmpPath, ec);
        outReport = "RSA reload mismatch: " + err;
        return false;
    }
    std::filesystem::remove(tmpPath, ec);

    std::vector<uint8_t> tok(20, 0x42), sig;
    if (!c2.signAdbToken(tok, sig, err) || sig.size() != 256) {
        outReport = "Sign: " + err;
        return false;
    }
#ifdef SYNCFRAME_HAS_OPENSSL
    SSL_CTX* ctx = c2.createAdbTlsClientContext(err);
    if (!ctx) { outReport = "TLS1.3: " + err; return false; }
    SSL_CTX_free(ctx);
#endif
    outReport = "ADB RSA-2048 BIO-PEM + TLS 1.3 OK (fp=" + c2.keyFingerprint() + ")";
    return true;
}

} // namespace syncframe::transport
