#pragma once

#include "JalaliCalendar.hpp"
#include "WidgetPluginService.hpp"
#include "../core/AppState.hpp"
#include "../core/WallpaperImageProvider.hpp"
#include "../transport/ConnectivityController.hpp"
#include "../video/MirrorController.hpp"

#include <QObject>
#include <QString>
#include <QStringList>
#include <QTimer>
#include <QVariantList>

namespace syncframe::dex {

class DexController : public QObject {
    Q_OBJECT

    // Live Clock & Dual Jalali/Gregorian Calendar
    Q_PROPERTY(QString clockHours READ clockHours NOTIFY clockChanged)
    Q_PROPERTY(QString clockMinutes READ clockMinutes NOTIFY clockChanged)
    Q_PROPERTY(QString clockSeconds READ clockSeconds NOTIFY clockChanged)
    Q_PROPERTY(double secondsProgress READ secondsProgress NOTIFY clockChanged)
    Q_PROPERTY(QString clockTimeText READ clockTimeText NOTIFY clockChanged)
    Q_PROPERTY(QString jalaliShortDate READ jalaliShortDate NOTIFY clockChanged)
    Q_PROPERTY(QString jalaliFullDate READ jalaliFullDate NOTIFY clockChanged)
    Q_PROPERTY(QString gregorianDate READ gregorianDate NOTIFY clockChanged)
    Q_PROPERTY(QString jalaliMonthHeader READ jalaliMonthHeader NOTIFY clockChanged)
    Q_PROPERTY(QVariantList jalaliCalendarDays READ jalaliCalendarDays NOTIFY clockChanged)

    // Installed Android Apps & Pinned Desktop Apps
    Q_PROPERTY(QString appSearchQuery READ appSearchQuery WRITE setAppSearchQuery NOTIFY appsChanged)
    Q_PROPERTY(QVariantList filteredApps READ filteredApps NOTIFY appsChanged)
    Q_PROPERTY(QVariantList pinnedApps READ pinnedApps NOTIFY appsChanged)
    Q_PROPERTY(bool loadingApps READ loadingApps NOTIFY appsChanged)

    // Running DeX App Windows
    Q_PROPERTY(QVariantList runningWindows READ runningWindows NOTIFY windowsChanged)
    Q_PROPERTY(QString activeWindowPkg READ activeWindowPkg NOTIFY windowsChanged)

    // Widget Ecosystem (Built-in Lumina + Real Android Phone Widgets)
    Q_PROPERTY(QString widgetSearchQuery READ widgetSearchQuery WRITE setWidgetSearchQuery NOTIFY widgetsChanged)
    Q_PROPERTY(QVariantList filteredLuminaWidgets READ filteredLuminaWidgets NOTIFY widgetsChanged)
    Q_PROPERTY(QVariantList filteredPhoneWidgets READ filteredPhoneWidgets NOTIFY widgetsChanged)
    Q_PROPERTY(QVariantList pluginWidgets READ pluginWidgets NOTIFY widgetsChanged)
    Q_PROPERTY(QVariantList activeDesktopWidgets READ activeDesktopWidgets NOTIFY widgetsChanged)
    Q_PROPERTY(QString quickNoteText READ quickNoteText WRITE setQuickNoteText NOTIFY widgetsChanged)
    Q_PROPERTY(int widgetPreviewRevision READ widgetPreviewRevision NOTIFY widgetPreviewsChanged)
    Q_PROPERTY(QString pomodoroText READ pomodoroText NOTIFY pomodoroChanged)
    Q_PROPERTY(bool pomodoroRunning READ pomodoroRunning NOTIFY pomodoroChanged)
    Q_PROPERTY(bool privacyShieldActive READ privacyShieldActive WRITE setPrivacyShieldActive NOTIFY windowsChanged)

public:
    explicit DexController(syncframe::transport::ConnectivityController* netCtrl,
                           syncframe::video::MirrorController* mirrorCtrl,
                           syncframe::core::AppState* appState,
                           syncframe::core::WallpaperImageProvider* imgProv,
                           const QString& dataDir,
                           QObject* parent = nullptr);

    QString clockHours() const { return m_hours; }
    QString clockMinutes() const { return m_minutes; }
    QString clockSeconds() const { return m_seconds; }
    double secondsProgress() const { return m_secProg; }
    QString clockTimeText() const { return m_hours + QStringLiteral(":") + m_minutes; }
    QString jalaliShortDate() const { return m_jalaliShort; }
    QString jalaliFullDate() const { return m_jalaliFull; }
    QString gregorianDate() const { return m_gregDate; }
    QString jalaliMonthHeader() const { return m_jalaliHeader; }
    QVariantList jalaliCalendarDays() const { return m_jalaliDays; }

    QString appSearchQuery() const { return m_appSearch; }
    void setAppSearchQuery(const QString& q);
    QVariantList filteredApps() const;
    QVariantList pinnedApps() const;
    bool loadingApps() const { return m_loadingApps; }

    QVariantList runningWindows() const { return m_runningWindows; }
    QString activeWindowPkg() const { return m_activeWinPkg; }

