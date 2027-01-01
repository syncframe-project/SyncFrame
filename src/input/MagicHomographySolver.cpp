#include "MagicHomographySolver.hpp"

#include <algorithm>
#include <cmath>

namespace syncframe::input {

MagicHomographySolver::MagicHomographySolver() {
    resetIdentity();
}

void MagicHomographySolver::resetIdentity() {
    m_h = {1.0, 0.0, 0.0,
           0.0, 1.0, 0.0,
           0.0, 0.0, 1.0};
    m_valid = true;
}

bool MagicHomographySolver::calibrate(const std::array<Point2D, 4>& src, const std::array<Point2D, 4>& dst) {
    // Solve 8x8 linear system A * h = b for homography with h8 = 1.0 using Gaussian elimination with partial pivoting
    double A[8][9]{};
    for (int i = 0; i < 4; ++i) {
        double sx = src[i].x, sy = src[i].y;
        double dx = dst[i].x, dy = dst[i].y;

        int r1 = i * 2;
        A[r1][0] = sx; A[r1][1] = sy; A[r1][2] = 1.0;
        A[r1][3] = 0.0; A[r1][4] = 0.0; A[r1][5] = 0.0;
        A[r1][6] = -dx * sx; A[r1][7] = -dx * sy; A[r1][8] = dx;

        int r2 = i * 2 + 1;
        A[r2][0] = 0.0; A[r2][1] = 0.0; A[r2][2] = 0.0;
        A[r2][3] = sx; A[r2][4] = sy; A[r2][5] = 1.0;
        A[r2][6] = -dy * sx; A[r2][7] = -dy * sy; A[r2][8] = dy;
    }

    for (int col = 0; col < 8; ++col) {
        int piv = col;
        double best = std::fabs(A[col][col]);
        for (int r = col + 1; r < 8; ++r) {
            double v = std::fabs(A[r][col]);
            if (v > best) { best = v; piv = r; }
        }
        if (best < 1e-10) {
            return false; // Degenerate / collinear points
        }
        if (piv != col) {
            for (int c = col; c < 9; ++c) std::swap(A[col][c], A[piv][c]);
        }
        double inv = 1.0 / A[col][col];
        for (int c = col; c < 9; ++c) A[col][c] *= inv;
        for (int r = 0; r < 8; ++r) {
            if (r == col) continue;
            double factor = A[r][col];
            for (int c = col; c < 9; ++c) A[r][c] -= factor * A[col][c];
        }
    }

    for (int i = 0; i < 8; ++i) m_h[i] = A[i][8];
    m_h[8] = 1.0;
    m_valid = true;
    return true;
}

Point2D MagicHomographySolver::project(const Point2D& p) const {
    double w = m_h[6] * p.x + m_h[7] * p.y + m_h[8];
    if (std::fabs(w) < 1e-9) return p;
    return Point2D{
        (m_h[0] * p.x + m_h[1] * p.y + m_h[2]) / w,
        (m_h[3] * p.x + m_h[4] * p.y + m_h[5]) / w
    };
}

} // namespace syncframe::input
