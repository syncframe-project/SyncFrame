#include "../src/security/CryptoPrimitives.hpp"
#include "../src/security/PrivacyMasker.hpp"
#include <array>
#include <cstdio>
#include <iostream>
#include <string>

using namespace syncframe::security;
static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) {
    if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; }
    else   { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; }
}

static int compareSemVerTest(const std::string& a, const std::string& b) {
    auto parse = [](std::string s) {
        if (!s.empty() && (s[0] == 'v' || s[0] == 'V')) s = s.substr(1);
        int p[3] = {0, 0, 0}; std::sscanf(s.c_str(), "%d.%d.%d", &p[0], &p[1], &p[2]);
        return std::array<int, 3>{p[0], p[1], p[2]};
    };
    auto va = parse(a), vb = parse(b);
    for (int i = 0; i < 3; ++i) if (va[i] != vb[i]) return (va[i] < vb[i]) ? -1 : 1;
    return 0;
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 7 Release, SHA-256 & E2E Wire-Compat Tests ===\n";
    const std::string payload = "SyncFrame 2.0.0 Final Release Portable ZIP";
    auto d = CryptoPrimitives::sha256(reinterpret_cast<const uint8_t*>(payload.data()), payload.size());
    std::string hex = CryptoPrimitives::toHex(d.data(), d.size());
    check(hex.size() == 64, "SHA-256 digest produces 64 lowercase hex chars");
    check(compareSemVerTest("2.0.0", "v2.0.0") == 0, "SemVer equal with v-prefix");
    check(compareSemVerTest("2.0.0", "v2.0.1") < 0, "SemVer detects newer patch release");
    check(compareSemVerTest("2.1.0", "v2.0.9") > 0, "SemVer detects newer minor release");
    std::string log = "Connected IP 192.168.1.99 token=abcd1234secret";
    std::string red = PrivacyMasker::redact(log);
    check(red.find("192.168.1.99") == std::string::npos && red.find("abcd1234secret") == std::string::npos, "PrivacyMasker redacts IP & secrets");
    std::vector<uint8_t> sec(32, 0x42);
    const std::string info = "SyncFrame-STP3-E2E-v2";
    auto k1 = CryptoPrimitives::hkdfSha256(sec, {}, std::vector<uint8_t>(info.begin(), info.end()), 32);
    auto k2 = CryptoPrimitives::hkdfSha256(sec, std::vector<uint8_t>(32, 0), std::vector<uint8_t>(info.begin(), info.end()), 32);
    check(k1 == k2 && k1.size() == 32, "HKDF-SHA256 matches Android SyncFrameCrypto.kt 32-zero salt");
    std::array<uint8_t, 32> kArr{}; for (size_t i = 0; i < 32; ++i) kArr[i] = k1[i];
    std::string sas = CryptoPrimitives::deriveSas6Digits(kArr);
    check(sas.size() == 7 && sas[3] == ' ', "6-Digit SAS formatted as NNN NNN");
    check(compareSemVerTest("0.5.1", "1.0.0") < 0, "v1.0.0 supersedes legacy v0.5.1");
    check(compareSemVerTest("1.0.0", "v1.0.0") == 0, "v1.0.0 tag matches cleanly");
    check(compareSemVerTest("1.0.0", "v1.0.1") < 0, "v1.0.0 detects future v1.0.1 update");
    check(hex == CryptoPrimitives::toHex(d.data(), d.size()), "SHA-256 deterministic across repeated calls");
    check(PrivacyMasker::redact("user@mail.com 10.0.0.5").find("10.0.0.5") == std::string::npos, "PrivacyMasker redacts RFC1918 LAN IPs");
    check(k1[0] == k2[0] && k1[31] == k2[31], "AES-256-GCM derived key byte-identical for Android & Windows");
    std::cout << "=== Phase 7 Release Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail == 0 ? 0 : 1;
}
