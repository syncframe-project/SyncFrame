#pragma once

namespace syncframe::input {

class MagicInputInjector {
public:
    static void moveMouseRelative(double dx, double dy, double sensitivity = 1.0);
    static void clickMouse(bool rightButton, bool doubleClick = false);
    static void scrollWheel(int deltaSteps);
    static void sendPresenterSlideKey(bool nextSlide);
};

} // namespace syncframe::input
