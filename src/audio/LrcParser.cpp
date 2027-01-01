#include "LrcParser.hpp"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <sstream>

namespace syncframe::audio {

namespace {

std::string trimWs(const std::string& s) {
    size_t a = 0, b = s.size();
    while (a < b && (s[a] == ' ' || s[a] == '\t' || s[a] == '\r' || s[a] == '\n')) ++a;
    while (b > a && (s[b - 1] == ' ' || s[b - 1] == '\t' || s[b - 1] == '\r' || s[b - 1] == '\n')) --b;
    return s.substr(a, b - a);
}

std::string stripWordTags(const std::string& s) {
    std::string out;
    out.reserve(s.size());
    bool inTag = false;
    for (size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '<' && i + 4 < s.size() && s[i + 1] >= '0' && s[i + 1] <= '9') { inTag = true; continue; }
        if (inTag && s[i] == '>') { inTag = false; continue; }
        if (!inTag) out.push_back(s[i]);
    }
    return trimWs(out);
}

struct RawStampLine { double sec = 0.0; int order = 0; bool isFa = false; std::string text; };

} // namespace

bool LrcParser::containsPersianUtf8(const std::string& utf8) {
    for (size_t i = 0; i + 1 < utf8.size(); ++i) {
        uint8_t b0 = static_cast<uint8_t>(utf8[i]);
        uint8_t b1 = static_cast<uint8_t>(utf8[i + 1]);
        if ((b0 >= 0xD8 && b0 <= 0xDB) && (b1 >= 0x80 && b1 <= 0xBF)) return true;
    }
    return false;
}

std::vector<SyncedLyricLine> LrcParser::parseBilingualLrc(const std::string& lrcUtf8) {
    std::vector<RawStampLine> raw;
    std::istringstream iss(lrcUtf8);
    std::string line;
    int seq = 0;
    double offsetSec = 0.0;

    while (std::getline(iss, line)) {
        line = trimWs(line);
        if (line.empty()) continue;

        if (line.rfind("[offset:", 0) == 0 && line.back() == ']') {
            offsetSec = std::strtod(line.substr(8, line.size() - 9).c_str(), nullptr) / 1000.0;
            continue;
        }

        std::vector<double> stamps;
        size_t pos = 0;
        while (pos < line.size() && line[pos] == '[') {
            size_t rb = line.find(']', pos + 1);
            if (rb == std::string::npos) break;
            std::string inner = line.substr(pos + 1, rb - pos - 1);
            size_t colon = inner.find(':');
            if (colon == std::string::npos || colon == 0) break;
            bool digitsOk = true;
            for (size_t k = 0; k < colon; ++k) if (inner[k] < '0' || inner[k] > '9') digitsOk = false;
            if (!digitsOk) break;
            int mins = std::atoi(inner.substr(0, colon).c_str());
            double secs = std::strtod(inner.substr(colon + 1).c_str(), nullptr);
            stamps.push_back(std::max(0.0, mins * 60.0 + secs + offsetSec));
            pos = rb + 1;
            while (pos < line.size() && (line[pos] == ' ' || line[pos] == '\t')) ++pos;
        }

        if (stamps.empty()) continue;
        std::string txt = stripWordTags(line.substr(pos));
        if (txt.empty()) continue;

        size_t pipePos = txt.find(" | ");
        for (double ts : stamps) {
            if (pipePos != std::string::npos) {
                std::string left = trimWs(txt.substr(0, pipePos));
                std::string right = trimWs(txt.substr(pipePos + 3));
                if (!left.empty()) raw.push_back(RawStampLine{ts, seq++, containsPersianUtf8(left), left});
                if (!right.empty()) raw.push_back(RawStampLine{ts, seq++, containsPersianUtf8(right), right});
            } else {
                raw.push_back(RawStampLine{ts, seq++, containsPersianUtf8(txt), txt});
            }
        }
    }

    std::stable_sort(raw.begin(), raw.end(), [](const RawStampLine& a, const RawStampLine& b) {
        if (std::fabs(a.sec - b.sec) > 0.001) return a.sec < b.sec;
        return a.order < b.order;
    });

    std::vector<SyncedLyricLine> merged;
    merged.reserve(raw.size());
    for (const auto& r : raw) {
        if (!merged.empty() &&
            std::fabs(r.sec - merged.back().timeSec) <= 0.35 &&
            merged.back().translationText.empty() &&
            !containsPersianUtf8(merged.back().primaryText) &&
            r.isFa) {
            merged.back().translationText = r.text;
        } else if (!merged.empty() &&
                   std::fabs(r.sec - merged.back().timeSec) <= 0.35 &&
                   merged.back().translationText.empty() &&
                   containsPersianUtf8(merged.back().primaryText) &&
                   !r.isFa) {
            merged.back().translationText = merged.back().primaryText;
            merged.back().primaryText = r.text;
        } else {
            merged.push_back(SyncedLyricLine{r.sec, r.text, ""});
        }
    }
    return merged;
}

int LrcParser::activeIndexAtTime(const std::vector<SyncedLyricLine>& lines, double currentSec) {
    if (lines.empty()) return -1;
    int best = -1;
    for (int i = 0; i < static_cast<int>(lines.size()); ++i) {
        if (lines[i].timeSec <= currentSec + 0.08) best = i;
        else break;
    }
    return best;
}

} // namespace syncframe::audio
