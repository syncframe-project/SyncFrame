#include "PrivacyMasker.hpp"
#include <regex>

namespace syncframe::security {
std::string PrivacyMasker::redact(const std::string& input) {
    std::string out = input;
    static const std::regex kPemRe(R"(-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z0-9 ]*PRIVATE KEY-----)");
    out = std::regex_replace(out, kPemRe, "[REDACTED_PRIVATE_KEY]");
    static const std::regex kSecretRe(R"(\b(token|password|passwd|secret|pairing_?code|otp|auth_?key)\s*[:=]\s*([^\s,;"]+))", std::regex::icase);
    out = std::regex_replace(out, kSecretRe, "$1=[REDACTED]");
    static const std::regex kIpv4Re(R"(\b(\d{1,3}\.\d{1,3})\.\d{1,3}\.\d{1,3}\b)");
    out = std::regex_replace(out, kIpv4Re, "$1.x.x");
    static const std::regex kLongHexRe(R"(\b[0-9a-fA-F]{32,}\b)");
    out = std::regex_replace(out, kLongHexRe, "[REDACTED_HEX]");
    return out;
}
} // namespace syncframe::security
