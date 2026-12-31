#include "SfwallLoader.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstring>
#include <fstream>
#include <unordered_map>

namespace syncframe::core {

namespace {

uint16_t readU16(const uint8_t* p) {
    return static_cast<uint16_t>(p[0]) | (static_cast<uint16_t>(p[1]) << 8);
}

uint32_t readU32(const uint8_t* p) {
    return static_cast<uint32_t>(p[0]) |
           (static_cast<uint32_t>(p[1]) << 8) |
           (static_cast<uint32_t>(p[2]) << 16) |
           (static_cast<uint32_t>(p[3]) << 24);
}

// Clean RFC 1951 BitStream & Canonical Huffman decoder
struct BitReader {
    const uint8_t* data = nullptr;
    size_t size = 0;
    size_t bytePos = 0;
    uint32_t bitBuf = 0;
    int bitCount = 0;

    bool ensure(int n) {
        while (bitCount < n) {
            if (bytePos >= size) return false;
            bitBuf |= static_cast<uint32_t>(data[bytePos++]) << bitCount;
            bitCount += 8;
        }
        return true;
    }

    bool readBits(int n, uint32_t& out) {
        if (n == 0) { out = 0; return true; }
        if (!ensure(n)) return false;
        out = bitBuf & ((1u << n) - 1u);
        bitBuf >>= n;
        bitCount -= n;
        return true;
    }

    void alignByte() {
        int drop = bitCount & 7;
        bitBuf >>= drop;
        bitCount -= drop;
    }
};

struct HuffmanTree {
    static constexpr int MAX_BITS = 15;
    std::array<int, MAX_BITS + 1> count{};
    std::array<int, 320> symbols{};
    int maxLen = 0;

    bool build(const uint8_t* lengths, int numSymbols) {
        count.fill(0);
        maxLen = 0;
        for (int i = 0; i < numSymbols; ++i) {
            if (lengths[i] > MAX_BITS) return false;
            count[lengths[i]]++;
            if (lengths[i] > maxLen) maxLen = lengths[i];
        }
        if (maxLen == 0) return true;

        int left = 1;
        for (int len = 1; len <= MAX_BITS; ++len) {
            left <<= 1;
            left -= count[len];
            if (left < 0) return false;
        }

        std::array<int, MAX_BITS + 1> offs{};
        for (int len = 1; len < MAX_BITS; ++len) {
            offs[len + 1] = offs[len] + count[len];
        }
        for (int sym = 0; sym < numSymbols; ++sym) {
            if (lengths[sym] != 0) {
                symbols[offs[lengths[sym]]++] = sym;
            }
        }
        return true;
    }

