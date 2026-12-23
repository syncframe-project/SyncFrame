using System;
using System.Collections.Generic;
using System.Windows;

namespace SyncFrame.UI.Theme
{
    public static class AppStrings
    {
        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { "IpLabel", "Phone IP (or USB Serial / IP:Port):" },
            { "ScanTip", "Auto-detect connected USB or Wi-Fi Android devices" },
            { "ScanBusy", "Scanning USB & Wi-Fi devices..." },
            { "ScanFound", "Detected:" },
            { "ScanNone", "No Android device found. Plug in USB or use Setup Wizard." },
            { "BadIp", "Enter a valid IP (e.g. 192.168.1.50), IP:Port, or USB serial." },
            { "Connecting", "Connecting via Direct ADB TCP & probing chipset..." },
            { "ConnectFailed", "Could not connect to device. Check USB/Wireless debugging." },
            { "QualLabel", "Stream Quality:" },
            { "QualAuto", "Auto" },
            { "QualLow", "Low" },
            { "QualBal", "Balanced" },
            { "QualHigh", "High" },
            { "ModeDesktop", "DeX" },
            { "ModeDesktopSub", "Desktop workspace & multi-app" },
            { "ModeMirror", "Mirror" },
            { "ModeMirrorSub", "Live phone screen & dock" },
            { "ModeWebcam", "Webcam" },
            { "ModeWebcamSub", "Phone camera & OBS stream" },
            { "ModeSync", "Sync" },
            { "ModeSyncSub", "Files, clipboard & OTP" },
            { "ModeAudio", "Audio" },
            { "ModeAudioSub", "Hi-Res FLAC, lyrics & stream" },
            { "Settings", "Settings" },
            { "SettingsTitle", "SyncFrame Settings" },
            { "SkinLabel", "Appearance Theme:" },
            { "SkinGlass", "Frosty Glass (Acrylic)" },
            { "SkinM3", "Material 3 Expressive" },
            { "PaletteLabel", "Color Harmony:" },
            { "WinAccent", "Windows" },
            { "PhoneAccent", "Phone" },
            { "OptH265", "H.265 Hardware Codec (GPU — auto-skipped on MTK Auto-Fix)" },
            { "OptMtk", "MediaTek / Dimensity VBR Auto-Fix (eliminates Sticky QP blur)" },
            { "OptThermal", "Proactive Thermal Guard (auto-warns > 42°C)" },
            { "OptDexWorkspace", "DeX Full Desktop Workspace (Wallpaper, Icons & Widgets)" },
            { "OptIsolatedVd", "Isolated DeX Virtual Display (protects phone widgets & aspect ratio)" },
            { "OptScreenOff", "Turn off physical phone display after session starts" },
            { "OptBorderless", "Borderless scrcpy video window" },
            { "OptKillAdb", "Stop ADB server on full exit (Zero-Footprint)" },
            { "OptWinNotif", "Show phone notifications in Windows Notification Center" },
            { "OptAutoClip", "Auto two-way Clipboard sync across all modes" },
            { "OptQuietLog", "Quiet Log Mode (suppress transient ADB warnings)" },
            { "SaveClose", "Save & Close" },
            { "WizTitle", "Connection & Wireless Pairing Wizard" },
            { "WizTabUsb", "1-Click USB -> Wi-Fi" },
            { "WizTabPair", "Wireless Pairing (No Cable)" },
            { "WizUsbHint", "1. Connect phone via USB with USB Debugging ON.\n2. Choose TCP port and click Enable Wireless ADB." },
            { "WizEnableTcp", "Enable Wireless ADB & Detect IP" },
            { "WizPairHint", "Android 11+: Developer Options -> Wireless debugging -> Pair device with QR code OR 6-digit code:" },
            { "WizQrHint", "Scan QR with your phone (mDNS listener active)" },
            { "WizManualPair", "Manual 6-Digit Pairing (IP:Port + Code):" },
            { "WizPairBtn", "Pair Device" },
            { "WizHyperNote", "Xiaomi / HyperOS / MIUI: Also enable 'USB debugging (Security settings)' for mouse & keyboard control." },
            { "BugTitle", "Quick Bug & Live Log Reporter" },
            { "BugCatLbl", "Categories (select one or multiple):" },
            { "BugDescLbl", "Describe what happened (bundled with masked live diagnostics):" },
            { "BugCopy", "Copy Issue + Safe Logs" },
            { "BugGh", "Copy & Open GitHub" },
            { "BinTitle", "Official ADB & scrcpy Setup" },
            { "BinSub", "SyncFrame needs official adb.exe and scrcpy.exe in app\\bin\\. Download directly from Genymobile/scrcpy (zero system changes)?" },
            { "BinInstall", "1-Click Download & Install Official Tools" },
            { "BinBrowse", "Browse Existing Folder..." },
            { "HyperWarn", "HyperOS/MIUI detected with 'USB debugging (Security settings)' OFF. Touch/keyboard input may be blocked." },
            { "ObsCamGuide", "How to use your phone camera in browsers / Zoom / Meet:\n\n1. Enable 'OBS Auto' here so the phone camera wakes automatically when OBS opens and sleeps when OBS closes (saving battery!).\n2. Toggle Clean Borderless mode.\n3. In OBS Studio -> Add 'Window Capture' -> choose 'SyncFrame Camera' -> click 'Start Virtual Camera'.\n4. Select 'OBS Virtual Camera' in Chrome/Edge/Zoom/Meet." },
            { "AppDrawerTitle", "Phone App Drawer" },
            { "FilesTitle", "Async Two-Way File Explorer (Direct ADB TCP)" },
            { "SyncHubTitle", "Sync" },
            { "AudioTitle", "Audio" }
        };

