#pragma once
#include <string>
namespace syncframe::transport {
enum class SessionState { Idle, Discovering, Pairing, Connecting, Authenticating, Connected, Reconnecting, Error };
class SessionFsm {
public:
    SessionState state() const { return m_state; }
    std::string stateName() const;
    std::string lastReason() const { return m_reason; }
    int reconnectAttempts() const { return m_reconnectAttempts; }
    bool transitionTo(SessionState next, const std::string& reason = "");
    void reset();
    int nextReconnectBackoffMs() const;
private:
    SessionState m_state = SessionState::Idle;
    std::string m_reason;
    int m_reconnectAttempts = 0;
};
} // namespace syncframe::transport
