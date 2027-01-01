#include "DexController.hpp"
#include "../transport/CompanionClient.hpp"

#include <QDate>
#include <QDateTime>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QCoreApplication>
#include <QDesktopServices>
#include <QImage>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QUrl>
#include <QVariantMap>
#include <algorithm>
#include <thread>

namespace syncframe::dex {

DexController::DexController(syncframe::transport::ConnectivityController* netCtrl,
                             syncframe::video::MirrorController* mirrorCtrl,
                             syncframe::core::AppState* appState,
                             syncframe::core::WallpaperImageProvider* imgProv,
                             const QString& dataDir,
                             QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_mirrorCtrl(mirrorCtrl), m_appState(appState), m_imgProv(imgProv),
      m_dataDir(dataDir),
      m_iconCacheDir(QDir(dataDir).filePath(QStringLiteral("app_icons"))),
      m_layoutPath(QDir(dataDir).filePath(QStringLiteral("dex_layout.json"))) {

    QDir().mkpath(m_iconCacheDir);

    // Built-in Organized Lumina Widget Catalog
    auto addCat = [this](const QString& id, const QString& fa, const QString& en, const QString& descFa, const QString& descEn, const QString& icon) {
        QVariantMap m;
        m.insert(QStringLiteral("id"), id);
        m.insert(QStringLiteral("titleFa"), fa);
        m.insert(QStringLiteral("titleEn"), en);
        m.insert(QStringLiteral("descFa"), descFa);
        m.insert(QStringLiteral("descEn"), descEn);
        m.insert(QStringLiteral("icon"), icon);
        m.insert(QStringLiteral("kind"), QStringLiteral("lumina"));
        m_luminaCatalog.append(m);
    };
    addCat(QStringLiteral("neon_clock"), QStringLiteral("ساعت نئونی SyncFrame"), QStringLiteral("Neon Digital Clock"),
           QStringLiteral("ساعت دیجیتال نئونی با فونت برداری اختصاصی و سینک کامل رنگ"), QStringLiteral("Custom vector neon clock synced with Monet palette"), QStringLiteral("clock"));
    addCat(QStringLiteral("jalali_cal"), QStringLiteral("تقویم دوگانه شمسی/میلادی"), QStringLiteral("Jalali & Gregorian Calendar"),
           QStringLiteral("نمایش تاریخ دقیق شمسی، روز هفته و تقویم ماهانه"), QStringLiteral("Full Solar Hijri & Gregorian live calendar"), QStringLiteral("calendar"));
    addCat(QStringLiteral("telemetry"), QStringLiteral("باتری و سلامت دستگاه"), QStringLiteral("Device Telemetry"),
           QStringLiteral("نمایش زنده باتری و دمای گوشی + مصرف رم و FPS"), QStringLiteral("Live phone battery/thermal + PC RAM/FPS"), QStringLiteral("battery"));
    addCat(QStringLiteral("media_mini"), QStringLiteral("موزیک‌پلیر دسکتاپ"), QStringLiteral("Desktop Media Player"),
           QStringLiteral("کنترل سریع موزیک گوشی مستقیم از روی دسکتاپ DeX"), QStringLiteral("Control active phone music right on DeX"), QStringLiteral("audio"));
    addCat(QStringLiteral("pomo_widget"), QStringLiteral("تایمر تمرکز پومودورو"), QStringLiteral("Focus Pomodoro Timer"),
           QStringLiteral("تایمر تمرکز ۲۵ دقیقه‌ای با کنترل مستقیم روی دسکتاپ"), QStringLiteral("25-min Focus Pomodoro desktop timer"), QStringLiteral("clock"));
    addCat(QStringLiteral("quick_toggles"), QStringLiteral("کنترل سریع گوشی"), QStringLiteral("Phone Quick Toggles"),
           QStringLiteral("Wi-Fi، حالت سکوت، خاموش صفحه و کلیپ‌بورد"), QStringLiteral("Wi-Fi, DND, Screen Off & Clipboard strip"), QStringLiteral("quick"));
    addCat(QStringLiteral("clip_card"), QStringLiteral("تاریخچه کلیپ‌بورد دوطرفه"), QStringLiteral("Clipboard History"),
           QStringLiteral("مشاهده و ارسال/دریافت فوری کلیپ‌بورد"), QStringLiteral("Live PC/Phone clipboard card"), QStringLiteral("clipPull"));
    addCat(QStringLiteral("daily_quote"), QStringLiteral("جمله الهام‌بخش روز"), QStringLiteral("Daily Focus Quote"),
           QStringLiteral("نقل‌قول روزانه از حافظ و بزرگان"), QStringLiteral("Daily Persian poetry & focus quote"), QStringLiteral("wallpaper"));
    addCat(QStringLiteral("quick_note"), QStringLiteral("یادداشت سریع"), QStringLiteral("Quick Sticky Note"),
           QStringLiteral("یادداشت شیشه‌ای ماندگار روی دسکتاپ"), QStringLiteral("Persistent frosted sticky note on desktop"), QStringLiteral("note"));

    refreshPluginWidgets();
    loadDexLayout();
    if (m_activeWidgets.isEmpty()) initDefaultWidgets();

    updateClockAndCalendar();
    m_clockTimer.setInterval(1000);
    connect(&m_clockTimer, &QTimer::timeout, this, &DexController::updateClockAndCalendar);
    m_clockTimer.start();
    m_liveWidgetTimer.setInterval(8000);
    connect(&m_liveWidgetTimer, &QTimer::timeout, this, &DexController::pollActivePhoneWidgetFrames);
}

void DexController::initDefaultWidgets() {
    m_activeWidgets.clear();
    auto place = [this](const QString& id, const QString& title, const QString& kind, double nx, double ny) {
        QVariantMap m;
        m.insert(QStringLiteral("id"), id);
        m.insert(QStringLiteral("title"), title);
        m.insert(QStringLiteral("kind"), kind);
        m.insert(QStringLiteral("nx"), nx);
        m.insert(QStringLiteral("ny"), ny);
        m.insert(QStringLiteral("sizeTier"), 1);
        m_activeWidgets.append(m);
    };
    // Default clean, non-overlapping showcase layout (leaving center 4K crystal clear!)
    place(QStringLiteral("neon_clock"), QStringLiteral("Neon Clock"), QStringLiteral("lumina"), 0.72, 0.05);
    place(QStringLiteral("telemetry"),  QStringLiteral("Telemetry"),  QStringLiteral("lumina"), 0.72, 0.31);
    place(QStringLiteral("media_mini"), QStringLiteral("Media"),      QStringLiteral("lumina"), 0.72, 0.50);
}

void DexController::loadDexLayout() {
    QFile f(m_layoutPath);
    if (!f.open(QIODevice::ReadOnly)) return;
    QJsonObject root = QJsonDocument::fromJson(f.readAll()).object();
    if (root.isEmpty()) return;

    m_pinnedPkgs.clear();
    for (const QJsonValue& v : root.value(QStringLiteral("pinnedApps")).toArray()) {
        QString p = v.toString().trimmed();
        if (!p.isEmpty()) m_pinnedPkgs.append(p);
    }

    m_activeWidgets.clear();
    for (const QJsonValue& v : root.value(QStringLiteral("widgets")).toArray()) {
        QJsonObject o = v.toObject();
        QVariantMap m;
        m.insert(QStringLiteral("id"), o.value(QStringLiteral("id")).toString());
        m.insert(QStringLiteral("title"), o.value(QStringLiteral("title")).toString());
        m.insert(QStringLiteral("kind"), o.value(QStringLiteral("kind")).toString(QStringLiteral("lumina")));
        m.insert(QStringLiteral("nx"), o.value(QStringLiteral("nx")).toDouble(0.72));
        m.insert(QStringLiteral("ny"), o.value(QStringLiteral("ny")).toDouble(0.06));
        m.insert(QStringLiteral("sizeTier"), o.value(QStringLiteral("sizeTier")).toInt(1));
        m.insert(QStringLiteral("previewKey"), o.value(QStringLiteral("previewKey")).toString());
        if (!m.value(QStringLiteral("id")).toString().isEmpty()) m_activeWidgets.append(m);
    }

    QString note = root.value(QStringLiteral("quickNote")).toString();
    if (!note.isEmpty()) m_quickNote = note;
}

void DexController::saveDexLayout() {
    QJsonObject root;
    QJsonArray pinArr;
    for (const QString& p : m_pinnedPkgs) pinArr.append(p);
    root.insert(QStringLiteral("pinnedApps"), pinArr);

    QJsonArray wArr;
    for (const QVariant& v : m_activeWidgets) {
        auto m = v.toMap();
        QJsonObject o;
        o.insert(QStringLiteral("id"), m.value(QStringLiteral("id")).toString());
        o.insert(QStringLiteral("title"), m.value(QStringLiteral("title")).toString());
        o.insert(QStringLiteral("kind"), m.value(QStringLiteral("kind")).toString());
        o.insert(QStringLiteral("nx"), m.value(QStringLiteral("nx")).toDouble());
        o.insert(QStringLiteral("ny"), m.value(QStringLiteral("ny")).toDouble());
        o.insert(QStringLiteral("sizeTier"), m.value(QStringLiteral("sizeTier"), 1).toInt());
        o.insert(QStringLiteral("previewKey"), m.value(QStringLiteral("previewKey")).toString());
        wArr.append(o);
    }
    root.insert(QStringLiteral("widgets"), wArr);
    root.insert(QStringLiteral("quickNote"), m_quickNote);

    QFile f(m_layoutPath);
    if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        f.write(QJsonDocument(root).toJson(QJsonDocument::Indented));
    }
}

void DexController::updateClockAndCalendar() {
    QDateTime now = QDateTime::currentDateTime();
    QTime t = now.time();
    QDate d = now.date();

    m_hours   = QStringLiteral("%1").arg(t.hour(), 2, 10, QChar('0'));
    m_minutes = QStringLiteral("%1").arg(t.minute(), 2, 10, QChar('0'));
    m_seconds = QStringLiteral("%1").arg(t.second(), 2, 10, QChar('0'));
    m_secProg = static_cast<double>(t.second()) / 60.0;

    if (m_lastCalDay != d.day()) {
        m_lastCalDay = d.day();
        JalaliDate j = JalaliCalendar::fromGregorian(d.year(), d.month(), d.day());
        QString jNum = QStringLiteral("%1/%2/%3").arg(j.year).arg(j.month, 2, 10, QChar('0')).arg(j.day, 2, 10, QChar('0'));
        m_jalaliShort = QString::fromStdString(JalaliCalendar::toPersianDigits(jNum.toStdString()));
        m_jalaliFull  = QString::fromStdString(JalaliCalendar::formatFullFa(d.year(), d.month(), d.day(), d.dayOfWeek()));
        m_gregDate    = d.toString(QStringLiteral("ddd, MMM d yyyy"));
        m_jalaliHeader = QString::fromStdString(JalaliCalendar::monthNameFa(j.month) + " " + JalaliCalendar::toPersianDigits(std::to_string(j.year)));

        // Build current Jalali month 7-column calendar cells (Sat..Fri)
        m_jalaliDays.clear();
        QDate firstOfMonth = d.addDays(-(j.day - 1));
        // Convert Qt dayOfWeek (Mon=1..Sun=7) -> Persian week index (Sat=0, Sun=1, Mon=2..Fri=6)
        int startCol = (firstOfMonth.dayOfWeek() + 1) % 7;
        for (int i = 0; i < startCol; ++i) {
            QVariantMap blank;
            blank.insert(QStringLiteral("label"), QString());
            blank.insert(QStringLiteral("isToday"), false);
            m_jalaliDays.append(blank);
        }
        int totalDays = JalaliCalendar::daysInJalaliMonth(j.year, j.month);
        for (int day = 1; day <= totalDays; ++day) {
            QVariantMap cell;
            cell.insert(QStringLiteral("label"), QString::fromStdString(JalaliCalendar::toPersianDigits(std::to_string(day))));
            cell.insert(QStringLiteral("isToday"), day == j.day);
            m_jalaliDays.append(cell);
        }
    }
    if (m_pomoRunning && m_pomoRemainSec > 0) {
        --m_pomoRemainSec;
        if (m_pomoRemainSec == 0) { m_pomoRunning = false; emit toastRequested(QStringLiteral("Focus Pomodoro Complete!")); }
        emit pomodoroChanged();
    }
    emit clockChanged();
}

void DexController::enterDexSession() {
    if (m_netCtrl && m_netCtrl->isConnected() && m_netCtrl->daemonRunning()) {
        m_netCtrl->sendDaemonCommandDirect(QStringLiteral("STAY_AWAKE_ON"));
    }
    if (m_allApps.isEmpty()) refreshInstalledApps();
    if (m_phoneWidgets.isEmpty()) refreshPhoneWidgets();
    for (const QVariant& v : m_activeWidgets) {
        auto m = v.toMap();
        QString wid = m.value(QStringLiteral("id")).toString();
        if (wid.startsWith(QStringLiteral("phone:"))) bindPhoneWidgetAsync(wid, m.value(QStringLiteral("sizeTier"), 1).toInt());
    }
    int sec = m_appState ? m_appState->widgetRefreshSec() : 10;
    m_liveWidgetTimer.setInterval(std::clamp(sec, 3, 60) * 1000);
    m_liveWidgetTimer.start();
}

void DexController::leaveDexSession() {
    m_liveWidgetTimer.stop();
    if (m_mirrorCtrl) m_mirrorCtrl->stopAllDexSlots();
    if (!m_runningWindows.isEmpty()) {
        if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("DEX_DISPLAY_CLEAR"));
        if (m_mirrorCtrl && m_mirrorCtrl->isStreaming() && m_mirrorCtrl->activeTargetChannel() == QStringLiteral("dex_app")) {
            m_mirrorCtrl->stopMirror(true);
        }
        m_runningWindows.clear();
        m_activeWinPkg.clear();
        emit windowsChanged();
    }
    saveDexLayout();
}

