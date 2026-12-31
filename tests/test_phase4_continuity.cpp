#include "../src/sync/ContinuityEngines.hpp"
#include <iostream>
#include <string>

using namespace syncframe::sync;
static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) {
    if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; }
    else   { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 4 Continuity & Sync Hub Unit Tests (C++20) ===\n";

    // 1. Persian & Arabic digit normalization
    check(ContinuityEngines::normalizeDigits("کد: ۴۸۲۹۱۰ و ١٢٣٤") == "کد: 482910 و 1234",
          "Normalizes Persian & Arabic-Indic digits to ASCII");

    // 2. Persian OTP detection
    auto pOtp = ContinuityEngines::detectOtp("بانک ملت: رمز پویا شما ۵۹۳۸۱۲ می باشد.");
    check(pOtp.found && pOtp.code == "593812", "Detects Persian SMS OTP (593812)");

    // 3. English OTP detection
    auto eOtp = ContinuityEngines::detectOtp("Your Google verification code is 741-920. Do not share.");
    check(eOtp.found && eOtp.code == "741920", "Detects dashed English OTP (741920)");

    // 4. Non-OTP message must NOT trigger false positive
    auto noOtp = ContinuityEngines::detectOtp("Meeting at 1405 with 120000 tomans invoice.");
    check(!noOtp.found, "Rejects normal text without OTP keywords");

    // 5. SensitiveClipboardGuard (Private Key, API Token, Bank Card, Normal Text)
    auto sKey = ContinuityEngines::checkSensitiveClipboard("-----BEGIN RSA PRIVATE KEY-----\nMIIE...");
    check(sKey.isSensitive && sKey.reason == "Private Key", "Detects PEM private key");

    auto sTok = ContinuityEngines::checkSensitiveClipboard("ghp_1234567890abcdefghij1234567890");
    check(sTok.isSensitive && sTok.reason == "API Token", "Detects GitHub PAT token");

    auto sCard = ContinuityEngines::checkSensitiveClipboard("Card: 4532 0151 1283 0366");
    check(sCard.isSensitive && sCard.reason == "Bank Card" && sCard.maskedPreview == "4532-****-****-0366",
          "Detects & masks Luhn-valid bank card");

    auto sSafe = ContinuityEngines::checkSensitiveClipboard("Hello SyncFrame 2.0!");
    check(!sSafe.isSensitive, "Allows normal clipboard text");

    // 6. PhoneFileParser (`ls -la` sorting folders first)
    std::string fakeLs =
        "total 24\n"
        "drwxrwx--- 2 root everybody 4096 2026-12-30 14:20 .\n"
        "drwxrwx--- 8 root everybody 4096 2026-12-30 14:20 ..\n"
        "-rw-rw---- 1 root everybody 1048576 2026-12-31 10:15 song.flac\n"
        "drwxrwx--- 3 root everybody 4096 2026-12-31 09:00 Download\n";
    auto files = ContinuityEngines::parseLsOutput("/sdcard", fakeLs);
    check(files.size() == 2 && files[0].isDirectory && files[0].name == "Download" &&
          !files[1].isDirectory && files[1].sizeBytes == 1048576,
          "PhoneFileParser parses & sorts folders before files");

    // 7. Notification parser + automatic OTP extraction
    std::string fakeDump =
        "  NotificationRecord(0x123 pkg=com.google.android.apps.messaging user=UserHandle{0})\n"
        "    android.title=String (Bank Mellat)\n"
        "    android.text=String (کد تایید ورود شما: ۸۴۷۲۹۱)\n"
        "  NotificationRecord(0x456 pkg=org.telegram.messenger user=UserHandle{0})\n"
        "    android.title=String (Mohsen)\n"
        "    android.text=String (سلام خوبی؟)\n";
    auto notifs = ContinuityEngines::parseNotificationsDump(fakeDump);
    check(notifs.size() == 2 && notifs[0].detectedOtp == "847291" && notifs[1].title == "Mohsen",
          "Notification parser extracts messages & auto-detects Persian OTP (847291)");

    std::cout << "=== Phase 4 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return (gFail == 0) ? 0 : 1;
}
