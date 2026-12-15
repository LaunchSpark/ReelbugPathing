using System;

namespace ReelbugFishing.Core
{
    /// <summary>Raises an event one handler at a time, so a handler that throws neither stops the others
    /// nor escapes into the caller (the plugin raises its events from inside the game's own map methods).</summary>
    public static class SafeEvents
    {
        /// <summary>Returns false if any handler threw; each exception goes to <paramref name="onError"/>.</summary>
        public static bool Raise(Action evt, Action<Exception> onError)
        {
            if (evt == null) return true;
            bool ok = true;
            foreach (Action handler in evt.GetInvocationList())
            {
                try { handler(); }
                catch (Exception e) { ok = false; onError(e); }
            }
            return ok;
        }
    }
}
