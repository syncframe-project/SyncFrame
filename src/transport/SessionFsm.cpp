#include "SessionFsm.hpp"
#include <algorithm>
namespace syncframe::transport {
std::string SessionFsm::stateName() const {
    switch (m_state) {
        case SessionState::Idle: return "Idle"; case SessionState::Discovering: return "Discovering";
        case SessionState::Pairing: return "Pairing"; case SessionState::Connecting: return "Connecting";
        case SessionState::Authenticating: return "Authenticating"; case SessionState::Connected: return "Connected";
        case SessionState::Reconnecting: return "Reconnecting"; case SessionState::Error: return "Error";
    }
    return "Idle";
}
bool SessionFsm::transitionTo(SessionState next, const std::string& reason) {
    if (m_state == next && m_reason == reason) return false;
    m_state = next; m_reason = reason;
    if (next == SessionState::Connected || next == SessionState::Idle) m_reconnectAttempts = 0;
    else if (next == SessionState::Reconnecting) ++m_reconnectAttempts;
    return true;
}
void SessionFsm::reset() { m_state = SessionState::Idle; m_reason.clear(); m_reconnectAttempts = 0; }
int SessionFsm::nextReconnectBackoffMs() const { return std::min(15000, 750 * (1 << std::min(5, m_reconnectAttempts))); }
} // namespace syncframe::transport
