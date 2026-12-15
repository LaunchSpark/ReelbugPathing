using System;
using System.Collections.Generic;

namespace ReelbugFishing.Core
{
    public static class Roll
    {
        /// <summary>Exact per-index probability of Probability.GetRandomItemRootByProbability for these
        /// effective weights: total = sum(|w| > 0.0001 ? w : 1); the zero-weight slack goes to the entry
        /// that the Mono IntroSort leaves last; a group of one entry returns it unconditionally.</summary>
        public static double[] Distribution(float[] effective)
        {
            int n = effective.Length;
            var probs = new double[n];
            if (n <= 1)
            {
                if (n == 1) probs[0] = 1.0;
                return probs;
            }
            double total = 0, sum = 0;
            foreach (float w in effective)
            {
                total += Math.Abs(w) > 0.0001f ? w : 1.0;
                sum += w;
            }
            for (int i = 0; i < n; i++) probs[i] = effective[i] / total;
            double slack = total - sum;
            if (slack > 1e-9) probs[MonoIntroSort.LastSortedIndex(effective)] += slack / total;
            return probs;
        }
    }

    /// <summary>A ReelbugGroup's roll state for one lure: entries that need another lure weigh 0, and after
    /// every roll the chosen entry resets to its base weight while every other one is multiplied by 1.4f.</summary>
    public class GroupState
    {
        public const float NotChosenMultiplier = 1.4f;

        private readonly float[] _base;
        private readonly float[] _w;
        private readonly bool[] _allowed;
        private readonly string[] _ids;

        public GroupState(IReadOnlyList<GroupEntry> entries, IReadOnlyDictionary<string, ReelbugInfo> reelbugs, Lure lure)
        {
            int n = entries.Count;
            _base = new float[n];
            _w = new float[n];
            _allowed = new bool[n];
            _ids = new string[n];
            for (int i = 0; i < n; i++)
            {
                _base[i] = _w[i] = entries[i].Weight;
                _ids[i] = entries[i].Reelbug;
                var req = reelbugs[entries[i].Reelbug].RequiredLure;
                _allowed[i] = req == null || req == lure;
            }
        }

        public int Rolls { get; private set; }

        public IReadOnlyList<string> Ids => _ids;

        public float[] Effective()
        {
            var e = new float[_w.Length];
            for (int i = 0; i < e.Length; i++) e[i] = _allowed[i] ? _w[i] : 0f;
            return e;
        }

        public string Roll(Rng rng)
        {
            Rolls++;
            double[] probs = Core.Roll.Distribution(Effective());
            double r = rng.NextDouble(), acc = 0;
            int k = probs.Length - 1;
            for (int i = 0; i < probs.Length; i++)
            {
                acc += probs[i];
                if (r < acc)
                {
                    k = i;
                    break;
                }
            }
            for (int i = 0; i < _w.Length; i++) _w[i] = i == k ? _base[i] : (float)(_w[i] * NotChosenMultiplier);
            return _ids[k];
        }
    }
}
