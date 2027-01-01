#pragma once

#include <string>
#include <vector>

namespace syncframe::audio {

struct SyncedLyricLine {
    double timeSec = 0.0;
    std::string primaryText;
    std::string translationText;
};

class LrcParser {
public:
    static bool containsPersianUtf8(const std::string& utf8);
    static std::vector<SyncedLyricLine> parseBilingualLrc(const std::string& lrcUtf8);
    static int activeIndexAtTime(const std::vector<SyncedLyricLine>& lines, double currentSec);
};

} // namespace syncframe::audio
