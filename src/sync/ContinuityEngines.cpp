#include "ContinuityEngines.hpp"

#include <algorithm>
#include <cctype>
#include <regex>
#include <sstream>

namespace syncframe::sync {

namespace {

bool containsAnyIcase(const std::string& haystack, const std::vector<std::string>& needles) {
    std::string low = haystack;
    std::transform(low.begin(), low.end(), low.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    for (const auto& n : needles) {
        if (low.find(n) != std::string::npos) return true;
    }
    return false;
}

bool luhnValid(const std::string& digits) {
    if (digits.size() < 13 || digits.size() > 19) return false;
    int sum = 0;
    bool alt = false;
    for (int i = static_cast<int>(digits.size()) - 1; i >= 0; --i) {
        int d = digits[i] - '0';
        if (alt) { d *= 2; if (d > 9) d -= 9; }
        sum += d;
        alt = !alt;
    }
    return (sum % 10) == 0;
}

} // namespace

std::string ContinuityEngines::normalizeDigits(const std::string& utf8) {
    std::string out;
    out.reserve(utf8.size());
    for (size_t i = 0; i < utf8.size(); ) {
        unsigned char c0 = static_cast<unsigned char>(utf8[i]);
        // Persian digits U+06F0..U+06F9 => UTF-8: 0xDB 0xB0..0xB9
        if (c0 == 0xDB && i + 1 < utf8.size()) {
            unsigned char c1 = static_cast<unsigned char>(utf8[i + 1]);
            if (c1 >= 0xB0 && c1 <= 0xB9) {
                out.push_back(static_cast<char>('0' + (c1 - 0xB0)));
                i += 2;
                continue;
            }
        }
        // Arabic-Indic digits U+0660..U+0669 => UTF-8: 0xD9 0xA0..0xA9
        if (c0 == 0xD9 && i + 1 < utf8.size()) {
            unsigned char c1 = static_cast<unsigned char>(utf8[i + 1]);
            if (c1 >= 0xA0 && c1 <= 0xA9) {
                out.push_back(static_cast<char>('0' + (c1 - 0xA0)));
                i += 2;
                continue;
            }
        }
        out.push_back(utf8[i++]);
    }
    return out;
}

OtpMatch ContinuityEngines::detectOtp(const std::string& text) {
    OtpMatch res;
    if (text.empty()) return res;
    std::string norm = normalizeDigits(text);

    // Require OTP-related context keywords (English or Persian) to avoid false positives on phone numbers/prices
    const bool hasKeyword =
        containsAnyIcase(norm, {"otp", "code", "verification", "verify", "passcode", "pin", "login", "2fa", "security"}) ||
        norm.find("کد") != std::string::npos ||
        norm.find("رمز") != std::string::npos ||
        norm.find("تایید") != std::string::npos ||
        norm.find("تأیید") != std::string::npos ||
        norm.find("ورود") != std::string::npos ||
        norm.find("پویا") != std::string::npos;

    if (!hasKeyword) return res;

    // Match 4 to 8 digit standalone code (including dashed 123-456)
    static const std::regex kDashedRe(R"(\b(\d{3})[-\s](\d{3})\b)");
    static const std::regex kDigitsRe(R"(\b(\d{4,8})\b)");
    std::smatch m;

    if (std::regex_search(norm, m, kDigitsRe) && m.size() >= 2) {
        std::string c = m[1].str();
        // Skip obvious calendar years like 2025/2026/1404/1405 unless accompanied by explicit "code:"
        if (c.size() == 4 && (c == "2025" || c == "2026" || c == "1404" || c == "1405")) {
            std::string rest = m.suffix().str();
            if (std::regex_search(rest, m, kDigitsRe) && m.size() >= 2) {
                res.found = true; res.code = m[1].str(); res.sourceHint = "OTP";
                return res;
            }
        }
        res.found = true;
        res.code = c;
        res.sourceHint = (norm.find("کد") != std::string::npos || norm.find("رمز") != std::string::npos) ? "Persian OTP" : "OTP";
        return res;
    }

    if (std::regex_search(norm, m, kDashedRe) && m.size() >= 3) {
        res.found = true;
        res.code = m[1].str() + m[2].str();
        res.sourceHint = "OTP";
        return res;
    }
    return res;
}

SensitivityCheck ContinuityEngines::checkSensitiveClipboard(const std::string& text) {
    SensitivityCheck sc;
    if (text.empty()) return sc;
    std::string norm = normalizeDigits(text);

    if (norm.find("-----BEGIN ") != std::string::npos && norm.find("PRIVATE KEY-----") != std::string::npos) {
        sc.isSensitive = true;
        sc.reason = "Private Key";
        sc.maskedPreview = "[PROTECTED PRIVATE KEY]";
        return sc;
    }

    // API tokens / bearer / github / openai keys
    static const std::regex kTokenRe(R"(\b(ghp_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9]{20,}|AIza[0-9A-Za-z\-_]{30,}|Bearer\s+[A-Za-z0-9\-._~+/]+=*)\b)");
    if (std::regex_search(norm, kTokenRe)) {
        sc.isSensitive = true;
        sc.reason = "API Token";
        sc.maskedPreview = "[PROTECTED TOKEN]";
        return sc;
    }

    // 16-digit bank / credit card numbers (with optional spaces or dashes, Luhn verified)
    static const std::regex kCardRe(R"(\b(?:\d[ -]?){13,19}\b)");
    std::smatch m;
    if (std::regex_search(norm, m, kCardRe)) {
        std::string digits;
        for (char c : m.str()) if (std::isdigit(static_cast<unsigned char>(c))) digits.push_back(c);
        if (luhnValid(digits)) {
            sc.isSensitive = true;
            sc.reason = "Bank Card";
            sc.maskedPreview = digits.substr(0, 4) + "-****-****-" + digits.substr(digits.size() - 4);
            return sc;
        }
    }

    // Explicit password assignment
    static const std::regex kPassRe(R"(\b(password|passwd|passphrase)\s*[:=]\s*\S+)", std::regex::icase);
    if (std::regex_search(norm, kPassRe)) {
        sc.isSensitive = true;
        sc.reason = "Password";
        sc.maskedPreview = "[PROTECTED PASSWORD]";
        return sc;
    }

    return sc;
}

std::vector<PhoneFileEntry> ContinuityEngines::parseLsOutput(const std::string& baseDir, const std::string& rawOutput) {
    std::vector<PhoneFileEntry> entries;
    std::string dir = baseDir;
    while (dir.size() > 1 && dir.back() == '/') dir.pop_back();

    std::istringstream iss(rawOutput);
    std::string line;
    while (std::getline(iss, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.size() < 12) continue;
        char t = line[0];
        if (t != 'd' && t != '-' && t != 'l') continue;

        // Typical toybox/Android `ls -la`: drwxrwx--- 2 root everybody 4096 2026-12-30 14:20 Download
        std::istringstream lss(line);
        std::string perms, links, owner, group, sizeStr, dateStr, timeStr;
        if (!(lss >> perms >> links >> owner >> group >> sizeStr >> dateStr >> timeStr)) continue;
        std::string name;
        std::getline(lss, name);
        size_t firstNonSpace = name.find_first_not_of(" \t");
        if (firstNonSpace == std::string::npos) continue;
        name = name.substr(firstNonSpace);
        if (name == "." || name == "..") continue;
        size_t arrow = name.find(" -> ");
        if (arrow != std::string::npos) name = name.substr(0, arrow);

        PhoneFileEntry e;
        e.name = name;
        e.fullPath = (dir == "/" ? "/" : (dir + "/")) + name;
        e.isDirectory = (t == 'd' || t == 'l');
        try { e.sizeBytes = std::stoll(sizeStr); } catch (...) { e.sizeBytes = 0; }
        e.modifiedDate = dateStr + " " + timeStr;
        entries.push_back(std::move(e));
    }

    std::sort(entries.begin(), entries.end(), [](const PhoneFileEntry& a, const PhoneFileEntry& b) {
        if (a.isDirectory != b.isDirectory) return a.isDirectory > b.isDirectory;
        return a.name < b.name;
    });
    return entries;
}

std::vector<PhoneNotification> ContinuityEngines::parseNotificationsDump(const std::string& rawDump, size_t maxItems) {
    std::vector<PhoneNotification> list;
    std::istringstream iss(rawDump);
    std::string line;
    PhoneNotification cur;
    bool inRecord = false;

    auto flushCur = [&]() {
        if (!inRecord) return;
        if (!cur.title.empty() || !cur.text.empty()) {
            auto otp = detectOtp(cur.title + " " + cur.text);
            if (otp.found) cur.detectedOtp = otp.code;
            list.push_back(cur);
        }
        cur = PhoneNotification{};
        inRecord = false;
    };

    while (std::getline(iss, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.find("NotificationRecord(") != std::string::npos) {
            flushCur();
            if (list.size() >= maxItems) break;
            inRecord = true;
            size_t p = line.find("pkg=");
            if (p != std::string::npos) {
                size_t sp = line.find_first_of(" )", p + 4);
                cur.packageName = line.substr(p + 4, (sp == std::string::npos) ? std::string::npos : (sp - p - 4));
            }
            continue;
        }
        if (!inRecord) continue;

        auto extractVal = [&](const std::string& key) -> std::string {
            size_t pos = line.find(key);
            if (pos == std::string::npos) return "";
            size_t eq = line.find('=', pos);
            if (eq == std::string::npos) return "";
            std::string v = line.substr(eq + 1);
            // Strip leading type tag like "String (" or "SpannableString ("
            size_t lp = v.find('(');
            size_t rp = v.rfind(')');
            if (lp != std::string::npos && rp != std::string::npos && rp > lp) {
                v = v.substr(lp + 1, rp - lp - 1);
            }
            while (!v.empty() && (v.front() == ' ' || v.front() == '[')) v.erase(v.begin());
            while (!v.empty() && (v.back() == ' ' || v.back() == ']')) v.pop_back();
            return v;
        };

        if (line.find("android.title=") != std::string::npos) {
            std::string v = extractVal("android.title=");
            if (!v.empty() && v != "null") cur.title = v;
        } else if (line.find("android.text=") != std::string::npos) {
            std::string v = extractVal("android.text=");
            if (!v.empty() && v != "null") cur.text = v;
        }
    }
    flushCur();
    return list;
}

} // namespace syncframe::sync
