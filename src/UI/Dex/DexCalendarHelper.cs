using System;
using System.Collections.Generic;
using System.Globalization;

namespace SyncFrame.UI.Dex
{
    public class DexCalendarDayCell
    {
        public DateTime Date { get; set; }
        public int DayNumber { get; set; }
        public int Row { get; set; }
        public int Col { get; set; }
        public bool IsToday { get; set; }
        public bool IsWeekend { get; set; }
        public bool IsHoliday { get; set; }
        public string HolidayName { get; set; }

        public DexCalendarDayCell()
        {
            HolidayName = "";
        }
    }

    public class DexCalendarMonthData
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public bool IsPersian { get; set; }
        public string MonthTitle { get; set; }
        public string[] WeekdayHeaders { get; set; }
        public List<DexCalendarDayCell> Days { get; set; }
        public List<DexCalendarDayCell> Holidays { get; set; }

        public DexCalendarMonthData()
        {
            MonthTitle = "";
            WeekdayHeaders = new string[7];
            Days = new List<DexCalendarDayCell>();
            Holidays = new List<DexCalendarDayCell>();
        }
    }

    /// <summary>
    /// Dual Persian (Jalali) &amp; Gregorian Calendar Engine with Official Holidays (Solar, Lunar Hijri &amp; International)
    /// and automatic First-Day-of-Week alignment (Saturday for Persian, Monday for Gregorian).
    /// </summary>
    public static class DexCalendarHelper
    {
        private static readonly PersianCalendar SharedPersian = new PersianCalendar();
        private static readonly UmAlQuraCalendar SharedUmAlQura = new UmAlQuraCalendar();
        private static readonly HijriCalendar SharedHijri = new HijriCalendar();

        private static readonly string[] PersianMonths = new string[]
        {
            "", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
            "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
        };

        private static readonly string[] PersianMonthsEn = new string[]
        {
            "", "Farvardin", "Ordibehesht", "Khordad", "Tir", "Mordad", "Shahrivar",
            "Mehr", "Aban", "Azar", "Dey", "Bahman", "Esfand"
        };

        private static readonly string[] GregorianMonthsFa = new string[]
        {
            "", "ژانویه", "فوریه", "مارس", "آوریل", "مه", "ژوئن",
            "ژوئیه", "اوت", "سپتامبر", "اکتبر", "نوامبر", "دسامبر"
        };

        private static readonly string[] PersianDaysFull = new string[]
        {
            "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"
        };

        public static void GetCurrentYearMonth(DateTime dt, bool persianMode, out int year, out int month)
        {
            if (persianMode)
            {
                PersianCalendar pc = SharedPersian;
                year = pc.GetYear(dt);
                month = pc.GetMonth(dt);
            }
            else
            {
                year = dt.Year;
                month = dt.Month;
            }
        }

        public static void StepMonth(ref int year, ref int month, int delta)
        {
            month += delta;
            while (month > 12) { month -= 12; year++; }
            while (month < 1) { month += 12; year--; }
            if (year < 1300) year = 1300;
            if (year > 2200) year = 2200;
        }

        public static int GetDayColumn(DayOfWeek dow, bool persianMode)
        {
            if (persianMode) return ((int)dow + 1) % 7;
            return ((int)dow + 6) % 7;
        }

        public static string[] GetWeekdayHeaders(bool persianMode, bool faUi)
        {
            if (persianMode)
            {
                return faUi
                    ? new string[] { "ش", "ی", "د", "س", "چ", "پ", "ج" }
                    : new string[] { "Sa", "Su", "Mo", "Tu", "We", "Th", "Fr" };
            }
            return faUi
                ? new string[] { "د", "س", "چ", "پ", "ج", "ش", "ی" }
                : new string[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };
        }

        public static string GetHolidayName(DateTime dt, bool persianMode, bool faUi)
        {
            if (persianMode)
            {
                try
                {
                    PersianCalendar pc = SharedPersian;
                    int pm = pc.GetMonth(dt);
                    int pd = pc.GetDayOfMonth(dt);
                    if (pm == 1 && pd >= 1 && pd <= 4) return faUi ? "تعطیلات عید نوروز" : "Nowruz Holiday";
                    if (pm == 1 && pd == 12) return faUi ? "روز جمهوری اسلامی ایران" : "Islamic Republic Day";
                    if (pm == 1 && pd == 13) return faUi ? "روز طبیعت (سیزده‌بدر)" : "Nature Day (Sizdah Bedar)";
                    if (pm == 3 && pd == 14) return faUi ? "رحلت امام خمینی (ره)" : "Imam Khomeini Memorial";
                    if (pm == 3 && pd == 15) return faUi ? "قیام ۱۵ خرداد" : "15 Khordad Uprising";
                    if (pm == 11 && pd == 22) return faUi ? "پیروزی انقلاب اسلامی" : "Revolution Anniversary";
                    if (pm == 12 && pd == 29) return faUi ? "روز ملی شدن صنعت نفت" : "Oil Nationalization Day";
                }
                catch { }

                string lunar = GetLunarHolidayName(dt, faUi);
                if (!string.IsNullOrEmpty(lunar)) return lunar;
                return "";
            }
            else
            {
                int gm = dt.Month;
                int gd = dt.Day;
                if (gm == 1 && gd == 1) return faUi ? "آغاز سال نو میلادی" : "New Year's Day";
                if (gm == 5 && gd == 1) return faUi ? "روز جهانی کارگر" : "International Workers' Day";
                if (gm == 12 && gd == 25) return faUi ? "کریسمس" : "Christmas Day";
                if (gm == 12 && gd == 26) return faUi ? "روز باکسینگ (تعطیلات کریسمس)" : "Boxing Day";
                return "";
            }
        }

        private static string GetLunarHolidayName(DateTime dt, bool faUi)
        {
            try
            {
                int hm, hd;
                int daysInHMonth;
                try
                {
                    UmAlQuraCalendar uc = SharedUmAlQura;
                    hm = uc.GetMonth(dt);
                    hd = uc.GetDayOfMonth(dt);
                    daysInHMonth = uc.GetDaysInMonth(uc.GetYear(dt), hm);
                }
                catch
                {
                    HijriCalendar hc = SharedHijri;
                    hm = hc.GetMonth(dt);
                    hd = hc.GetDayOfMonth(dt);
                    daysInHMonth = hc.GetDaysInMonth(hc.GetYear(dt), hm);
                }

                if (hm == 1 && hd == 9) return faUi ? "تاسوعای حسینی" : "Tasua";
                if (hm == 1 && hd == 10) return faUi ? "عاشورای حسینی" : "Ashura";
                if (hm == 2 && hd == 20) return faUi ? "اربعین حسینی" : "Arbaeen";
                if (hm == 2 && hd == 28) return faUi ? "رحلت پیامبر اکرم و شهادت امام حسن (ع)" : "Prophet's Demise";
                if (hm == 2 && hd == daysInHMonth) return faUi ? "شهادت امام رضا (ع)" : "Imam Reza Martyrdom";
                if (hm == 3 && hd == 8) return faUi ? "شهادت امام حسن عسکری (ع)" : "Imam Askari Martyrdom";
                if (hm == 3 && hd == 17) return faUi ? "میلاد پیامبر اکرم و امام صادق (ع)" : "Prophet's Birthday";
                if (hm == 6 && hd == 3) return faUi ? "شهادت حضرت فاطمه زهرا (س)" : "Fatima Martyrdom";
                if (hm == 7 && hd == 13) return faUi ? "ولادت امام علی (ع) و روز پدر" : "Imam Ali Birthday";
                if (hm == 7 && hd == 27) return faUi ? "عید مبعث" : "Mab'ath";
                if (hm == 8 && hd == 15) return faUi ? "نیمه شعبان" : "Mid-Sha'ban";
                if (hm == 9 && hd == 21) return faUi ? "شهادت امام علی (ع)" : "Imam Ali Martyrdom";
                if (hm == 10 && (hd == 1 || hd == 2)) return faUi ? "عید سعید فطر" : "Eid al-Fitr";
                if (hm == 10 && hd == 25) return faUi ? "شهادت امام جعفر صادق (ع)" : "Imam Sadiq Martyrdom";
                if (hm == 12 && hd == 10) return faUi ? "عید سعید قربان" : "Eid al-Adha";
                if (hm == 12 && hd == 18) return faUi ? "عید سعید غدیر خم" : "Eid al-Ghadir";
            }
            catch { }
            return "";
        }

        public static DexCalendarMonthData BuildMonth(int year, int month, bool persianMode, bool faUi)
        {
            DexCalendarMonthData data = new DexCalendarMonthData
            {
                Year = year,
                Month = month,
                IsPersian = persianMode,
                WeekdayHeaders = GetWeekdayHeaders(persianMode, faUi)
            };

            DateTime today = DateTime.Today;
            int daysInMonth;
            DateTime firstDate;

            if (persianMode)
            {
                PersianCalendar pc = SharedPersian;
                daysInMonth = pc.GetDaysInMonth(year, month);
                firstDate = pc.ToDateTime(year, month, 1, 0, 0, 0, 0);
                data.MonthTitle = (faUi ? PersianMonths[month] : PersianMonthsEn[month]) + " " + year;
            }
            else
            {
                daysInMonth = DateTime.DaysInMonth(year, month);
                firstDate = new DateTime(year, month, 1);
                data.MonthTitle = faUi
                    ? (GregorianMonthsFa[month] + " " + year)
                    : firstDate.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            }

            int firstCol = GetDayColumn(firstDate.DayOfWeek, persianMode);
            for (int d = 1; d <= daysInMonth; d++)
            {
                DateTime curDt = firstDate.AddDays(d - 1);
                int slot = firstCol + (d - 1);
                int r = slot / 7;
                int c = slot % 7;
                bool isWeekend = persianMode ? (curDt.DayOfWeek == DayOfWeek.Friday) : (curDt.DayOfWeek == DayOfWeek.Sunday);
                string hName = GetHolidayName(curDt, persianMode, faUi);
                bool isHol = isWeekend || !string.IsNullOrEmpty(hName);

                DexCalendarDayCell cell = new DexCalendarDayCell
                {
                    Date = curDt,
                    DayNumber = d,
                    Row = r,
                    Col = c,
                    IsToday = (curDt.Year == today.Year && curDt.Month == today.Month && curDt.Day == today.Day),
                    IsWeekend = isWeekend,
                    IsHoliday = isHol,
                    HolidayName = hName
                };
                data.Days.Add(cell);
                if (!string.IsNullOrEmpty(hName)) data.Holidays.Add(cell);
            }
            return data;
        }

        public static string FormatShortDate(DateTime dt, bool persianMode)
        {
            if (persianMode)
            {
                try
                {
                    PersianCalendar pc = SharedPersian;
                    return string.Format("{0}/{1:00}/{2:00}", pc.GetYear(dt), pc.GetMonth(dt), pc.GetDayOfMonth(dt));
                }
                catch { }
            }
            return dt.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        }

        public static string FormatFullDate(DateTime dt, bool persianMode, bool faUi)
        {
            if (persianMode)
            {
                try
                {
                    PersianCalendar pc = SharedPersian;
                    int y = pc.GetYear(dt);
                    int m = pc.GetMonth(dt);
                    int d = pc.GetDayOfMonth(dt);
                    if (faUi)
                        return string.Format("{0}، {1} {2} {3}", PersianDaysFull[(int)dt.DayOfWeek], d, PersianMonths[m], y);
                    return string.Format("{0}, {1} {2} {3}", dt.ToString("dddd", CultureInfo.InvariantCulture), d, PersianMonthsEn[m], y);
                }
                catch { }
            }
            if (faUi)
                return string.Format("{0}، {1} {2} {3}", PersianDaysFull[(int)dt.DayOfWeek], dt.Day, GregorianMonthsFa[dt.Month], dt.Year);
            return dt.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        }
    }
}
