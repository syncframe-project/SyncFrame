#pragma once
#include <string>
namespace syncframe::security {
class PrivacyMasker {
public:
    static std::string redact(const std::string& input);
};
} // namespace syncframe::security
