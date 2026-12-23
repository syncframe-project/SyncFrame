using System;
using System.Collections.Generic;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Events
{
    public class SessionFsm
    {
        private readonly object _lock = new object();
        private readonly EventBus _bus;
        private readonly List<string> _history = new List<string>();

        public SessionState State { get; private set; }
        public string Mode { get; private set; }
        public DisconnectReason LastDisconnectReason { get; private set; }
        public int RecoveryCount { get; private set; }
        public string LastError { get; set; }

        public SessionFsm(EventBus bus)
        {
            _bus = bus;
            State = SessionState.Idle;
            Mode = "None";
            LastDisconnectReason = DisconnectReason.None;
            LastError = "";
        }

        public bool IsIntentionalShutdown
        {
            get
            {
                lock (_lock)
                {
                    return LastDisconnectReason == DisconnectReason.UserIntentional ||
                           State == SessionState.Disconnecting ||
                           State == SessionState.Cleanup ||
                           State == SessionState.Idle;
                }
            }
        }

        public void Transition(SessionState next, string reason, string mode, DisconnectReason disconnectReason)
        {
            SessionState prev;
            string effectiveMode;
            lock (_lock)
            {
                prev = State;
                State = next;
                if (!string.IsNullOrEmpty(mode)) Mode = mode;
                effectiveMode = Mode;
                if (disconnectReason != DisconnectReason.None) LastDisconnectReason = disconnectReason;
                if (next == SessionState.Active || next == SessionState.Connecting)
                {
                    LastDisconnectReason = DisconnectReason.None;
                }
                if (next == SessionState.Recovering) RecoveryCount++;

                string entry = string.Format("{0:HH:mm:ss} {1}->{2} ({3})", DateTime.Now, prev, next, reason);
                _history.Add(entry);
                if (_history.Count > 24) _history.RemoveAt(0);
            }

            AppLogger.Info("SessionFSM", string.Format("{0} -> {1} [Mode={2}]", prev, next, effectiveMode), reason);
            if (_bus != null)
            {
                _bus.Publish(new SessionStateChangedEvent
                {
                    Previous = prev,
                    Current = next,
                    Mode = effectiveMode,
                    Reason = reason,
                    DisconnectReason = disconnectReason
                });
            }
        }

        public void MarkUserIntentionalDisconnect(string reason)
        {
            Transition(SessionState.Disconnecting, reason, null, DisconnectReason.UserIntentional);
        }

        public List<string> GetHistorySnapshot()
        {
            lock (_lock)
            {
                return new List<string>(_history);
            }
        }
    }
}