void DexController::setAppSearchQuery(const QString& q) {
    if (m_appSearch == q) return;
    m_appSearch = q;
    emit appsChanged();
}

QVariantList DexController::filteredApps() const {
    QString needle = m_appSearch.trimmed();
    if (needle.isEmpty()) return m_allApps;
    QVariantList out;
    for (const QVariant& v : m_allApps) {
        auto m = v.toMap();
        if (m.value(QStringLiteral("label")).toString().contains(needle, Qt::CaseInsensitive) ||
            m.value(QStringLiteral("pkg")).toString().contains(needle, Qt::CaseInsensitive)) {
            out.append(v);
        }
    }
    return out;
}

QVariantList DexController::pinnedApps() const {
    QVariantList out;
    for (const QString& pkg : m_pinnedPkgs) {
        bool found = false;
        for (const QVariant& v : m_allApps) {
            if (v.toMap().value(QStringLiteral("pkg")).toString() == pkg) {
                out.append(v);
                found = true;
                break;
            }
        }
        if (!found) {
            QString cached = QDir(m_iconCacheDir).filePath(pkg + QStringLiteral(".png"));
            QVariantMap m;
            m.insert(QStringLiteral("pkg"), pkg);
            m.insert(QStringLiteral("label"), pkg.section('.', -1));
            m.insert(QStringLiteral("iconUrl"), QFileInfo::exists(cached) ? QUrl::fromLocalFile(cached).toString() : QString());
            out.append(m);
        }
    }
    return out;
}

