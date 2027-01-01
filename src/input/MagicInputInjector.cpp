#include "MagicInputInjector.hpp"
#include <algorithm>
#include <cmath>
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

namespace syncframe::input {

void MagicInputInjector::moveMouseRelative(double dx, double dy, double sensitivity) {
#ifdef _WIN32
    double s = std::clamp(sensitivity, 0.25, 4.0);
    LONG ix = static_cast<LONG>(std::lround(dx * s));
    LONG iy = static_cast<LONG>(std::lround(dy * s));
    if (ix == 0 && iy == 0) return;
    INPUT inp{}; inp.type = INPUT_MOUSE; inp.mi.dx = ix; inp.mi.dy = iy; inp.mi.dwFlags = MOUSEEVENTF_MOVE;
    SendInput(1, &inp, sizeof(INPUT));
#else
    (void)dx; (void)dy; (void)sensitivity;
#endif
}

void MagicInputInjector::clickMouse(bool rightButton, bool doubleClick) {
#ifdef _WIN32
    DWORD d = rightButton ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
    DWORD u = rightButton ? MOUSEEVENTF_RIGHTUP   : MOUSEEVENTF_LEFTUP;
    for (int r = 0; r < (doubleClick ? 2 : 1); ++r) {
        INPUT seq[2]{};
        seq[0].type = INPUT_MOUSE; seq[0].mi.dwFlags = d;
        seq[1].type = INPUT_MOUSE; seq[1].mi.dwFlags = u;
        SendInput(2, seq, sizeof(INPUT));
    }
#else
    (void)rightButton; (void)doubleClick;
#endif
}

void MagicInputInjector::scrollWheel(int deltaSteps) {
#ifdef _WIN32
    if (deltaSteps == 0) return;
    INPUT inp{}; inp.type = INPUT_MOUSE; inp.mi.dwFlags = MOUSEEVENTF_WHEEL;
    inp.mi.mouseData = static_cast<DWORD>(deltaSteps * WHEEL_DELTA);
    SendInput(1, &inp, sizeof(INPUT));
#else
    (void)deltaSteps;
#endif
}

void MagicInputInjector::sendPresenterSlideKey(bool nextSlide) {
#ifdef _WIN32
    WORD vk = nextSlide ? VK_RIGHT : VK_LEFT;
    INPUT seq[2]{};
    seq[0].type = INPUT_KEYBOARD; seq[0].ki.wVk = vk;
    seq[1].type = INPUT_KEYBOARD; seq[1].ki.wVk = vk; seq[1].ki.dwFlags = KEYEVENTF_KEYUP;
    SendInput(2, seq, sizeof(INPUT));
#else
    (void)nextSlide;
#endif
}

} // namespace syncframe::input
