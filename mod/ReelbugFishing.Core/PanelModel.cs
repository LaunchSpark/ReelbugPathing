using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ReelbugFishing.Core
{
    public enum RowKind
    {
        Species,
        Junk,
        OneOff,
    }

    public class PanelRow
    {
        public RowKind Kind;
        public string ReelbugId;
        public string Name;
        /// <summary>Share of all outcomes at this spot with this lure; a section's rows sum to 1.</summary>
        public double Probability;
        public bool Caught;
    }

    public class PanelSection
    {
        public Lure Lure;
        public bool LureOwned;
        public string ConditionLabel;
        public IReadOnlyList<PanelRow> Rows;
        public double? RollsPerCatch;
        public bool Calculating;
    }

    /// <summary>What the Journal-style panel shows for one locked-on marker (UI-free).</summary>
    public class PanelModel
    {
        public const string NothingBitesText = "Nothing bites here";
        public const string NoLifebloodText = "No Lifeblood-attracted fish here";
        public const string LifebloodOneOffText = "Lifeblood Lure ignores the one-time item";

        public string Title;
        public double PNew;
        public string StockLine;
        public IReadOnlyList<PanelSection> Sections;
        public IReadOnlyList<string> Footer;
        public bool NothingBites;
        public bool NoData;

        /// <summary>spots: the marker's spot; or the members of a variant set whose live state is unknown
        /// (each gets sections labelled with its condition); plus any live attached variants
        /// (Variant.AttachTo set), which add one labelled section for their lure.</summary>
        public static PanelModel Build(IReadOnlyList<Spot> spots, OddsEngine e, PlayerProgress p, string staleWarning)
        {
            var main = spots.Where(s => s.Variant?.AttachTo == null).ToList();
            var attached = spots.Where(s => s.Variant?.AttachTo != null).ToList();
            var first = main.Count > 0 ? main[0] : spots[0];
            var m = new PanelModel { Title = $"{TitleCase(first.MapZone)} - {first.Group}" };
            var footer = new List<string>();
            var sections = new List<PanelSection>();
            m.Sections = sections;
            m.Footer = footer;

            if (main.Any(s => s.Group == null || !e.Data.Groups.ContainsKey(s.Group)))
            {
                m.NoData = true;
                AddStale(footer, staleWarning);
                return m;
            }
            if (main.All(s => e.NothingBites(s.Group)))
            {
                m.NothingBites = true;
                footer.Add(NothingBitesText);
                AddStale(footer, staleWarning);
                return m;
            }

            m.StockLine = FormatStock(first.PoolWidth);
            foreach (var spot in main)
            {
                m.PNew = Math.Max(m.PNew, CatchStatus.Evaluate(spot, e, p).PNew);
                string label = main.Count > 1 ? spot.Variant?.Label : null;
                foreach (var lure in CatchStatus.ApplicableLures(spot, e))
                    sections.Add(Section(spot, lure, label, e, p));
            }
            foreach (var spot in attached)
                sections.Add(Section(spot, spot.Variant.Lure ?? Lure.Basic, spot.Variant.Label, e, p));

            if (!first.IsLava && !e.HasLifebloodFish(first.Group)) footer.Add(NoLifebloodText);
            if (sections.Any(s => s.Lure == Lure.Lifeblood) && main.Any(s => s.OneOff != null && p.OneOffPending(s)))
                footer.Add(LifebloodOneOffText);
            var rolls = sections.FirstOrDefault(s => s.RollsPerCatch != null)?.RollsPerCatch;
            if (rolls != null)
                footer.Add($"≈{rolls.Value.ToString("0.0", CultureInfo.InvariantCulture)} rolls per catch (0.5 s each + wait)");
            AddStale(footer, staleWarning);
            return m;
        }

        private static PanelSection Section(Spot spot, Lure lure, string label, OddsEngine e, PlayerProgress p)
        {
            bool pending = p.OneOffPending(spot);
            var odds = e.SpotOdds(spot, lure, pending);
            var sec = new PanelSection
            {
                Lure = lure,
                LureOwned = p.OwnedLures.Contains(lure),
                ConditionLabel = label,
                RollsPerCatch = lure == Lure.Lifeblood ? e.LifebloodRollsPerCatch(spot.Group) : null,
                Calculating = odds == null,
                Rows = new List<PanelRow>(),
            };
            if (odds == null) return sec;

            var rows = new List<PanelRow>();
            double other = 0;
            foreach (var kv in odds)
            {
                var rb = e.Data.Reelbugs[kv.Key];
                if (rb.IsSpecies)
                    rows.Add(new PanelRow { Kind = RowKind.Species, ReelbugId = kv.Key, Name = rb.Name ?? kv.Key, Probability = kv.Value, Caught = p.IsCaught(rb) });
                else
                    other += kv.Value;
            }
            var ordered = rows.Where(r => r.Probability > 0)
                .OrderBy(r => r.Caught).ThenByDescending(r => r.Probability).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();

            double oneOff = 0;
            PanelRow oneOffRow = null;
            if (lure != Lure.Lifeblood && pending && spot.OneOff != null && e.Data.Groups.TryGetValue(spot.OneOff.Group, out var oneEntries))
            {
                oneOff = e.OneOffChance(spot).Value;
                string id = oneEntries[0].Reelbug;
                oneOffRow = new PanelRow { Kind = RowKind.OneOff, ReelbugId = id, Name = e.Data.Reelbugs[id].Name ?? id, Probability = oneOff };
            }
            double junk = other - oneOff;
            if (junk > 1e-12) ordered.Add(new PanelRow { Kind = RowKind.Junk, Name = "Junk", Probability = junk });
            if (oneOffRow != null && oneOff > 0) ordered.Add(oneOffRow);
            sec.Rows = ordered;
            return sec;
        }

        /// <summary>Corpse Splash bite stock: Large Pool (width over 30) never depletes; otherwise
        /// round(clamp(width, 5, 100) x 0.675 - 1) bites usable per bench rest.</summary>
        public static string FormatStock(float? poolWidth)
        {
            if (poolWidth == null) return null;
            double w = Math.Min(Math.Max(poolWidth.Value, 5.0), 100.0);
            if (w > 30) return "never depletes";
            return $"about {Math.Round(Math.Max(w * 0.675 - 1, 0), MidpointRounding.AwayFromZero)} bites per bench rest";
        }

        /// <summary>"PHARLOOM_BAY" -> "Pharloom Bay".</summary>
        public static string TitleCase(string mapZone)
        {
            if (string.IsNullOrEmpty(mapZone)) return "";
            return string.Join(" ", mapZone.Split('_').Where(w => w.Length > 0)
                .Select(w => w.Substring(0, 1).ToUpperInvariant() + w.Substring(1).ToLowerInvariant()));
        }

        private static void AddStale(List<string> footer, string staleWarning)
        {
            if (staleWarning != null) footer.Add(staleWarning);
        }
    }
}