void DexController::refreshInstalledApps() {
    if (m_netCtrl && m_netCtrl->isConnected() && !m_netCtrl->companionOnline()) m_netCtrl->wakeCompanionService();
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    if (m_loadingApps) return;
    m_loadingApps = true;
    emit appsChanged();

    std::thread([this, ip]() {
        QJsonObject obj; QString err;
        QVariantList apps;
        QStringList needIcons;

        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_APPS"), obj, err, 4000)) {
            for (const QJsonValue& v : obj.value(QStringLiteral("apps")).toArray()) {
                QJsonObject a = v.toObject();
                QString pkg = a.value(QStringLiteral("pkg")).toString();
                QString lbl = a.value(QStringLiteral("label")).toString();
                if (pkg.isEmpty()) continue;
                QString iconFile = QDir(m_iconCacheDir).filePath(pkg + QStringLiteral(".png"));
                bool hasIcon = QFileInfo::exists(iconFile) && QFileInfo(iconFile).size() > 64;
                if (!hasIcon) needIcons.append(pkg);

                QVariantMap m;
                m.insert(QStringLiteral("pkg"), pkg);
                m.insert(QStringLiteral("label"), lbl.isEmpty() ? pkg : lbl);
                m.insert(QStringLiteral("iconUrl"), hasIcon ? QUrl::fromLocalFile(iconFile).toString() : QString());
                apps.append(m);
            }
        }

        QMetaObject::invokeMethod(this, [this, ip, apps, needIcons]() {
            m_loadingApps = false;
            if (!apps.isEmpty()) m_allApps = apps;
            emit appsChanged();
            if (!needIcons.isEmpty()) fetchMissingAppIconsAsync(ip, needIcons);
        }, Qt::QueuedConnection);
    }).detach();
}