        private static readonly Dictionary<string, string> Fa = new Dictionary<string, string>
        {
            { "IpLabel", "آی‌پی گوشی (یا سریال USB / آی‌پی:پورت):" },
            { "ScanTip", "اسکن خودکار گوشی‌های متصل از طریق USB و Wi-Fi" },
            { "ScanBusy", "در حال جستجوی گوشی‌های USB و شبکه..." },
            { "ScanFound", "پیدا شد:" },
            { "ScanNone", "گوشی پیدا نشد. کابل USB وصل کن یا از ویزارد جفت‌سازی بی‌سیم استفاده کن." },
            { "BadIp", "یک آی‌پی معتبر (مثل 192.168.1.50)، IP:Port یا سریال USB وارد کن." },
            { "Connecting", "اتصال سریع با سوکت مستقیم ADB و شناسایی چیپ‌ست..." },
            { "ConnectFailed", "اتصال به گوشی برقرار نشد. USB/Wireless Debugging را بررسی کن." },
            { "QualLabel", "کیفیت استریم:" },
            { "QualAuto", "خودکار" },
            { "QualLow", "کم" },
            { "QualBal", "متعادل" },
            { "QualHigh", "بالا" },
            { "ModeDesktop", "دسکتاپ" },
            { "ModeDesktopSub", "محیط DeX و چندپنجره‌ای" },
            { "ModeMirror", "آینه" },
            { "ModeMirrorSub", "تصویر زنده و کنترل گوشی" },
            { "ModeWebcam", "وب‌کم" },
            { "ModeWebcamSub", "دوربین گوشی و OBS" },
            { "ModeSync", "سینک" },
            { "ModeSyncSub", "فایل، کلیپ‌بورد و OTP" },
            { "ModeAudio", "صوتی" },
            { "ModeAudioSub", "پخش FLAC، لایریکس و استریم" },
            { "Settings", "تنظیمات" },
            { "SettingsTitle", "تنظیمات SyncFrame" },
            { "SkinLabel", "پوسته ظاهری:" },
            { "SkinGlass", "فراستی گلس (شیشه‌ای)" },
            { "SkinM3", "متریال ۳ اکسپرسیو" },
            { "PaletteLabel", "هارمونی رنگ:" },
            { "WinAccent", "ویندوز" },
            { "PhoneAccent", "گوشی" },
            { "OptH265", "کدک H.265 سخت‌افزاری (در حالت فیکس مدیاتک خودکار غیرفعال می‌شود)" },
            { "OptMtk", "فیکس خودکار انکودر مدیاتک / Dimensity (حذف مات‌شدگی Sticky QP)" },
            { "OptThermal", "محافظ حرارتی هوشمند (هشدار خودکار بالای ۴۲°C)" },
            { "OptDexWorkspace", "محیط کامل دسکتاپ DeX (پس‌زمینه، آیکون‌های جابه‌جاشدنی و ویجت‌ها)" },
            { "OptIsolatedVd", "نمایشگر مجازی ایزوله DeX (جلوگیری از بهم‌ریختگی ویجت‌ها و نسبت تصویر گوشی)" },
            { "OptScreenOff", "خاموش کردن صفحه فیزیکی گوشی پس از شروع نشست" },
            { "OptBorderless", "پنجره بدون حاشیه (Borderless) برای scrcpy" },
            { "OptKillAdb", "توقف سرور ADB هنگام خروج کامل (بدون ردپا)" },
            { "OptWinNotif", "نمایش اعلان‌های گوشی در Notification Center ویندوز" },
            { "OptAutoClip", "همگام‌سازی خودکار دوطرفه کلیپ‌بورد در همه حالت‌ها" },
            { "OptQuietLog", "حالت لاگ کم‌صدا (مخفی‌سازی هشدارهای گذرای ADB)" },
            { "SaveClose", "ذخیره و بستن" },
            { "WizTitle", "ویزارد اتصال و جفت‌سازی بی‌سیم" },
            { "WizTabUsb", "تبدیل ۱-کلیکی USB به Wi-Fi" },
            { "WizTabPair", "جفت‌سازی بی‌سیم (بدون کابل)" },
            { "WizUsbHint", "۱. گوشی را با کابل USB وصل کن (USB Debugging روشن باشد).\n۲. پورت دلخواه را انتخاب کن و روی فعال‌سازی بزن." },
            { "WizEnableTcp", "فعال‌سازی ADB بی‌سیم و یافتن آی‌پی" },
            { "WizPairHint", "اندروید ۱۱+: Developer Options -> Wireless debugging -> اسکن QR یا کد ۶ رقمی:" },
            { "WizQrHint", "کد QR را با گوشی اسکن کن (شنونده mDNS فعال است)" },
            { "WizManualPair", "جفت‌سازی دستی با کد ۶ رقمی (IP:Port + کد):" },
            { "WizPairBtn", "جفت‌سازی" },
            { "WizHyperNote", "کاربران شیائومی / HyperOS / MIUI: گزینه «USB debugging (Security settings)» را حتماً روشن کنید." },
            { "BugTitle", "گزارش سریع مشکل و لاگ زنده" },
            { "BugCatLbl", "دسته‌های مشکل (امکان انتخاب چند مورد هم‌زمان):" },
            { "BugDescLbl", "مشکلی که دیدی را بنویس (همراه لاگ‌های ماسک‌شده کپی می‌شود):" },
            { "BugCopy", "کپی مشکل + لاگ امن" },
            { "BugGh", "کپی و باز کردن گیت‌هاب" },
            { "BinTitle", "نصب خودکار ابزارهای رسمی ADB و scrcpy" },
            { "BinSub", "برای کارکرد SyncFrame فایل‌های رسمی adb.exe و scrcpy.exe در پوشه app\\bin\\ لازم است. دانلود مستقیم از منبع رسمی انجام شود؟" },
            { "BinInstall", "دانلود و نصب ۱-کلیکی نسخه رسمی" },
            { "BinBrowse", "انتخاب پوشه موجود..." },
            { "HyperWarn", "رابط HyperOS/MIUI بدون «USB debugging (Security settings)» شناسایی شد؛ برای کارکرد لمس و کیبورد این گزینه را روشن کنید." },
            { "ObsCamGuide", "راهنمای استفاده از دوربین گوشی در مرورگر، Zoom و Meet:\n\n۱. دکمه «OBS Auto» را اینجا روشن کن تا هر وقت OBS باز شد دوربین گوشی خودکار روشن و با بستن OBS خودکار خاموش (Standby) شود.\n۲. حالت کپچر بدون حاشیه را فعال کن.\n۳. در OBS Studio یک Window Capture از «SyncFrame Camera» بساز و Start Virtual Camera را بزن.\n۴. در مرورگر گزینه OBS Virtual Camera را انتخاب کن!" },
            { "AppDrawerTitle", "منوی اپلیکیشن‌های گوشی" },
            { "FilesTitle", "فایل‌منیجر Async دوطرفه (سوکت مستقیم ADB)" },
            { "SyncHubTitle", "سینک" },
            { "AudioTitle", "صوتی" }
        };

        public static string Get(string lang, string key)
        {
            Dictionary<string, string> dict = (lang == "FA") ? Fa : En;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (En.TryGetValue(key, out val)) return val;
            return key;
        }

        public static FlowDirection Dir(string lang)
        {
            return (lang == "FA") ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        public static bool VerifyParity(out string missingReport)
        {
            List<string> miss = new List<string>();
            foreach (string k in En.Keys) if (!Fa.ContainsKey(k)) miss.Add("Missing in FA: " + k);
            foreach (string k in Fa.Keys) if (!En.ContainsKey(k)) miss.Add("Missing in EN: " + k);
            missingReport = string.Join("; ", miss.ToArray());
            return miss.Count == 0;
        }
    }
}
