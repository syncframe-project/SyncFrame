using System;
using System.Collections.Generic;

namespace SyncFrame.Core.Events
{
    public class SessionStateChangedEvent
    {
        public Models.SessionState Previous { get; set; }
        public Models.SessionState Current { get; set; }
        public string Mode { get; set; }
        public string Reason { get; set; }
        public Models.DisconnectReason DisconnectReason { get; set; }
    }

    public class EventBus
    {
        private readonly object _lock = new object();
        private readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();

        public void Subscribe<T>(Action<T> handler)
        {
            if (handler == null) return;
            lock (_lock)
            {
                List<Delegate> list;
                if (!_handlers.TryGetValue(typeof(T), out list))
                {
                    list = new List<Delegate>();
                    _handlers[typeof(T)] = list;
                }
                if (!list.Contains(handler)) list.Add(handler);
            }
        }

        public void Unsubscribe<T>(Action<T> handler)
        {
            if (handler == null) return;
            lock (_lock)
            {
                List<Delegate> list;
                if (_handlers.TryGetValue(typeof(T), out list))
                {
                    list.Remove(handler);
                }
            }
        }

        public void Publish<T>(T evt)
        {
            List<Delegate> snapshot = null;
            lock (_lock)
            {
                List<Delegate> list;
                if (_handlers.TryGetValue(typeof(T), out list) && list.Count > 0)
                {
                    snapshot = new List<Delegate>(list);
                }
            }
            if (snapshot == null) return;
            for (int i = 0; i < snapshot.Count; i++)
            {
                Action<T> cb = snapshot[i] as Action<T>;
                if (cb != null)
                {
                    try { cb(evt); } catch { }
                }
            }
        }
    }
}
