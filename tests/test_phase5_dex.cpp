#include "../src/dex/JalaliCalendar.hpp"
#include <iostream>
#include <string>

using namespace syncframe::dex;
static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) {
    if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; }
    else   { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 5 DeX & Jalali Calendar Unit Tests (C++20) ===\n";

    // Known exact astronomical dates
    auto d1 = JalaliCalendar::fromGregorian(2027, 1, 1);
    check(d1.year == 1405 && d1.month == 10 && d1.day == 11, "2027-01-01 == 1405/10/11 (Dey 11)");

    auto d2 = JalaliCalendar::fromGregorian(2026, 3, 21);
    check(d2.year == 1405 && d2.month == 1 && d2.day == 1, "2026-03-21 == 1405/01/01 (Nowruz 1405)");

    auto d3 = JalaliCalendar::fromGregorian(2025, 3, 20);
    check(d3.year == 1403 && d3.month == 12 && d3.day == 30, "2025-03-20 == 1403/12/30 (Leap Esfand 30)");

    auto d4 = JalaliCalendar::fromGregorian(2025, 3, 21);
    check(d4.year == 1404 && d4.month == 1 && d4.day == 1, "2025-03-21 == 1404/01/01 (Nowruz 1404)");

    check(JalaliCalendar::isJalaliLeapYear(1403), "1403 is a Jalali leap year");
    check(!JalaliCalendar::isJalaliLeapYear(1405), "1405 is a normal Jalali year");
    check(JalaliCalendar::daysInJalaliMonth(1405, 1) == 31 && JalaliCalendar::daysInJalaliMonth(1405, 12) == 29,
          "Month lengths accurate for 1405 (31 / 29)");
    check(JalaliCalendar::monthNameFa(10) == "دی", "Month 10 name is دی");
    check(JalaliCalendar::weekdayNameFa(5) == "جمعه", "Qt weekday 5 is جمعه");
    check(JalaliCalendar::toPersianDigits("1405/10/11") == "۱۴۰۵/۱۰/۱۱", "Converts ASCII date digits to Persian");

    std::cout << "=== Phase 5 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail == 0 ? 0 : 1;
}