void DexController::fetchMissingAppIconsAsync(const QString& ip, const QStringList& pkgs) {
    std::thread([this, ip, pkgs]() {
        int batchCount = 0;
        for (const QString& pkg : pkgs) {
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("APP_ICON ") + pkg, obj, err, 1500)) {
                QByteArray png = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
                if (png.size() > 64) {
                    QString iconFile = QDir(m_iconCacheDir).filePath(pkg + QStringLiteral(".png"));
                    QFile f(iconFile);
                    if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                        f.write(png);
                        f.close();
                        QString urlStr = QUrl::fromLocalFile(iconFile).toString();
                        ++batchCount;
                        QMetaObject::invokeMethod(this, [this, pkg, urlStr]() {
                            for (int i = 0; i < m_allApps.size(); ++i) {
                                auto m = m_allApps[i].toMap();
                                if (m.value(QStringLiteral("pkg")).toString() == pkg) {
                                    m.insert(QStringLiteral("iconUrl"), urlStr);
                                    m_allApps[i] = m;
                                    break;
                                }
                            }
                            emit appsChanged();
                        }, Qt::QueuedConnection);
                    }
                }
            }
            if (batchCount >= 60) break; // Cap burst cleanly
        }
    }).detach();
}

void DexController::refreshPhoneWidgets() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    std::thread([this, ip]() {
        QJsonObject obj; QString err; QVariantList list; QStringList provs;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_WIDGETS"), obj, err, 3500)) {
            for (const QJsonValue& v : obj.value(QStringLiteral("widgets")).toArray()) {
                QJsonObject o = v.toObject();
                QString pkg = o.value(QStringLiteral("pkg")).toString();
                QString prov = o.value(QStringLiteral("provider")).toString();
                QString prevKey = QString::number(qHash(prov));
                provs.append(prov);
                QString iconFile = QDir(m_iconCacheDir).filePath(pkg + QStringLiteral(".png"));
                QVariantMap m;
                m.insert(QStringLiteral("id"), QStringLiteral("phone:") + prov);
                m.insert(QStringLiteral("provider"), prov);
                m.insert(QStringLiteral("previewKey"), prevKey);
                m.insert(QStringLiteral("pkg"), pkg);
                m.insert(QStringLiteral("title"), o.value(QStringLiteral("label")).toString());
                m.insert(QStringLiteral("iconUrl"), QFileInfo::exists(iconFile) ? QUrl::fromLocalFile(iconFile).toString() : QString());
                m.insert(QStringLiteral("kind"), QStringLiteral("phone"));
                list.append(m);
            }
        }
        QMetaObject::invokeMethod(this, [this, ip, list, provs]() {
            m_phoneWidgets = list; emit widgetsChanged();
            if (!provs.isEmpty()) fetchWidgetPreviewsAsync(ip, provs);
        }, Qt::QueuedConnection);
    }).detach();
}

