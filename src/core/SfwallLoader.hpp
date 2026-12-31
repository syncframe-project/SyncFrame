#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::core {

struct SfwallManifest {
    int version = 2;
    std::string key;
    std::string name;
    std::string materialProfile = "FacetedCrystal";
    bool isSmoothGlass = false;
    int width = 3840;
    int height = 2160;
    double contactY = 0.90;
    bool hasFloor = true;
};

struct SfwallPackage {
    SfwallManifest manifest;
    std::vector<uint8_t> albedoBytes;
    std::vector<uint8_t> normalBytes;
    std::vector<uint8_t> maskBytes;
};

struct AutoCrystalMaps {
    int width = 0;
    int height = 0;
    bool isSmoothGlass = false;
    double contactY = 0.90;
    bool hasFloor = true;
    std::vector<uint8_t> normalRgba; // RGBA8888 (Nx, Ny, Nz, 255)
    std::vector<uint8_t> maskRgba;   // RGBA8888 (R=lum, G=edge, B=spec, A=silhouette)
};

class SfwallLoader {
public:
    // Reads a .sfwall ZIP package completely dependency-free (Stored + RFC1951 Deflate)
    static bool loadFromFile(const std::string& filePath, SfwallPackage& outPkg, std::string& outError);

    // Pure RFC 1951 raw DEFLATE decompressor (used by ZIP reader & unit-tested directly)
    static bool inflateRaw(const uint8_t* src, size_t srcLen, std::vector<uint8_t>& dst, size_t expectedSize = 0);

    // Generates 3D multi-scale Normal Map + 4-channel Optical Mask + Floor Contact from any custom RGBA8888 image
    static bool generateAutoMapsFromRgba(const uint8_t* rgba, int width, int height, AutoCrystalMaps& outMaps);
};

} // namespace syncframe::core
