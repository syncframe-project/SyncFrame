#pragma once
#include <QString>
#include <QVariantList>
#include <string>
#include <vector>

namespace syncframe::dex {

struct WidgetPluginItem { std::string label; std::string url; };
struct WidgetPluginDef {
    std::string id; std::string title; std::string subtitle; std::string icon;
    int width = 260; std::vector<WidgetPluginItem> items;
};

class WidgetPluginService {
public:
    static std::vector<WidgetPluginDef> loadFromDirectories(const std::vector<std::string>& dirs);
    static bool parsePluginJson(const std::string& jsonUtf8, WidgetPluginDef& outDef);
    static QVariantList toVariantList(const std::vector<WidgetPluginDef>& defs);
};

} // namespace syncframe::dex