    bool decode(BitReader& br, int& outSym) const {
        int code = 0;
        int first = 0;
        int index = 0;
        for (int len = 1; len <= maxLen; ++len) {
            uint32_t bit = 0;
            if (!br.readBits(1, bit)) return false;
            code |= static_cast<int>(bit);
            int cnt = count[len];
            if (code - cnt < first) {
                outSym = symbols[index + (code - first)];
                return true;
            }
            index += cnt;
            first += cnt;
            first <<= 1;
            code <<= 1;
        }
        return false;
    }
};

std::string extractJsonString(const std::string& json, const std::string& key, const std::string& fallback) {
    std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    if (pos == std::string::npos) return fallback;
    pos = json.find(':', pos + needle.size());
    if (pos == std::string::npos) return fallback;
    size_t q1 = json.find('"', pos + 1);
    if (q1 == std::string::npos) return fallback;
    size_t q2 = json.find('"', q1 + 1);
    if (q2 == std::string::npos) return fallback;
    return json.substr(q1 + 1, q2 - q1 - 1);
}

double extractJsonNumber(const std::string& json, const std::string& key, double fallback) {
    std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    if (pos == std::string::npos) return fallback;
    pos = json.find(':', pos + needle.size());
    if (pos == std::string::npos) return fallback;
    ++pos;
    while (pos < json.size() && (json[pos] == ' ' || json[pos] == '\t' || json[pos] == '\r' || json[pos] == '\n')) ++pos;
    char* endPtr = nullptr;
    double val = std::strtod(json.c_str() + pos, &endPtr);
    if (endPtr == json.c_str() + pos) return fallback;
    return val;
}

bool extractJsonBool(const std::string& json, const std::string& key, bool fallback) {
    std::string needle = "\"" + key + "\"";
    size_t pos = json.find(needle);
    if (pos == std::string::npos) return fallback;
    pos = json.find(':', pos + needle.size());
    if (pos == std::string::npos) return fallback;
    ++pos;
    while (pos < json.size() && (json[pos] == ' ' || json[pos] == '\t')) ++pos;
    if (json.compare(pos, 4, "true") == 0) return true;
    if (json.compare(pos, 5, "false") == 0) return false;
    return fallback;
}

std::vector<float> fastBoxBlur(const std::vector<uint8_t>& src, int w, int h, int r) {
    std::vector<float> tmp(static_cast<size_t>(w) * h, 0.0f);
    std::vector<float> dst(static_cast<size_t>(w) * h, 0.0f);
    float inv = 1.0f / static_cast<float>(2 * r + 1);

    for (int y = 0; y < h; ++y) {
        size_t row = static_cast<size_t>(y) * w;
        float sum = static_cast<float>(src[row]) * static_cast<float>(r + 1);
        for (int x = 1; x <= r && x < w; ++x) sum += static_cast<float>(src[row + x]);
        for (int x = 0; x < w; ++x) {
            tmp[row + x] = sum * inv;
            int xAdd = std::min(w - 1, x + r + 1);
            int xSub = std::max(0, x - r);
            sum += static_cast<float>(src[row + xAdd]) - static_cast<float>(src[row + xSub]);
        }
    }
    for (int x = 0; x < w; ++x) {
        float sum = tmp[x] * static_cast<float>(r + 1);
        for (int y = 1; y <= r && y < h; ++y) sum += tmp[static_cast<size_t>(y) * w + x];
        for (int y = 0; y < h; ++y) {
            dst[static_cast<size_t>(y) * w + x] = sum * inv;
            int yAdd = std::min(h - 1, y + r + 1);
            int ySub = std::max(0, y - r);
            sum += tmp[static_cast<size_t>(yAdd) * w + x] - tmp[static_cast<size_t>(ySub) * w + x];
        }
    }
    return dst;
}

} // namespace

bool SfwallLoader::inflateRaw(const uint8_t* src, size_t srcLen, std::vector<uint8_t>& dst, size_t expectedSize) {
    static constexpr uint16_t kLenBase[29] = {
        3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31,
        35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258
    };
    static constexpr uint8_t kLenExtra[29] = {
        0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2,
        3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0
    };
    static constexpr uint16_t kDistBase[30] = {
        1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193,
        257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577
    };
    static constexpr uint8_t kDistExtra[30] = {
        0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6,
        7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13
    };
    static constexpr uint8_t kCodeLenOrder[19] = {
        16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15
    };

    dst.clear();
    if (expectedSize > 0 && expectedSize < 64 * 1024 * 1024) {
        dst.reserve(expectedSize);
    }

    BitReader br{src, srcLen, 0, 0, 0};
    uint32_t bFinal = 0;

    while (!bFinal) {
        uint32_t bType = 0;
        if (!br.readBits(1, bFinal) || !br.readBits(2, bType)) return false;

        if (bType == 0) {
            // Uncompressed stored block
            br.alignByte();
            if (br.bytePos + 4 > br.size) return false;
            uint16_t len = readU16(br.data + br.bytePos);
            uint16_t nlen = readU16(br.data + br.bytePos + 2);
            br.bytePos += 4;
            if (static_cast<uint16_t>(~len) != nlen) return false;
            if (br.bytePos + len > br.size) return false;
            dst.insert(dst.end(), br.data + br.bytePos, br.data + br.bytePos + len);
            br.bytePos += len;
        } else if (bType == 1 || bType == 2) {
            HuffmanTree litLenTree;
            HuffmanTree distTree;

            if (bType == 1) {
                std::array<uint8_t, 288> ll{};
                std::array<uint8_t, 32> dl{};
                for (int i = 0; i <= 143; ++i) ll[i] = 8;
                for (int i = 144; i <= 255; ++i) ll[i] = 9;
                for (int i = 256; i <= 279; ++i) ll[i] = 7;
                for (int i = 280; i <= 287; ++i) ll[i] = 8;
                dl.fill(5);
                if (!litLenTree.build(ll.data(), 288) || !distTree.build(dl.data(), 32)) return false;
            } else {
                uint32_t hlit = 0, hdist = 0, hclen = 0;
                if (!br.readBits(5, hlit) || !br.readBits(5, hdist) || !br.readBits(4, hclen)) return false;
                int numLit = static_cast<int>(hlit) + 257;
                int numDist = static_cast<int>(hdist) + 1;
                int numCode = static_cast<int>(hclen) + 4;
                if (numLit > 286 || numDist > 30) return false;

                std::array<uint8_t, 19> codeLens{};
                for (int i = 0; i < numCode; ++i) {
                    uint32_t v = 0;
                    if (!br.readBits(3, v)) return false;
                    codeLens[kCodeLenOrder[i]] = static_cast<uint8_t>(v);
                }
                HuffmanTree codeTree;
                if (!codeTree.build(codeLens.data(), 19)) return false;

                std::vector<uint8_t> allLens(static_cast<size_t>(numLit + numDist), 0);
                int idx = 0;
                while (idx < numLit + numDist) {
                    int sym = 0;
                    if (!codeTree.decode(br, sym)) return false;
                    if (sym < 16) {
                        allLens[idx++] = static_cast<uint8_t>(sym);
                    } else if (sym == 16) {
                        if (idx == 0) return false;
                        uint32_t rep = 0;
                        if (!br.readBits(2, rep)) return false;
                        uint8_t prev = allLens[idx - 1];
                        int cnt = static_cast<int>(rep) + 3;
                        if (idx + cnt > numLit + numDist) return false;
                        for (int k = 0; k < cnt; ++k) allLens[idx++] = prev;
                    } else if (sym == 17) {
                        uint32_t rep = 0;
                        if (!br.readBits(3, rep)) return false;
                        int cnt = static_cast<int>(rep) + 3;
                        if (idx + cnt > numLit + numDist) return false;
                        for (int k = 0; k < cnt; ++k) allLens[idx++] = 0;
                    } else if (sym == 18) {
                        uint32_t rep = 0;
                        if (!br.readBits(7, rep)) return false;
                        int cnt = static_cast<int>(rep) + 11;
                        if (idx + cnt > numLit + numDist) return false;
                        for (int k = 0; k < cnt; ++k) allLens[idx++] = 0;
                    } else {
                        return false;
                    }
                }
                if (!litLenTree.build(allLens.data(), numLit) ||
                    !distTree.build(allLens.data() + numLit, numDist)) {
                    return false;
                }
            }

            while (true) {
                int sym = 0;
                if (!litLenTree.decode(br, sym)) return false;
                if (sym < 256) {
                    dst.push_back(static_cast<uint8_t>(sym));
                } else if (sym == 256) {
                    break;
                } else {
                    int lenIdx = sym - 257;
                    if (lenIdx < 0 || lenIdx >= 29) return false;
                    uint32_t extra = 0;
                    if (!br.readBits(kLenExtra[lenIdx], extra)) return false;
                    size_t length = kLenBase[lenIdx] + extra;

                    int distSym = 0;
                    if (!distTree.decode(br, distSym) || distSym < 0 || distSym >= 30) return false;
                    uint32_t distExtra = 0;
                    if (!br.readBits(kDistExtra[distSym], distExtra)) return false;
                    size_t distance = kDistBase[distSym] + distExtra;
                    if (distance == 0 || distance > dst.size()) return false;

                    for (size_t k = 0; k < length; ++k) {
                        uint8_t b = dst[dst.size() - distance];
                        dst.push_back(b);
                    }
                }
            }
        } else {
            return false;
        }
    }
    return true;
}

bool SfwallLoader::loadFromFile(const std::string& filePath, SfwallPackage& outPkg, std::string& outError) {
    outPkg = SfwallPackage{};
    outError.clear();

    std::ifstream ifs(filePath, std::ios::binary | std::ios::ate);
    if (!ifs.is_open()) {
        outError = "Cannot open .sfwall file: " + filePath;
        return false;
    }
    std::streamsize sz = ifs.tellg();
    if (sz < 22 || sz > 128 * 1024 * 1024) {
        outError = "Invalid .sfwall archive size";
        return false;
    }
    std::vector<uint8_t> buf(static_cast<size_t>(sz));
    ifs.seekg(0, std::ios::beg);
    if (!ifs.read(reinterpret_cast<char*>(buf.data()), sz)) {
        outError = "Failed to read .sfwall file";
        return false;
    }

    // Locate End of Central Directory (0x06054b50)
    size_t maxSearch = std::min<size_t>(buf.size(), 65557);
    size_t eocdPos = std::string::npos;
    for (size_t i = buf.size() - 22; ; --i) {
        if (readU32(buf.data() + i) == 0x06054b50u) {
            eocdPos = i;
            break;
        }
        if (i == 0 || (buf.size() - i) >= maxSearch) break;
    }
    if (eocdPos == std::string::npos) {
        outError = "Invalid ZIP EOCD signature in .sfwall";
        return false;
    }

    uint16_t totalEntries = readU16(buf.data() + eocdPos + 10);
    uint32_t cdSize = readU32(buf.data() + eocdPos + 12);
    uint32_t cdOffset = readU32(buf.data() + eocdPos + 16);
    if (static_cast<size_t>(cdOffset) + cdSize > buf.size()) {
        outError = "Corrupt ZIP central directory in .sfwall";
        return false;
    }

    std::unordered_map<std::string, std::vector<uint8_t>> files;
    size_t pos = cdOffset;
    for (uint16_t e = 0; e < totalEntries; ++e) {
        if (pos + 46 > buf.size() || readU32(buf.data() + pos) != 0x02014b50u) {
            outError = "Corrupt central directory entry";
            return false;
        }
        uint16_t method = readU16(buf.data() + pos + 10);
        uint32_t compSize = readU32(buf.data() + pos + 20);
        uint32_t uncompSize = readU32(buf.data() + pos + 24);
        uint16_t nameLen = readU16(buf.data() + pos + 28);
        uint16_t extraLen = readU16(buf.data() + pos + 30);
        uint16_t commentLen = readU16(buf.data() + pos + 32);
        uint32_t localHeaderOff = readU32(buf.data() + pos + 42);

        if (pos + 46 + nameLen > buf.size()) return false;
        std::string name(reinterpret_cast<const char*>(buf.data() + pos + 46), nameLen);
        pos += 46 + nameLen + extraLen + commentLen;

        if (localHeaderOff + 30 > buf.size() || readU32(buf.data() + localHeaderOff) != 0x04034b50u) {
            outError = "Corrupt local file header for " + name;
            return false;
        }
        uint16_t lNameLen = readU16(buf.data() + localHeaderOff + 26);
        uint16_t lExtraLen = readU16(buf.data() + localHeaderOff + 28);
        size_t dataStart = static_cast<size_t>(localHeaderOff) + 30 + lNameLen + lExtraLen;
        if (dataStart + compSize > buf.size()) {
            outError = "Truncated payload for " + name;
            return false;
        }

        std::vector<uint8_t> extracted;
        if (method == 0) {
            extracted.assign(buf.data() + dataStart, buf.data() + dataStart + compSize);
        } else if (method == 8) {
            if (!inflateRaw(buf.data() + dataStart, compSize, extracted, uncompSize)) {
                outError = "DEFLATE decompression failed for " + name;
                return false;
            }
        } else {
            outError = "Unsupported ZIP compression method for " + name;
            return false;
        }
        files[name] = std::move(extracted);
    }

    auto itMan = files.find("manifest.json");
    if (itMan != files.end()) {
        std::string json(itMan->second.begin(), itMan->second.end());
        outPkg.manifest.version = static_cast<int>(extractJsonNumber(json, "version", 2.0));
        outPkg.manifest.key = extractJsonString(json, "key", "CUSTOM");
        outPkg.manifest.name = extractJsonString(json, "name", "Crystal Wallpaper");
        outPkg.manifest.materialProfile = extractJsonString(json, "materialProfile", "FacetedCrystal");
        outPkg.manifest.isSmoothGlass = (outPkg.manifest.materialProfile == "SmoothGlass");
        outPkg.manifest.width = static_cast<int>(extractJsonNumber(json, "width", 3840.0));
        outPkg.manifest.height = static_cast<int>(extractJsonNumber(json, "height", 2160.0));
        outPkg.manifest.contactY = std::clamp(extractJsonNumber(json, "contactY", 0.90), 0.70, 0.95);
        outPkg.manifest.hasFloor = extractJsonBool(json, "hasFloor", true);
    }

    if (files.count("albedo.jpg")) outPkg.albedoBytes = std::move(files["albedo.jpg"]);
    else if (files.count("albedo.png")) outPkg.albedoBytes = std::move(files["albedo.png"]);

    if (files.count("normal.png")) outPkg.normalBytes = std::move(files["normal.png"]);
    if (files.count("mask.png")) outPkg.maskBytes = std::move(files["mask.png"]);

    if (outPkg.albedoBytes.empty() || outPkg.normalBytes.empty() || outPkg.maskBytes.empty()) {
        outError = ".sfwall archive missing required albedo/normal/mask entries";
        return false;
    }
    return true;
}

bool SfwallLoader::generateAutoMapsFromRgba(const uint8_t* rgba, int w, int h, AutoCrystalMaps& outMaps) {
    if (!rgba || w < 32 || h < 32) return false;
    outMaps = AutoCrystalMaps{};
    outMaps.width = w;
    outMaps.height = h;

    const size_t total = static_cast<size_t>(w) * static_cast<size_t>(h);
    std::vector<uint8_t> lum(total, 0);
    int darkCount = 0;
    int sampled = 0;
    size_t step = std::max<size_t>(1, total / 4000);

    for (size_t i = 0; i < total; ++i) {
        size_t o = i * 4;
        int l = (rgba[o] * 30 + rgba[o + 1] * 59 + rgba[o + 2] * 11) / 100;
        lum[i] = static_cast<uint8_t>(l);
        if ((i % step) == 0) {
            if (l < 24) ++darkCount;
            ++sampled;
        }
    }
    if (sampled == 0 || (darkCount * 100 / sampled) < 35) {
        return false; // Bright full-frame photo (not a dark-void crystal wallpaper)
    }

    // Detect floor contact line & open floor space
    int botRows = std::max(4, h / 40);
    int botBright = 0;
    for (int y = h - botRows; y < h; ++y) {
        size_t row = static_cast<size_t>(y) * w;
        for (int x = 0; x < w; ++x) if (lum[row + x] > 26) ++botBright;
    }
    outMaps.hasFloor = (static_cast<double>(botBright) / static_cast<double>(botRows * w)) < 0.60;
    outMaps.contactY = 0.90;
    if (outMaps.hasFloor) {
        for (int y = h - 4; y >= h / 2; --y) {
            size_t row = static_cast<size_t>(y) * w;
            int strong = 0;
            for (int x = 0; x < w; ++x) if (lum[row + x] > 110) ++strong;
            if (strong >= std::max(6, w / 140)) {
                outMaps.contactY = std::clamp(static_cast<double>(y) / static_cast<double>(h), 0.72, 0.935);
                break;
            }
        }
    }

    std::vector<float> macro = fastBoxBlur(lum, w, h, 14);
    std::vector<float> mid = fastBoxBlur(lum, w, h, 3);

    outMaps.normalRgba.assign(total * 4, 0);
    outMaps.maskRgba.assign(total * 4, 0);

    int64_t edgeSum = 0;
    int64_t fgCount = 0;

    for (int y = 0; y < h; ++y) {
        size_t row = static_cast<size_t>(y) * w;
        for (int x = 0; x < w; ++x) {
            size_t idx = row + x;
            size_t o = idx * 4;
            int l = lum[idx];

            // Default facing-camera normal
            outMaps.normalRgba[o] = 128;
            outMaps.normalRgba[o + 1] = 128;
            outMaps.normalRgba[o + 2] = 255;
            outMaps.normalRgba[o + 3] = 255;

            if (l < 16 || x == 0 || x == w - 1 || y == 0 || y == h - 1) continue;

            ++fgCount;
            double aF = (l >= 42) ? 1.0 : std::pow((l - 16.0) / 26.0, 1.25);
            uint8_t a = static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(aF * 255.0)), 0, 255));
            uint8_t sp = (l > 185)
                ? static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(std::pow((l - 185.0) / 70.0, 1.15) * 255.0)), 0, 255))
                : 0;

            float gxMic = (static_cast<float>(lum[idx + 1]) - static_cast<float>(lum[idx - 1])) * 0.5f;
            float gyMic = (static_cast<float>(lum[idx + w]) - static_cast<float>(lum[idx - w])) * 0.5f;
            float gxMid = (mid[idx + 1] - mid[idx - 1]) * 0.5f;
            float gyMid = (mid[idx + w] - mid[idx - w]) * 0.5f;
            float gxMac = (macro[idx + 1] - macro[idx - 1]) * 0.5f;
            float gyMac = (macro[idx + w] - macro[idx - w]) * 0.5f;

            float em = std::sqrt(gxMic * gxMic + gyMic * gyMic) * 3.2f + std::sqrt(gxMid * gxMid + gyMid * gyMid) * 2.0f;
            uint8_t ev = static_cast<uint8_t>(std::clamp(static_cast<int>(em), 0, 255));
            edgeSum += ev;

            float vx = -(gxMac * 0.14f + gxMid * 0.055f + gxMic * 0.028f);
            float vy = -(gyMac * 0.14f + gyMid * 0.055f + gyMic * 0.028f);
            float vz = 0.58f;
            float len = std::sqrt(vx * vx + vy * vy + vz * vz) + 1e-5f;
            vx /= len; vy /= len; vz /= len;

            outMaps.normalRgba[o]     = static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(128.0f + vx * 127.0f)), 0, 255));
            outMaps.normalRgba[o + 1] = static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(128.0f + vy * 127.0f)), 0, 255));
            outMaps.normalRgba[o + 2] = static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(128.0f + vz * 127.0f)), 0, 255));
            outMaps.normalRgba[o + 3] = 255;

            outMaps.maskRgba[o]     = static_cast<uint8_t>(l);
            outMaps.maskRgba[o + 1] = ev;
            outMaps.maskRgba[o + 2] = sp;
            outMaps.maskRgba[o + 3] = a;
        }
    }

    double avgEdge = (fgCount > 0) ? (static_cast<double>(edgeSum) / static_cast<double>(fgCount)) : 40.0;
    outMaps.isSmoothGlass = (avgEdge < 42.0);
    return true;
}

} // namespace syncframe::core
