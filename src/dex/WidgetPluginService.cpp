#include "WidgetPluginService.hpp"
#include <QDir>
#include <QFile>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QVariantMap>
#include <algorithm>
#include <set>

namespace syncframe::dex {

bool WidgetPluginService::parsePluginJson(const std::string& jsonUtf8, WidgetPluginDef& outDef) {
    QJsonParseError pe{};
    QJsonDocument doc = QJsonDocument::fromJson(QByteArray::fromStdString(jsonUtf8), &pe);
    if (pe.error != QJsonParseError::NoError || !doc.isObject()) return false;
    QJsonObject o = doc.object();
    QString id = o.value(QStringLiteral("id")).toString().trimmed();
    QString title = o.value(QStringLiteral("title")).toString().trimmed();
    if (id.isEmpty() || title.isEmpty()) return false;
    outDef.id = id.toStdString(); outDef.title = title.toStdString();
    outDef.subtitle = o.value(QStringLiteral("subtitle")).toString().toStdString();
    outDef.icon = o.value(QStringLiteral("icon")).toString(QStringLiteral("widgets")).toStdString();
    outDef.width = std::clamp(o.value(QStringLiteral("width")).toInt(260), 200, 420);
    outDef.items.clear();
    for (const QJsonValue& v : o.value(QStringLiteral("items")).toArray()) {
        QJsonObject io = v.toObject();
        QString lbl = io.value(QStringLiteral("label")).toString().trimmed();
        QString url = io.value(QStringLiteral("url")).toString().trimmed();
        if (!lbl.isEmpty() && !url.isEmpty()) outDef.items.push_back(WidgetPluginItem{lbl.toStdString(), url.toStdString()});
    }
    return true;
}

std::vector<WidgetPluginDef> WidgetPluginService::loadFromDirectories(const std::vector<std::string>& dirs) {
    std::vector<WidgetPluginDef> out; std::set<std::string> seenIds;
    for (const auto& d : dirs) {
        QDir dir(QString::fromStdString(d));
        if (!dir.exists()) continue;
        for (const QString& fn : dir.entryList(QStringList{QStringLiteral("*.json")}, QDir::Files, QDir::Name)) {
            QFile f(dir.filePath(fn));
            if (!f.open(QIODevice::ReadOnly)) continue;
            WidgetPluginDef def;
            if (parsePluginJson(f.readAll().toStdString(), def) && seenIds.insert(def.id).second) out.push_back(std::move(def));
        }
    }
    return out;
}

QVariantList WidgetPluginService::toVariantList(const std::vector<WidgetPluginDef>& defs) {
    QVariantList out;
    for (const auto& d : defs) {
        QVariantMap m;
        m.insert(QStringLiteral("id"), QStringLiteral("plugin:") + QString::fromStdString(d.id));
        m.insert(QStringLiteral("pluginId"), QString::fromStdString(d.id));
        m.insert(QStringLiteral("title"), QString::fromStdString(d.title));
        m.insert(QStringLiteral("subtitle"), QString::fromStdString(d.subtitle));
        m.insert(QStringLiteral("width"), d.width);
        m.insert(QStringLiteral("kind"), QStringLiteral("plugin"));
        QVariantList items;
        for (const auto& it : d.items) {
            QVariantMap im; im.insert(QStringLiteral("label"), QString::fromStdString(it.label));
            im.insert(QStringLiteral("url"), QString::fromStdString(it.url)); items.append(im);
        }
        m.insert(QStringLiteral("items"), items); out.append(m);
    }
    return out;
}

} // namespace syncframe::dex
