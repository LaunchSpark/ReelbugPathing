using System;
using System.Collections.Generic;
using System.Linq;

namespace ReelbugFishing.Core
{
    /// <summary>What the player has: caught species (by collectible name), owned lures and which one-off
    /// items are still pending. The Linecaster (Basic) lure is always owned.</summary>
    public class PlayerProgress
    {
        public PlayerProgress(ISet<string> caughtCollectibles, ISet<Lure> ownedLures, Func<Spot, bool> oneOffPending)
        {
            CaughtCollectibles = caughtCollectibles;
            OwnedLures = new HashSet<Lure>(ownedLures) { Lure.Basic };
            OneOffPending = oneOffPending;
        }

        public ISet<string> CaughtCollectibles { get; }
        public ISet<Lure> OwnedLures { get; }
        public Func<Spot, bool> OneOffPending { get; }

        public bool IsCaught(ReelbugInfo rb) => rb.Collectible != null && CaughtCollectibles.Contains(rb.Collectible);
    }

    public class SpotStatus
    {
        /// <summary>Best chance over the owned, applicable, computed lures that the next catch is a new species.</summary>
        public double PNew;
        /// <summary>Nothing new can be caught here with the lures owned now (or nothing bites, or no data).</summary>
        public bool Dull;
        /// <summary>When dull: a lure the player lacks that would make a new species catchable here.</summary>
        public Lure? BadgeLure;
        public bool NothingBites;
        /// <summary>An owned lure's odds are still being computed (Lifeblood Monte Carlo).</summary>
        public bool Pending;
        public bool NoData;
    }

    public static class CatchStatus
    {
        private static readonly Lure[] BadgeOrder = { Lure.Lava, Lure.Lifeblood };

        /// <summary>Lures that can be cast into this body: Lava into lava; Linecaster into water, plus the
        /// Lifeblood lure where the pool has Lifeblood-attracted fish.</summary>
        public static IReadOnlyList<Lure> ApplicableLures(Spot spot, OddsEngine e)
        {
            if (spot.IsLava) return new[] { Lure.Lava };
            return e.HasLifebloodFish(spot.Group) ? new[] { Lure.Basic, Lure.Lifeblood } : new[] { Lure.Basic };
        }

        /// <summary>Chance that the next catch with this lure is an uncaught species; null if not computed yet.</summary>
        public static double? PNewFor(Spot spot, Lure lure, OddsEngine e, PlayerProgress p)
        {
            var odds = e.SpotOdds(spot, lure, p.OneOffPending(spot));
            if (odds == null) return null;
            double sum = 0;
            foreach (var kv in odds)
            {
                var rb = e.Data.Reelbugs[kv.Key];
                if (rb.IsSpecies && !p.IsCaught(rb)) sum += kv.Value;
            }
            return sum;
        }

        public static SpotStatus Evaluate(Spot spot, OddsEngine e, PlayerProgress p)
        {
            var st = new SpotStatus();
            if (spot.Group == null || !e.Data.Groups.ContainsKey(spot.Group))
            {
                st.NoData = st.Dull = true;
                return st;
            }
            if (e.NothingBites(spot.Group))
            {
                st.NothingBites = st.Dull = true;
                return st;
            }
            var lures = ApplicableLures(spot, e);
            foreach (var lure in lures)
            {
                if (!p.OwnedLures.Contains(lure)) continue;
                double? pn = PNewFor(spot, lure, e, p);
                if (pn == null) st.Pending = true;
                else st.PNew = Math.Max(st.PNew, pn.Value);
            }
            st.Dull = st.PNew <= 0 && !st.Pending;
            if (st.Dull)
            {
                foreach (var lure in BadgeOrder)
                {
                    if (p.OwnedLures.Contains(lure) || !lures.Contains(lure)) continue;
                    if ((PNewFor(spot, lure, e, p) ?? 0) > 0)
                    {
                        st.BadgeLure = lure;
                        break;
                    }
                }
            }
            return st;
        }
    }
}
