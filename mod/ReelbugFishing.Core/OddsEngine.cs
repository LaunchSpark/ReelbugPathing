using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace ReelbugFishing.Core
{
    /// <summary>Fresh first-catch odds (clean anti-repeat state), ported from tools/pool_odds.py.
    /// Linecaster (Basic) and Lava odds are exact. Lifeblood odds come from a fixed-seed Monte Carlo of the
    /// Locket re-roll, computed by <see cref="PrecomputeLifeblood"/> (safe on a worker thread); until then
    /// they are null. Thread-safe for readers.</summary>
    public class OddsEngine
    {
        public const int MaxRerolls = 500;

        private readonly IReelbugDataSource _data;
        private readonly int _lifebloodSims;
        private readonly ulong _seed;
        private readonly ConcurrentDictionary<(string, Lure), IReadOnlyDictionary<string, double>> _exact =
            new ConcurrentDictionary<(string, Lure), IReadOnlyDictionary<string, double>>();
        private readonly ConcurrentDictionary<string, (IReadOnlyDictionary<string, double> Dist, double Rolls)> _lifeblood =
            new ConcurrentDictionary<string, (IReadOnlyDictionary<string, double>, double)>();

        public OddsEngine(IReelbugDataSource data, int lifebloodSims = 200000, ulong seed = 1)
        {
            _data = data;
            _lifebloodSims = lifebloodSims;
            _seed = seed;
        }

        public IReelbugDataSource Data => _data;

        /// <summary>Per-reelbug probability of the first catch with this lure; null if the group is
        /// unknown or its Lifeblood odds are not computed yet. Empty when nothing can ever land.</summary>
        public IReadOnlyDictionary<string, double> FirstCatch(string group, Lure lure)
        {
            if (group == null || !_data.Groups.ContainsKey(group)) return null;
            if (lure == Lure.Lifeblood)
            {
                if (!HasLifebloodFish(group)) return new Dictionary<string, double>();
                return _lifeblood.TryGetValue(group, out var lb) ? lb.Dist : null;
            }
            return _exact.GetOrAdd((group, lure), k => ExactFirstRoll(_data.Groups[k.Item1], k.Item2));
        }

        /// <summary>Odds at one spot, including its one-off item while that is still pending
        /// (ReelbugSource.GetReelbug; the Lifeblood lure re-rolls the item away, so it is ignored there).</summary>
        public IReadOnlyDictionary<string, double> SpotOdds(Spot spot, Lure lure, bool oneOffPending)
        {
            var main = FirstCatch(spot.Group, lure);
            if (main == null || lure == Lure.Lifeblood || !oneOffPending || spot.OneOff == null
                || !_data.Groups.TryGetValue(spot.OneOff.Group, out var oneEntries))
                return main;
            double p1 = OneOffChance(spot).Value;
            var outp = new Dictionary<string, double>();
            foreach (var kv in main) Add(outp, kv.Key, (1 - p1) * kv.Value);
            foreach (var kv in ExactFirstRoll(oneEntries, lure)) Add(outp, kv.Key, p1 * kv.Value);
            return outp.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        /// <summary>Random.Range(1, 100) is an int 1..99, taken when it is at most the chance.</summary>
        public double? OneOffChance(Spot spot) =>
            spot.OneOff == null ? (double?)null : Math.Floor(spot.OneOff.Chance) / 99.0;

        /// <summary>Mean rolls per Lifeblood catch (each extra roll is a 0.5 s Locket Retry plus a new wait).</summary>
        public double? LifebloodRollsPerCatch(string group) =>
            group != null && _lifeblood.TryGetValue(group, out var lb) ? lb.Rolls : (double?)null;

        public bool IsLifebloodReady(string group) => !HasLifebloodFish(group) || _lifeblood.ContainsKey(group);

        public bool HasLifebloodFish(string group) =>
            group != null && _data.Groups.TryGetValue(group, out var entries)
            && entries.Any(e => _data.Reelbugs[e.Reelbug].RequiredLure == Lure.Lifeblood);

        public bool NothingBites(string group) =>
            group != null && _data.Groups.TryGetValue(group, out var entries)
            && entries.All(e => _data.Reelbugs[e.Reelbug].Behaviour == "NoReelbugs");

        /// <summary>Monte Carlo of the first Lifeblood catch for every group with Lifeblood fish.</summary>
        public void PrecomputeLifeblood()
        {
            var groups = _data.Groups.Keys.Where(HasLifebloodFish).OrderBy(g => g, StringComparer.Ordinal).ToList();
            for (int gi = 0; gi < groups.Count; gi++)
            {
                string g = groups[gi];
                if (_lifeblood.ContainsKey(g)) continue;
                var rng = new Rng(_seed * 1000 + (ulong)gi);
                var counts = new Dictionary<string, double>();
                long rolls = 0;
                for (int s = 0; s < _lifebloodSims; s++)
                {
                    var st = new GroupState(_data.Groups[g], _data.Reelbugs, Lure.Lifeblood);
                    string caught = CatchLifeblood(st, rng);
                    rolls += st.Rolls;
                    if (caught != null) Add(counts, caught, 1.0 / _lifebloodSims);
                }
                _lifeblood[g] = (counts, (double)rolls / _lifebloodSims);
            }
        }

        private string CatchLifeblood(GroupState st, Rng rng)
        {
            for (int i = 0; i < MaxRerolls; i++)
            {
                string id = st.Roll(rng);
                var rb = _data.Reelbugs[id];
                if (rb.Behaviour == "NoReelbugs") return null;
                if (rb.RequiredLure == Lure.Lifeblood) return id;
            }
            return null;
        }

        private IReadOnlyDictionary<string, double> ExactFirstRoll(IReadOnlyList<GroupEntry> entries, Lure lure)
        {
            var st = new GroupState(entries, _data.Reelbugs, lure);
            double[] probs = Roll.Distribution(st.Effective());
            var d = new Dictionary<string, double>();
            for (int i = 0; i < probs.Length; i++) Add(d, st.Ids[i], probs[i]);
            return d;
        }

        private static void Add(Dictionary<string, double> d, string k, double v) =>
            d[k] = d.TryGetValue(k, out var x) ? x + v : v;
    }
}