void DexController::fetchWidgetPreviewsAsync(const QString& ip, const QStringList& providers) {
    std::thread([this, ip, providers]() {
        int count = 0;
        for (const QString& prov : providers) {
            if (count >= 40) break;
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("WIDGET_PREVIEW ") + prov, obj, err, 1400)) {
                QByteArray png = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
                QImage img;
                if (png.size() > 64 && img.loadFromData(png)) {
                    QString prevKey = QString::number(qHash(prov));
                    ++count;
                    QMetaObject::invokeMethod(this, [this, prevKey, img]() {
                        if (!m_imgProv) return;
                        m_imgProv->setWidgetPreview(prevKey, img);
                        ++m_wPrevRev; emit widgetPreviewsChanged();
                    }, Qt::QueuedConnection);
                }
            }
        }
    }).detach();
}

bool DexController::isAppPinned(const QString& pkg) const { return m_pinnedPkgs.contains(pkg); }

void DexController::togglePinApp(const QString& pkg) {
    if (pkg.isEmpty()) return;
    if (m_pinnedPkgs.contains(pkg)) {
        m_pinnedPkgs.removeAll(pkg);
        emit toastRequested(QStringLiteral("Unpinned from DeX Desktop"));
    } else {
        m_pinnedPkgs.append(pkg);
        emit toastRequested(QStringLiteral("Pinned to DeX Desktop"));
    }
    saveDexLayout();
    emit appsChanged();
}

void DexController::launchAndroidApp(const QString& pkg, const QString& label, const QString& iconUrl) {
    if (!m_netCtrl || !m_netCtrl->isConnected() || !m_netCtrl->daemonRunning()) {
        emit toastRequested(QStringLiteral("Connect phone & start Daemon first to launch apps in DeX"));
        return;
    }

    // Add or focus running window entry in DeX Dynamic Bar
    bool found = false;
    for (int i = 0; i < m_runningWindows.size(); ++i) {
        auto m = m_runningWindows[i].toMap();
        if (m.value(QStringLiteral("pkg")).toString() == pkg) {
            m.insert(QStringLiteral("minimized"), false);
            m_runningWindows[i] = m;
            found = true;
            break;
        }
    }
    int assignedSlot = 0;
    if (found) {
        for (const QVariant& v : m_runningWindows) {
            auto m = v.toMap();
            if (m.value(QStringLiteral("pkg")).toString() == pkg) { assignedSlot = m.value(QStringLiteral("slot"), 0).toInt(); break; }
        }
    } else {
        bool used[3] = {false, false, false};
        for (const QVariant& v : m_runningWindows) {
            int s = v.toMap().value(QStringLiteral("slot"), 0).toInt();
            if (s >= 0 && s < 3) used[s] = true;
        }
        for (int s = 0; s < 3; ++s) { if (!used[s]) { assignedSlot = s; break; } }
        QVariantMap w;
        w.insert(QStringLiteral("pkg"), pkg);
        w.insert(QStringLiteral("label"), label.isEmpty() ? pkg : label);
        w.insert(QStringLiteral("iconUrl"), iconUrl);
        w.insert(QStringLiteral("slot"), assignedSlot);
        w.insert(QStringLiteral("channelId"), QStringLiteral("dex_app_%1").arg(assignedSlot));
        w.insert(QStringLiteral("minimized"), false);
        m_runningWindows.append(w);
    }
    m_activeWinPkg = pkg;
    emit windowsChanged();
    if (m_mirrorCtrl) m_mirrorCtrl->startDexSlot(assignedSlot);
    m_netCtrl->sendDaemonCommandDirect(QStringLiteral("LAUNCH_APP %1 %2").arg(pkg).arg(assignedSlot));
}

void DexController::focusDexWindow(const QString& pkg) {
    for (int i = 0; i < m_runningWindows.size(); ++i) {
        auto m = m_runningWindows[i].toMap();
        if (m.value(QStringLiteral("pkg")).toString() == pkg) {
            bool wasMin = m.value(QStringLiteral("minimized")).toBool();
            if (!wasMin && m_activeWinPkg == pkg) return; // Already focused — do NOT relaunch!
            m.insert(QStringLiteral("minimized"), false);
            m_runningWindows[i] = m;
            m_activeWinPkg = pkg;
            if (wasMin && m_netCtrl && m_netCtrl->daemonRunning()) {
                int slot = m.value(QStringLiteral("slot"), 0).toInt();
                m_netCtrl->sendDaemonCommandDirect(QStringLiteral("LAUNCH_APP %1 %2").arg(pkg).arg(slot));
            }
            emit windowsChanged();
            return;
        }
    }
}

void DexController::toggleMinimizeDexWindow(const QString& pkg) {
    for (int i = 0; i < m_runningWindows.size(); ++i) {
        auto m = m_runningWindows[i].toMap();
        if (m.value(QStringLiteral("pkg")).toString() == pkg) {
            bool minNow = !m.value(QStringLiteral("minimized")).toBool();
            m.insert(QStringLiteral("minimized"), minNow);
            m_runningWindows[i] = m;
            if (!minNow) m_activeWinPkg = pkg;
            else if (m_activeWinPkg == pkg) m_activeWinPkg.clear();
            emit windowsChanged();
            return;
        }
    }
}