    QString widgetSearchQuery() const { return m_widgetSearch; }
    void setWidgetSearchQuery(const QString& q);
    QVariantList filteredLuminaWidgets() const;
    QVariantList filteredPhoneWidgets() const;
    QVariantList pluginWidgets() const { return m_pluginWidgets; }
    QVariantList activeDesktopWidgets() const { return m_activeWidgets; }
    QString quickNoteText() const { return m_quickNote; }
    void setQuickNoteText(const QString& txt);
    int widgetPreviewRevision() const { return m_wPrevRev; }
    QString pomodoroText() const;
    bool pomodoroRunning() const { return m_pomoRunning; }
    bool privacyShieldActive() const { return m_privacyShield; }
    void setPrivacyShieldActive(bool v) { if (m_privacyShield != v) { m_privacyShield = v; emit windowsChanged(); } }
    void detachImageProvider() { m_imgProv = nullptr; }

    Q_INVOKABLE void enterDexSession();
    Q_INVOKABLE void leaveDexSession();
    Q_INVOKABLE void refreshInstalledApps();
    Q_INVOKABLE void refreshPhoneWidgets();

    Q_INVOKABLE bool isAppPinned(const QString& pkg) const;
    Q_INVOKABLE void togglePinApp(const QString& pkg);
    Q_INVOKABLE void launchAndroidApp(const QString& pkg, const QString& label, const QString& iconUrl);
    Q_INVOKABLE void focusDexWindow(const QString& pkg);
    Q_INVOKABLE void toggleMinimizeDexWindow(const QString& pkg);
    Q_INVOKABLE void closeDexWindow(const QString& pkg);
    Q_INVOKABLE void minimizeDexWindow(const QString& pkg);

    Q_INVOKABLE bool isWidgetActive(const QString& widgetId) const;
    Q_INVOKABLE void toggleDesktopWidget(const QString& widgetId, const QString& title, const QString& kind);
    Q_INVOKABLE void removeDesktopWidget(const QString& widgetId);
    Q_INVOKABLE void moveDesktopWidget(const QString& widgetId, double nx, double ny);
    Q_INVOKABLE void setDesktopWidgetScale(const QString& widgetId, int sizeTier);
    Q_INVOKABLE void resizeDexAppDisplay(int widthPx, int heightPx);
    Q_INVOKABLE void resizeDexSlotDisplay(int slot, int widthPx, int heightPx);
    Q_INVOKABLE void openPluginUrl(const QString& url);
    Q_INVOKABLE void refreshPluginWidgets();
    Q_INVOKABLE void togglePomodoro();
    Q_INVOKABLE void resetPomodoro();
    Q_INVOKABLE void dialPhoneNumber(const QString& number);
    Q_INVOKABLE void tapPhoneWidget(const QString& widgetId, double xNorm, double yNorm);
    Q_INVOKABLE void togglePhoneScreenFromDex();

signals:
    void clockChanged();
    void appsChanged();
    void windowsChanged();
    void widgetsChanged();
    void widgetPreviewsChanged();
    void pomodoroChanged();
    void toastRequested(const QString& msg);

private:
    void updateClockAndCalendar();
    void initDefaultWidgets();
    void loadDexLayout();
    void saveDexLayout();
    void fetchMissingAppIconsAsync(const QString& ip, const QStringList& pkgs);
    void fetchWidgetPreviewsAsync(const QString& ip, const QStringList& providers);
    void bindPhoneWidgetAsync(const QString& widgetId, int sizeTier);
    void pollActivePhoneWidgetFrames();

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    syncframe::video::MirrorController* m_mirrorCtrl = nullptr;
    syncframe::core::AppState* m_appState = nullptr;
    syncframe::core::WallpaperImageProvider* m_imgProv = nullptr;
    QString m_dataDir;
    QString m_iconCacheDir;
    QString m_layoutPath;

    QTimer m_clockTimer;
    QTimer m_liveWidgetTimer;
    QString m_hours = QStringLiteral("12"), m_minutes = QStringLiteral("00"), m_seconds = QStringLiteral("00");
    double m_secProg = 0.0;
    QString m_jalaliShort, m_jalaliFull, m_gregDate, m_jalaliHeader;
    int m_lastCalDay = -1;
    QVariantList m_jalaliDays;

    QString m_appSearch;
    QVariantList m_allApps;
    QStringList m_pinnedPkgs;
    bool m_loadingApps = false;

    QVariantList m_runningWindows;
    QString m_activeWinPkg;

    QString m_widgetSearch;
    QVariantList m_luminaCatalog;
    QVariantList m_phoneWidgets;
    QVariantList m_pluginWidgets;
    QVariantList m_activeWidgets;
    QString m_quickNote = QStringLiteral("یادداشت سریع DeX — SyncFrame 2.0");
    int m_wPrevRev = 1;
    int m_pomoRemainSec = 25 * 60;
    bool m_pomoRunning = false;
    bool m_privacyShield = false;
};

} // namespace syncframe::dex
