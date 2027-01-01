#pragma once
#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <mutex>
#include <vector>

namespace syncframe::audio {

class ProgressiveAudioBuffer {
public:
    void setExpectedTotalSize(int64_t totalBytes) {
        std::lock_guard<std::mutex> lk(m_mtx);
        m_expectedTotal = totalBytes;
        if (totalBytes > 0 && totalBytes < 512LL * 1024LL * 1024LL) m_data.reserve(static_cast<size_t>(totalBytes));
        m_cv.notify_all();
    }

    void append(const uint8_t* bytes, size_t len) {
        if (!bytes || len == 0) return;
        std::lock_guard<std::mutex> lk(m_mtx);
        m_data.insert(m_data.end(), bytes, bytes + len);
        m_cv.notify_all();
    }

    void markFinished(bool failed = false) {
        std::lock_guard<std::mutex> lk(m_mtx);
        m_finished = true; m_failed = failed;
        if (m_expectedTotal <= 0) m_expectedTotal = static_cast<int64_t>(m_data.size());
        m_cv.notify_all();
    }

    void abort() {
        std::lock_guard<std::mutex> lk(m_mtx);
        m_aborted = true; m_finished = true;
        m_cv.notify_all();
    }

    bool waitForInitialBytes(size_t minBytes, int timeoutMs = 4500) {
        std::unique_lock<std::mutex> lk(m_mtx);
        m_cv.wait_for(lk, std::chrono::milliseconds(timeoutMs), [&]() {
            return m_aborted || m_finished || m_data.size() >= minBytes;
        });
        return !m_aborted && !m_data.empty();
    }

    bool isFinished() const { std::lock_guard<std::mutex> lk(m_mtx); return m_finished; }

    int64_t knownSize() const {
        std::lock_guard<std::mutex> lk(m_mtx);
        if (m_finished) return static_cast<int64_t>(m_data.size());
        return m_expectedTotal > 0 ? m_expectedTotal : static_cast<int64_t>(m_data.size());
    }

    size_t bufferedBytes() const { std::lock_guard<std::mutex> lk(m_mtx); return m_data.size(); }

    int readAt(int64_t offset, uint8_t* dst, int maxLen) {
        if (offset < 0 || !dst || maxLen <= 0) return -1;
        std::unique_lock<std::mutex> lk(m_mtx);
        m_cv.wait(lk, [&]() { return m_aborted || m_finished || static_cast<int64_t>(m_data.size()) > offset; });
        if (m_aborted) return -1;
        if (static_cast<int64_t>(m_data.size()) <= offset) return 0;
        size_t avail = m_data.size() - static_cast<size_t>(offset);
        int toCopy = static_cast<int>(std::min<size_t>(avail, static_cast<size_t>(maxLen)));
        std::memcpy(dst, m_data.data() + static_cast<size_t>(offset), static_cast<size_t>(toCopy));
        return toCopy;
    }

private:
    mutable std::mutex m_mtx;
    std::condition_variable m_cv;
    std::vector<uint8_t> m_data;
    int64_t m_expectedTotal = -1;
    bool m_finished = false;
    bool m_failed = false;
    bool m_aborted = false;
};

} // namespace syncframe::audio
