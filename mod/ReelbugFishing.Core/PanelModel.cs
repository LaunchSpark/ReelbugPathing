using System;
using System.Collections.Generic;
using System.Linq;

namespace ReelbugFishing.Core
{
    public enum RowKind
    {
        Species,
        Junk,
        OneOff,
    }

    /// <summary>One panel row. Carries ids and numbers only: the plugin turns ReelbugId into the
    /// game's localised name and icon (no new player-facing text).</summary>
    public class PanelRow
    {
        public RowKind Kind;
        /// <summary>Species or one-off item; null for the junk row.</summary>
        public string ReelbugId;
        /// <summary>Junk row only: its outcomes, most likely first, so the plugin can pick an icon.</summary>
        public IReadOnlyList<string> ReelbugIds;
        /// <summary>Share of all outcomes at this spot with this lure; a section's rows sum to 1.</summary>
        public double Probability;
        public bool Caught;
    }

    public class PanelSection
    {
        public Lure Lure;
        public bool LureOwned;
        /// <summary>A section of a variant pair whose live state is unknown (drawn with a "?" sprite).</summary>
        public bool ConditionUnknown;
        public IReadOnlyList<PanelRow> Rows;
        /// <summary>Lifeblood sections: mean rolls per catch, drawn as "xN.N".</summary>
        public double? RollsPerCatch;
        public bool Calculating;
    }

    /// <summary>What the Journal-style panel shows for one locked-on marker. Data only, no display
    /// text: the plugin draws game strings, sprites and numbers from it.</summary>
    public class PanelModel
    {
        /// <summary>MapZone enum name; the plugin looks up the localised area name.</summary>
        public string MapZone;
        /// <summary>Pool asset name, for the log only; never displayed.</summary>
        public string Group;
        public double PNew;
        public bool NeverDepletes;
        public int? BitesPerRest;
        public IReadOnlyList<PanelSection> Sections;
        public bool NothingBites;
        public bool NoData;
        public bool Stale;
        /// <summary>Developer-only explanation; shown only with ShowUnreachableSpots enabled.</summary>
        public Unreachable Unreachable;

        /// <summary>spots: the marker's spot; or the members of a variant set whose live state is unknown
        /// (their sections are ConditionUnknown); plus any live attached variants (Variant.AttachTo set),
        /// which add one section for their lure.</summary>
        public static PanelModel Build(IReadOnlyList<Spot> spots, OddsEngine e, PlayerProgress p, bool stale)
        {
            var main = spots.Where(s => s.Variant?.AttachTo == null).ToList();
            var attached = spots.Where(s => s.Variant?.AttachTo != null).ToList();
            var first = main.Count > 0 ? main[0] : spots[0];
            var sections = new List<PanelSection>();
            var m = new PanelModel { MapZone = first.MapZone, Group = first.Group, Sections = sections, Stale = stale };
            m.Unreachable = spots.FirstOrDefault(s => !s.IsReachable)?.Unreachable;

            if (main.Any(s => s.Group == null || !e.Data.Groups.ContainsKey(s.Group)))
            {
                m.NoData = true;
                return m;
            }
            if (main.All(s => e.NothingBites(s.Group)))
            {
                m.NothingBites = true;
                return m;
            }

            (m.NeverDepletes, m.BitesPerRest) = Stock(first.PoolWidth);
            bool unknown = main.Count > 1;
            foreach (var spot in main)
            {
                m.PNew = Math.Max(m.PNew, CatchStatus.Evaluate(spot, e, p).PNew);
                foreach (var lure in CatchStatus.ApplicableLures(spot, e))
                    sections.Add(Section(spot, lure, unknown, e, p));
            }
            foreach (var spot in attached)
                sections.Add(Section(spot, spot.Variant.Lure ?? Lure.Basic, false, e, p));
            return m;
        }

        private static PanelSection Section(Spot spot, Lure lure, bool conditionUnknown, OddsEngine e, PlayerProgress p)
        {
            bool pending = p.OneOffPending(spot);
            var odds = e.SpotOdds(spot, lure, pending);
            var sec = new PanelSection
            {
                Lure = lure,
                LureOwned = p.OwnedLures.Contains(lure),
                ConditionUnknown = conditionUnknown,
                RollsPerCatch = lure == Lure.Lifeblood ? e.LifebloodRollsPerCatch(spot.Group) : null,
                Calculating = odds == null,
                Rows = new List<PanelRow>(),
            };
            if (odds == null) return sec;

            var rows = new List<PanelRow>();
            var junk = new Dictionary<string, double>();
            foreach (var kv in odds)
            {
                var rb = e.Data.Reelbugs[kv.Key];
                if (rb.IsSpecies)
                    rows.Add(new PanelRow { Kind = RowKind.Species, ReelbugId = kv.Key, Probability = kv.Value, Caught = p.IsCaught(rb) });
                else
                    junk[kv.Key] = kv.Value;
            }
            var ordered = rows.Where(r => r.Probability > 0)
                .OrderBy(r => r.Caught).ThenByDescending(r => r.Probability).ThenBy(r => r.ReelbugId, StringComparer.Ordinal).ToList();

            PanelRow oneOffRow = null;
            if (lure != Lure.Lifeblood && pending && spot.OneOff != null && e.Data.Groups.TryGetValue(spot.OneOff.Group, out var oneEntries))
            {
                double oneOff = e.OneOffChance(spot).Value;
                string id = oneEntries[0].Reelbug;
                if (oneOff > 0)
                    oneOffRow = new PanelRow { Kind = RowKind.OneOff, ReelbugId = id, Probability = oneOff };
                if (junk.TryGetValue(id, out var share)) junk[id] = share - oneOff;
            }
            var junkIds = junk.Where(kv => kv.Value > 1e-12)
                .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).ToList();
            double junkTotal = junkIds.Sum(id => junk[id]);
            if (junkTotal > 1e-12) ordered.Add(new PanelRow { Kind = RowKind.Junk, ReelbugIds = junkIds, Probability = junkTotal });
            if (oneOffRow != null) ordered.Add(oneOffRow);
            sec.Rows = ordered;
            return sec;
        }

        /// <summary>Corpse Splash bite stock: Large Pool (width over 30) never depletes; otherwise
        /// round(clamp(width, 5, 100) x 0.675 - 1) bites usable per bench rest. No width: (false, null).</summary>
        public static (bool Never, int? Bites) Stock(float? poolWidth)
        {
            if (poolWidth == null) return (false, null);
            double w = Math.Min(Math.Max(poolWidth.Value, 5.0), 100.0);
            if (w > 30) return (true, null);
            return (false, (int)Math.Round(Math.Max(w * 0.675 - 1, 0), MidpointRounding.AwayFromZero));
        }
    }
}
