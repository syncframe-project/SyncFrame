#pragma once

#include <QByteArray>
#include <QList>
#include <QString>
#include <cstdint>
#include <functional>

namespace syncframe::sync {

struct VirtualDragItem {
    QString relativeName;
    QString remotePath;
    int64_t sizeBytes = 0;
};

class Win32VirtualDrag {
public:
    static bool performVirtualDragOut(
        const QList<VirtualDragItem>& items,
        const std::function<bool(const QString& remotePath, QByteArray& outBytes)>& fetchFileBytes);
};

} // namespace syncframe::sync