void DexController::minimizeDexWindow(const QString& pkg) {
    for (int i = 0; i < m_runningWindows.size(); ++i) {
        auto m = m_runningWindows[i].toMap();
        if (m.value(QStringLiteral("pkg")).toString() == pkg) {
            m.insert(QStringLiteral("minimized"), true);
            m_runningWindows[i] = m;
            if (m_activeWinPkg == pkg) m_activeWinPkg.clear();
            emit windowsChanged();
            return;
        }
    }
}

void DexController::closeDexWindow(const QString& pkg) {
    int closedSlot = -1;
    if (m_netCtrl && m_netCtrl->daemonRunning() && !pkg.isEmpty()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("STOP_APP ") + pkg);
    for (int i = 0; i < m_runningWindows.size(); ++i) {
        auto m = m_runningWindows[i].toMap();
        if (m.value(QStringLiteral("pkg")).toString() == pkg) {
            closedSlot = m.value(QStringLiteral("slot"), 0).toInt();
            m_runningWindows.removeAt(i);
            break;
        }
    }
    if (closedSlot >= 0) {
        if (m_mirrorCtrl) m_mirrorCtrl->stopDexSlot(closedSlot);
        if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("DEX_DISPLAY_CLEAR %1").arg(closedSlot));
    }
    if (m_activeWinPkg == pkg) {
        m_activeWinPkg = m_runningWindows.isEmpty() ? QString() : m_runningWindows.last().toMap().value(QStringLiteral("pkg")).toString();
    }
    if (m_runningWindows.isEmpty()) {
        if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("DEX_DISPLAY_CLEAR"));
        if (m_mirrorCtrl && m_mirrorCtrl->isStreaming() && m_mirrorCtrl->activeTargetChannel() == QStringLiteral("dex_app")) {
            m_mirrorCtrl->stopMirror(false);
        }
    }
    emit windowsChanged();
}

void DexController::setWidgetSearchQuery(const QString& q) {
    if (m_widgetSearch == q) return;
    m_widgetSearch = q;
    emit widgetsChanged();
}

QVariantList DexController::filteredLuminaWidgets() const {
    QString n = m_widgetSearch.trimmed();
    if (n.isEmpty()) return m_luminaCatalog;
    QVariantList out;
    for (const QVariant& v : m_luminaCatalog) {
        auto m = v.toMap();
        if (m.value(QStringLiteral("titleFa")).toString().contains(n, Qt::CaseInsensitive) ||
            m.value(QStringLiteral("titleEn")).toString().contains(n, Qt::CaseInsensitive)) {
            out.append(v);
        }
    }
    return out;
}

QVariantList DexController::filteredPhoneWidgets() const {
    QString n = m_widgetSearch.trimmed();
    if (n.isEmpty()) return m_phoneWidgets;
    QVariantList out;
    for (const QVariant& v : m_phoneWidgets) {
        auto m = v.toMap();
        if (m.value(QStringLiteral("title")).toString().contains(n, Qt::CaseInsensitive) ||
            m.value(QStringLiteral("pkg")).toString().contains(n, Qt::CaseInsensitive)) {
            out.append(v);
        }
    }
    return out;
}

bool DexController::isWidgetActive(const QString& widgetId) const {
    for (const QVariant& v : m_activeWidgets) {
        if (v.toMap().value(QStringLiteral("id")).toString() == widgetId) return true;
    }
    return false;
}

void DexController::toggleDesktopWidget(const QString& widgetId, const QString& title, const QString& kind) {
    if (isWidgetActive(widgetId)) {
        removeDesktopWidget(widgetId);
        return;
    }
    QVariantMap m;
    m.insert(QStringLiteral("id"), widgetId);
    m.insert(QStringLiteral("title"), title);
    m.insert(QStringLiteral("kind"), kind.isEmpty() ? QStringLiteral("lumina") : kind);
    if (widgetId.startsWith(QStringLiteral("phone:"))) { m.insert(QStringLiteral("previewKey"), QString::number(qHash(widgetId.mid(6)))); }
    if (widgetId.startsWith(QStringLiteral("plugin:"))) {
        for (const QVariant& pv : m_pluginWidgets) {
            auto pm = pv.toMap();
            if (pm.value(QStringLiteral("id")).toString() == widgetId) {
                m.insert(QStringLiteral("items"), pm.value(QStringLiteral("items")));
                m.insert(QStringLiteral("subtitle"), pm.value(QStringLiteral("subtitle")));
                break;
            }
        }
    }
    // Cascade clean non-overlapping spawn position
    double nx = 0.68 - (m_activeWidgets.size() % 2) * 0.24;
    double ny = 0.06 + (m_activeWidgets.size() % 3) * 0.24;
    m.insert(QStringLiteral("nx"), std::clamp(nx, 0.14, 0.76));
    m.insert(QStringLiteral("ny"), std::clamp(ny, 0.05, 0.68));
    m.insert(QStringLiteral("sizeTier"), 1);
    m_activeWidgets.append(m);
    saveDexLayout();
    emit widgetsChanged();
    if (widgetId.startsWith(QStringLiteral("phone:"))) bindPhoneWidgetAsync(widgetId, 1);
}

