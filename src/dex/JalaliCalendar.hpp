#pragma once

#include <string>

namespace syncframe::dex {

struct JalaliDate {
    int year = 1405;
    int month = 1; // 1..12
    int day = 1;   // 1..31
};

class JalaliCalendar {
public:
    static JalaliDate fromGregorian(int gy, int gm, int gd);
    static bool isJalaliLeapYear(int jy);
    static int daysInJalaliMonth(int jy, int jm);
    static std::string monthNameFa(int jm);
    static std::string weekdayNameFa(int qtDayOfWeek); // Qt: 1=Mon .. 7=Sun
    static std::string toPersianDigits(const std::string& ascii);
    static std::string formatFullFa(int gy, int gm, int gd, int qtDayOfWeek);
};

} // namespace syncframe::dex
