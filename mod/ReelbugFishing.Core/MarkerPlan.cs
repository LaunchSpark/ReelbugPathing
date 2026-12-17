using System;
using System.Collections.Generic;
using System.Linq;

namespace ReelbugFishing.Core
{
    /// <summary>One fishing marker on the map: where it goes and which spots it stands for.</summary>
    public class MarkerGroup
    {
        /// <summary>Spots for the panel: one representative per merged cluster, both members of a variant
        /// set whose live state is unknown, plus live attached variants.</summary>
        public IReadOnlyList<Spot> Spots;
        /// <summary>Every spot key this marker covers (merged spots included), for the log and later lookups.</summary>
        public IReadOnlyList<string> Keys;
        public float X, Y;
        /// <summary>Shown only because ShowUnreachableSpots is on.</summary>
        public bool Unreachable;
    }

    /// <summary>Decides which markers the fishing map shows (UI-free).</summary>
    public static class MarkerPlan
    {
        public delegate bool PositionFn(Spot spot, out float x, out float y);

        /// <param name="live">Alternate-state rule (true, false or unknown); plain spots should give true.</param>
        /// <param name="position">Map position; false when the spot's room isn't mapped or can't be placed.</param>
        /// <param name="hasFish">False for water where nothing bites: such a spot gets no marker, so a marker always
        /// means fish (the player's rule). A variant member without fish drops out before the set is resolved.</param>
        public static IReadOnlyList<MarkerGroup> Build(IReadOnlyList<Spot> spots, Func<Spot, bool?> live, PositionFn position,
            bool showUnreachable, float mergeRadius, Func<Spot, bool> hasFish)
        {
            var visible = spots.Where(s => (s.IsReachable || showUnreachable) && hasFish(s)).ToList();
            var attached = visible.Where(s => s.Variant?.AttachTo != null).ToList();
            var candidates = new List<(List<Spot> Spots, float X, float Y)>();

            // Plain spots, and variant sets resolved to their live member(s).
            foreach (var set in visible.Where(s => s.Variant?.AttachTo == null)
                         .GroupBy(s => s.Variant?.Set ?? "\u0000" + s.Key))
            {
                var members = set.ToList();
                var states = members.Select(live).ToList();
                List<Spot> shown;
                if (states.Any(st => st == true)) shown = members.Where((m, i) => states[i] == true).ToList();
                else if (states.All(st => st == null)) shown = members;
                else continue;  // all false (or false and unknown): that water doesn't exist in this save
                if (states.Count(st => st == true) > 1) shown = shown.Take(1).ToList();
                if (!position(shown[0], out var x, out var y)) continue;
                candidates.Add((shown, x, y));
            }

            // Merge single spots of the same group that sit within one marker radius. Across scenes only when
            // neither carries a one-off item (the same water in two rooms, like Clover_01 and Clover_01b): a
            // merged marker shows one representative, which must not hide a pending item.
            var groups = new List<(List<Spot> Panel, List<string> Keys, float X, float Y, bool Unreachable)>();
            foreach (var c in candidates)
            {
                bool unreach = c.Spots.Any(s => !s.IsReachable);
                int hit = c.Spots.Count != 1 ? -1 : groups.FindIndex(g =>
                    g.Panel.Count == 1 && g.Unreachable == unreach
                    && (g.Panel[0].Scene == c.Spots[0].Scene || g.Panel[0].OneOff == null && c.Spots[0].OneOff == null)
                    && g.Panel[0].Group == c.Spots[0].Group
                    && (g.X - c.X) * (g.X - c.X) + (g.Y - c.Y) * (g.Y - c.Y) <= mergeRadius * mergeRadius);
                if (hit >= 0) groups[hit].Keys.Add(c.Spots[0].Key);
                else groups.Add((new List<Spot>(c.Spots), c.Spots.Select(s => s.Key).ToList(), c.X, c.Y, unreach));
            }

            // Live attached variants join the marker of the spot they attach to.
            foreach (var a in attached)
            {
                if (live(a) != true) continue;
                int i = groups.FindIndex(g => g.Keys.Contains(a.Variant.AttachTo));
                if (i < 0) continue;
                groups[i].Panel.Add(a);
                groups[i].Keys.Add(a.Key);
            }

            return groups.Select(g => new MarkerGroup { Spots = g.Panel, Keys = g.Keys, X = g.X, Y = g.Y, Unreachable = g.Unreachable })
                .ToList();
        }

        /// <summary>One status for a marker of several spots: the brightest P(new), dull only when all are,
        /// pending when any is, the badge of the first dull spot that has one (only while dull).</summary>
        public static SpotStatus Combine(IReadOnlyList<SpotStatus> statuses)
        {
            var c = new SpotStatus
            {
                PNew = statuses.Max(s => s.PNew),
                Pending = statuses.Any(s => s.Pending),
                NothingBites = statuses.All(s => s.NothingBites),
                NoData = statuses.All(s => s.NoData),
            };
            c.Dull = statuses.All(s => s.Dull) && !c.Pending;
            if (c.Dull) c.BadgeLure = statuses.FirstOrDefault(s => s.BadgeLure != null)?.BadgeLure;
            return c;
        }
    }
}
