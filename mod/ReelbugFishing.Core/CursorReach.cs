using System;
using System.Collections.Generic;

namespace ReelbugFishing.Core
{
    /// <summary>How far the fishing cursor may move along one axis. Normally it stops at the marker menu's
    /// bounds and pans the map from there; where the map can't pan any further (a small island fills less
    /// than the view), it may go on to the farthest marker on that side, so every marker can be reached.</summary>
    public static class CursorReach
    {
        public static (float min, float max) Extend(float min, float max, bool atMinLimit, bool atMaxLimit,
            IEnumerable<float> markers)
        {
            float lo = min, hi = max;
            foreach (var m in markers)
            {
                if (atMinLimit) lo = Math.Min(lo, m);
                if (atMaxLimit) hi = Math.Max(hi, m);
            }
            return (lo, hi);
        }
    }
}
