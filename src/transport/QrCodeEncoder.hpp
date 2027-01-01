#pragma once
#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::transport {
struct QrMatrix {
    int size = 0;
    std::vector<uint8_t> modules;
    bool get(int x, int y) const { return (x>=0 && y>=0 && x<size && y<size) && modules[static_cast<size_t>(y)*size + x] != 0; }
};
class QrCodeEncoder {
public:
    static QrMatrix encodeText(const std::string& text);
};
} // namespace syncframe::transport
