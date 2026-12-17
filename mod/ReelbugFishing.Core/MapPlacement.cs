using System;

namespace ReelbugFishing.Core
{
    /// <summary>Where along a water's width its marker goes on the map.</summary>
    public static class MapPlacement
    {
        /// <summary>The middle of the part of the water [a, b] that lies over the room's drawn picture
        /// [drawnMin, drawnMax], all in map x. False when none of it does: the caller keeps its own position.
        /// An island room is wider than its picture, and its open-sea water reaches past the picture's edge.</summary>
        public static bool MiddleOfDrawn(float a, float b, float drawnMin, float drawnMax, out float x)
        {
            float lo = Math.Max(Math.Min(a, b), drawnMin), hi = Math.Min(Math.Max(a, b), drawnMax);
            x = (lo + hi) / 2f;
            return lo < hi;
        }
    }
}