void DexController::removeDesktopWidget(const QString& widgetId) {
    for (int i = 0; i < m_activeWidgets.size(); ++i) {
        if (m_activeWidgets[i].toMap().value(QStringLiteral("id")).toString() == widgetId) {
            m_activeWidgets.removeAt(i);
            saveDexLayout();
            emit widgetsChanged();
            if (widgetId.startsWith(QStringLiteral("phone:"))) {
                QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
                int cid = static_cast<int>(qHash(widgetId.mid(6)) & 0x7FFFFFFFu);
                if (!ip.isEmpty()) {
                    std::thread([ip, cid]() {
                        QJsonObject o; QString e;
                        syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("WIDGET_UNBIND %1").arg(cid), o, e, 1200);
                    }).detach();
                }
            }
            return;
        }
    }
}

void DexController::moveDesktopWidget(const QString& widgetId, double nx, double ny) {
    for (int i = 0; i < m_activeWidgets.size(); ++i) {
        auto m = m_activeWidgets[i].toMap();
        if (m.value(QStringLiteral("id")).toString() == widgetId) {
            m.insert(QStringLiteral("nx"), std::clamp(nx, 0.02, 0.84));
            m.insert(QStringLiteral("ny"), std::clamp(ny, 0.02, 0.78));
            m_activeWidgets[i] = m;
            saveDexLayout();
            return;
        }
    }
}

void DexController::setDesktopWidgetScale(const QString& widgetId, int sizeTier) {
    int tier = std::clamp(sizeTier, 0, 2);
    for (int i = 0; i < m_activeWidgets.size(); ++i) {
        auto m = m_activeWidgets[i].toMap();
        if (m.value(QStringLiteral("id")).toString() == widgetId) {
            m.insert(QStringLiteral("sizeTier"), tier);
            m_activeWidgets[i] = m;
            saveDexLayout(); emit widgetsChanged();
            return;
        }
    }
}

void DexController::resizeDexSlotDisplay(int slot, int widthPx, int heightPx) {
    if (!m_netCtrl || !m_netCtrl->daemonRunning()) return;
    int w = std::clamp((widthPx / 16) * 16, 480, 1920);
    int h = std::clamp((heightPx / 16) * 16, 360, 1440);
    int baseDpi = m_appState ? m_appState->dexAppDpi() : 160;
    int dpi = (w >= 960) ? baseDpi : ((w >= 640) ? std::min(220, baseDpi + 24) : std::min(250, baseDpi + 48));
    m_netCtrl->sendDaemonCommandDirect(QStringLiteral("DEX_DISPLAY_RESIZE %1 %2 %3 %4").arg(slot).arg(w).arg(h).arg(dpi));
}

void DexController::refreshPluginWidgets() {
    QString appDir = QCoreApplication::applicationDirPath();
    std::vector<std::string> dirs = {
        QDir(appDir).filePath(QStringLiteral("assets/plugins/widgets")).toStdString(),
        QDir(appDir).filePath(QStringLiteral("../assets/plugins/widgets")).toStdString(),
        QDir(m_dataDir).filePath(QStringLiteral("plugins/widgets")).toStdString()
    };
    m_pluginWidgets = WidgetPluginService::toVariantList(WidgetPluginService::loadFromDirectories(dirs));
    emit widgetsChanged();
}

void DexController::openPluginUrl(const QString& url) {
    if (url.startsWith(QStringLiteral("http://")) || url.startsWith(QStringLiteral("https://"))) QDesktopServices::openUrl(QUrl(url));
}

void DexController::resizeDexAppDisplay(int widthPx, int heightPx) {
    if (!m_netCtrl || !m_netCtrl->daemonRunning()) return;
    int w = std::clamp((widthPx / 16) * 16, 480, 1920);
    int h = std::clamp((heightPx / 16) * 16, 360, 1440);
    int dpi = (w >= 960) ? 160 : ((w >= 640) ? 190 : 220);
    m_netCtrl->sendDaemonCommandDirect(QStringLiteral("DEX_DISPLAY_RESIZE %1 %2 %3").arg(w).arg(h).arg(dpi));
}

