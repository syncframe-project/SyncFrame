#include "GlobalMediaHotkeys.hpp"
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

namespace syncframe::audio {
namespace {
constexpr int kHkPlayPause = 0x5F10;
constexpr int kHkNext      = 0x5F11;
constexpr int kHkPrev      = 0x5F12;
} // namespace

GlobalMediaHotkeys::GlobalMediaHotkeys(QObject* parent) : QObject(parent) {}
GlobalMediaHotkeys::~GlobalMediaHotkeys() { unregisterKeys(); }

void GlobalMediaHotkeys::setEnabled(bool enabled) {
    if (m_enabled == enabled) return;
    m_enabled = enabled;
    if (m_enabled) registerKeys();
    else unregisterKeys();
}

void GlobalMediaHotkeys::registerKeys() {
#ifdef _WIN32
    if (m_registered) return;
    RegisterHotKey(nullptr, kHkPlayPause, MOD_NOREPEAT, VK_MEDIA_PLAY_PAUSE);
    RegisterHotKey(nullptr, kHkNext,      MOD_NOREPEAT, VK_MEDIA_NEXT_TRACK);
    RegisterHotKey(nullptr, kHkPrev,      MOD_NOREPEAT, VK_MEDIA_PREV_TRACK);
    m_registered = true;
#endif
}

void GlobalMediaHotkeys::unregisterKeys() {
#ifdef _WIN32
    if (!m_registered) return;
    UnregisterHotKey(nullptr, kHkPlayPause);
    UnregisterHotKey(nullptr, kHkNext);
    UnregisterHotKey(nullptr, kHkPrev);
    m_registered = false;
#endif
}

bool GlobalMediaHotkeys::nativeEventFilter(const QByteArray& eventType, void* message, NativeEventResultPtr) {
#ifdef _WIN32
    if (!m_enabled || !message) return false;
    if (eventType == "windows_generic_MSG" || eventType == "windows_dispatcher_MSG") {
        auto* msg = static_cast<MSG*>(message);
        if (msg->message == WM_HOTKEY) {
            if (msg->wParam == kHkPlayPause) { emit playPausePressed(); return true; }
            if (msg->wParam == kHkNext)      { emit nextPressed(); return true; }
            if (msg->wParam == kHkPrev)      { emit prevPressed(); return true; }
        }
    }
#else
    (void)eventType; (void)message;
#endif
    return false;
}

} // namespace syncframe::audio
