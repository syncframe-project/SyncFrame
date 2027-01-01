#include "JalaliCalendar.hpp"

#include <cstdio>

namespace syncframe::dex {

JalaliDate JalaliCalendar::fromGregorian(int gy, int gm, int gd) {
    static const int kGMonthDays[12] = {0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334};
    int gy2 = (gm > 2) ? (gy + 1) : gy;
    long days = 355666L + (365L * gy) + ((gy2 + 3) / 4) - ((gy2 + 99) / 100) + ((gy2 + 399) / 400) + gd + kGMonthDays[gm - 1];
    long jy = -1595L + 33L * (days / 12053L);
    days %= 12053L;
    jy += 4L * (days / 1461L);
    days %= 1461L;
    if (days > 365L) {
        jy += (days - 1L) / 365L;
        days = (days - 1L) % 365L;
    }
    int jm, jd;
    if (days < 186L) {
        jm = 1 + static_cast<int>(days / 31L);
        jd = 1 + static_cast<int>(days % 31L);
    } else {
        jm = 7 + static_cast<int>((days - 186L) / 30L);
        jd = 1 + static_cast<int>((days - 186L) % 30L);
    }
    return JalaliDate{static_cast<int>(jy), jm, jd};
}

bool JalaliCalendar::isJalaliLeapYear(int jy) {
    // 33-year cycle leap check (accurate for 1300..1500+)
    static const int kBreaks[] = {1, 5, 9, 13, 17, 22, 26, 30};
    int mod = ((jy - 474) % 33 + 33) % 33;
    for (int b : kBreaks) {
        if (mod == b) return true;
    }
    return false;
}

int JalaliCalendar::daysInJalaliMonth(int jy, int jm) {
    if (jm <= 6) return 31;
    if (jm <= 11) return 30;
    return isJalaliLeapYear(jy) ? 30 : 29;
}

std::string JalaliCalendar::monthNameFa(int jm) {
    static const char* kMonths[12] = {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    };
    if (jm < 1 || jm > 12) return "";
    return kMonths[jm - 1];
}

std::string JalaliCalendar::weekdayNameFa(int qtDayOfWeek) {
    // Qt dayOfWeek: 1=Monday, 2=Tuesday, 3=Wednesday, 4=Thursday, 5=Friday, 6=Saturday, 7=Sunday
    switch (qtDayOfWeek) {
        case 6: return "شنبه";
        case 7: return "یکشنبه";
        case 1: return "دوشنبه";
        case 2: return "سه‌شنبه";
        case 3: return "چهارشنبه";
        case 4: return "پنج‌شنبه";
        case 5: return "جمعه";
        default: return "";
    }
}

std::string JalaliCalendar::toPersianDigits(const std::string& ascii) {
    static const char* kDigits[10] = {"۰","۱","۲","۳","۴","۵","۶","۷","۸","۹"};
    std::string out;
    out.reserve(ascii.size() * 2);
    for (char c : ascii) {
        if (c >= '0' && c <= '9') out += kDigits[c - '0'];
        else out.push_back(c);
    }
    return out;
}

std::string JalaliCalendar::formatFullFa(int gy, int gm, int gd, int qtDayOfWeek) {
    JalaliDate j = fromGregorian(gy, gm, gd);
    char numBuf[32];
    std::snprintf(numBuf, sizeof(numBuf), "%d", j.day);
    std::string dayFa = toPersianDigits(numBuf);
    std::snprintf(numBuf, sizeof(numBuf), "%d", j.year);
    std::string yrFa = toPersianDigits(numBuf);
    std::string wd = weekdayNameFa(qtDayOfWeek);
    return (wd.empty() ? "" : (wd + "، ")) + dayFa + " " + monthNameFa(j.month) + " " + yrFa;
}

} // namespace syncframe::dex
