#pragma once

#include <array>

namespace syncframe::input {

struct Point2D {
    double x = 0.0;
    double y = 0.0;
};

class MagicHomographySolver {
public:
    MagicHomographySolver();

    // Computes 3x3 projective homography mapping 4 source corners (e.g. phone pad) -> 4 dest corners (e.g. PC screen)
    bool calibrate(const std::array<Point2D, 4>& src, const std::array<Point2D, 4>& dst);

    // Projects a point using the calibrated 3x3 homography matrix
    Point2D project(const Point2D& p) const;

    bool isCalibrated() const { return m_valid; }
    void resetIdentity();

private:
    std::array<double, 9> m_h{};
    bool m_valid = false;
};

} // namespace syncframe::input
