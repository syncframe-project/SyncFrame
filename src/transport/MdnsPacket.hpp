#pragma once
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace syncframe::transport {
struct DiscoveredService { std::string instanceName, serviceType, hostName, ipv4; uint16_t port = 0; std::string txtSummary; };
class MdnsPacket {
public:
    static std::vector<uint8_t> buildPtrQuery(const std::vector<std::string>& serviceTypes);
    static std::vector<DiscoveredService> parseResponse(const uint8_t* data, size_t len, const std::string& senderIpv4 = "");
};
} // namespace syncframe::transport