QString DexController::pomodoroText() const {
    return QStringLiteral("%1:%2").arg(m_pomoRemainSec / 60, 2, 10, QChar('0')).arg(m_pomoRemainSec % 60, 2, 10, QChar('0'));
}
void DexController::togglePomodoro() { m_pomoRunning = !m_pomoRunning; emit pomodoroChanged(); }
void DexController::resetPomodoro() { m_pomoRunning = false; m_pomoRemainSec = 25 * 60; emit pomodoroChanged(); }
void DexController::bindPhoneWidgetAsync(const QString& widgetId, int sizeTier) {
    if (!widgetId.startsWith(QStringLiteral("phone:"))) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QString prov = widgetId.mid(6);
    QString prevKey = QString::number(qHash(prov));
    int cid = static_cast<int>(qHash(prov) & 0x7FFFFFFFu);
    int wDp = (sizeTier == 0) ? 240 : ((sizeTier == 2) ? 350 : 284);
    int hDp = (sizeTier == 0) ? 148 : ((sizeTier == 2) ? 215 : 176);

    std::thread([this, ip, cid, wDp, hDp, prov, prevKey]() {
        QJsonObject obj; QString err;
        QString cmd = QStringLiteral("WIDGET_BIND %1 %2 %3 %4").arg(cid).arg(wDp).arg(hDp).arg(prov);
        if (syncframe::transport::CompanionClient::requestJson(ip, cmd, obj, err, 3500)) {
            QByteArray png = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
            QImage img;
            if (png.size() > 64 && img.loadFromData(png)) {
                QMetaObject::invokeMethod(this, [this, prevKey, img]() {
                    if (!m_imgProv) return;
                    m_imgProv->setWidgetPreview(prevKey, img);
                    ++m_wPrevRev;
                    emit widgetPreviewsChanged();
                }, Qt::QueuedConnection);
            }
        }
    }).detach();
}

void DexController::pollActivePhoneWidgetFrames() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QList<QPair<int, QString>> targets;
    for (const QVariant& v : m_activeWidgets) {
        QString wid = v.toMap().value(QStringLiteral("id")).toString();
        if (wid.startsWith(QStringLiteral("phone:"))) {
            QString prov = wid.mid(6);
            targets.append({static_cast<int>(qHash(prov) & 0x7FFFFFFFu), QString::number(qHash(prov))});
        }
    }
    if (targets.isEmpty()) return;
    std::thread([this, ip, targets]() {
        for (const auto& pr : targets) {
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("WIDGET_FRAME %1").arg(pr.first), obj, err, 2000)) {
                QByteArray png = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
                QImage img;
                if (png.size() > 64 && img.loadFromData(png)) {
                    QString prevKey = pr.second;
                    QMetaObject::invokeMethod(this, [this, prevKey, img]() {
                        if (!m_imgProv) return;
                        m_imgProv->setWidgetPreview(prevKey, img);
                        ++m_wPrevRev;
                        emit widgetPreviewsChanged();
                    }, Qt::QueuedConnection);
                }
            }
        }
    }).detach();
}

void DexController::tapPhoneWidget(const QString& widgetId, double xNorm, double yNorm) {
    if (!widgetId.startsWith(QStringLiteral("phone:"))) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QString prov = widgetId.mid(6);
    int cid = static_cast<int>(qHash(prov) & 0x7FFFFFFFu);
    QString prevKey = QString::number(qHash(prov));
    double xn = std::clamp(xNorm, 0.0, 1.0);
    double yn = std::clamp(yNorm, 0.0, 1.0);

    std::thread([this, ip, cid, xn, yn, prevKey]() {
        QJsonObject obj; QString err;
        syncframe::transport::CompanionClient::requestJson(
            ip, QStringLiteral("WIDGET_TAP %1 %2 %3").arg(cid).arg(xn, 0, 'f', 3).arg(yn, 0, 'f', 3),
            obj, err, 1500);
        std::this_thread::sleep_for(std::chrono::milliseconds(420));
        QJsonObject fObj;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("WIDGET_FRAME %1").arg(cid), fObj, err, 2000)) {
            QByteArray png = QByteArray::fromBase64(fObj.value(QStringLiteral("b64")).toString().toLatin1());
            QImage img;
            if (png.size() > 64 && img.loadFromData(png)) {
                QMetaObject::invokeMethod(this, [this, prevKey, img]() {
                    if (!m_imgProv) return;
                    m_imgProv->setWidgetPreview(prevKey, img);
                    ++m_wPrevRev;
                    emit widgetPreviewsChanged();
                }, Qt::QueuedConnection);
            }
        }
    }).detach();
}

void DexController::dialPhoneNumber(const QString& number) {
    QString clean; for (QChar ch : number) if (ch.isDigit() || ch == '+' || ch == '*' || ch == '#') clean.append(ch);
    if (clean.isEmpty() || !m_netCtrl || !m_netCtrl->isConnected()) return;
    std::thread([this, clean]() { std::string o, e; m_netCtrl->runShellSync("am start -a android.intent.action.DIAL -d \"tel:" + clean.toStdString() + "\"", o, e); }).detach();
    emit toastRequested(QStringLiteral("Opened dialer on phone: %1").arg(clean));
}

void DexController::setQuickNoteText(const QString& txt) {
    if (m_quickNote == txt) return;
    m_quickNote = txt;
    saveDexLayout();
    emit widgetsChanged();
}

void DexController::togglePhoneScreenFromDex() {
    if (m_mirrorCtrl && m_mirrorCtrl->isStreaming()) {
        m_mirrorCtrl->togglePhonePanelOff();
    } else if (m_netCtrl && m_netCtrl->daemonRunning()) {
        m_netCtrl->togglePhoneScreenOff();
    } else {
        emit toastRequested(QStringLiteral("Connect phone & start Daemon first"));
    }
}

} // namespace syncframe::dex
