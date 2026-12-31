#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::sync {

struct OtpMatch {
    bool found = false;
    std::string code;
    std::string sourceHint;
};

struct SensitivityCheck {
    bool isSensitive = false;
    std::string reason;
    std::string maskedPreview;
};

struct PhoneFileEntry {
    std::string name;
    std::string fullPath;
    bool isDirectory = false;
    int64_t sizeBytes = 0;
    std::string modifiedDate;
};

struct PhoneNotification {
    std::string packageName;
    std::string title;
    std::string text;
    std::string detectedOtp;
};

class ContinuityEngines {
public:
    // Normalizes Persian (۰-۹) and Arabic-Indic (٠-٩) digits to ASCII 0-9
    static std::string normalizeDigits(const std::string& utf8);

    // Extracts 4-8 digit OTP verification codes from Persian or English messages
    static OtpMatch detectOtp(const std::string& text);

    // Checks if clipboard text contains sensitive credentials (cards, tokens, PEM keys, passwords)
    static SensitivityCheck checkSensitiveClipboard(const std::string& text);

    // Parses Android `ls -la` output into clean sorted PhoneFileEntry list (folders first)
    static std::vector<PhoneFileEntry> parseLsOutput(const std::string& baseDir, const std::string& rawOutput);

    // Parses Android `dumpsys notification` text into recent notifications + auto OTP detection
    static std::vector<PhoneNotification> parseNotificationsDump(const std::string& rawDump, size_t maxItems = 20);
};

} // namespace syncframe::sync
