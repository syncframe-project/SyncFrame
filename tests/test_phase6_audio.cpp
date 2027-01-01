#include "../src/audio/LrcParser.hpp"
#include <cmath>
#include <iostream>
#include <string>

using namespace syncframe::audio;
static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) {
    if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; }
    else   { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 6 Audiophile LRC & Dual-Language Lyrics Tests (C++20) ===\n";
    check(LrcParser::containsPersianUtf8("سلام دنیا"), "Detects Persian UTF-8 script");
    check(!LrcParser::containsPersianUtf8("La Isla Bonita 1987"), "Rejects pure ASCII as non-Persian");

    const std::string sample =
        "[ti:La Isla Bonita]\n"
        "[ar:Madonna]\n"
        "[00:12.50]Last night I dreamt of San Pedro\n"
        "[00:12.50]دیشب خواب سن پدرو را دیدم\n"
        "[00:16.00]Just like I'd never gone, I knew the song | انگار هرگز نرفته بودم، آهنگ را می‌شناختم\n"
        "[00:21.20][01:05.40]Tropical the island breeze\n"
        "[00:21.25]نسیم استوایی جزیره\n";

    auto lines = LrcParser::parseBilingualLrc(sample);
    check(lines.size() == 4, "Parses 4 chronological lines including repeated timestamp chorus");
    check(std::fabs(lines[0].timeSec - 12.50) < 0.01 && lines[0].primaryText == "Last night I dreamt of San Pedro", "Line 0 English primary text & timestamp accurate");
    check(lines[0].translationText == "دیشب خواب سن پدرو را دیدم", "Line 0 paired simultaneous Persian translation");
    check(lines[1].primaryText == "Just like I'd never gone, I knew the song" && lines[1].translationText == "انگار هرگز نرفته بودم، آهنگ را می‌شناختم", "Line 1 splits inline pipe dual-language lyrics");
    check(lines[2].primaryText == "Tropical the island breeze" && lines[2].translationText == "نسیم استوایی جزیره", "Line 2 pairs Persian line within 0.35s tolerance");
    check(std::fabs(lines[3].timeSec - 65.40) < 0.01, "Chorus repeated timestamp sorted at 01:05.40");
    check(LrcParser::activeIndexAtTime(lines, 14.0) == 0 && LrcParser::activeIndexAtTime(lines, 17.0) == 1, "Active lyric lookup finds exact synchronized line");
    check(LrcParser::activeIndexAtTime(lines, 5.0) == -1, "Returns -1 before first lyric timestamp");

    std::cout << "=== Phase 6 Audio Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail == 0 ? 0 : 1;
}
