using System;
using System.Collections.Generic;

namespace ReelbugFishing.Core
{
    /// <summary>Compares the snapshot with what the running game has loaded.</summary>
    public static class StaleCheck
    {
        public const string Warning = "Fishing data may be out of date: re-run the extractor";

        /// <summary>One line per difference between a snapshot group and the live ReelbugGroup entries
        /// (same order, same reelbug names, weights within 1e-6). Empty when they match.</summary>
        public static IReadOnlyList<string> Compare(IReadOnlyList<GroupEntry> snapshot, IReadOnlyList<(string Reelbug, float Weight)> live)
        {
            var diffs = new List<string>();
            if (snapshot.Count != live.Count)
                diffs.Add($"entry count {snapshot.Count} in snapshot, {live.Count} in game");
            int n = Math.Min(snapshot.Count, live.Count);
            for (int i = 0; i < n; i++)
            {
                if (snapshot[i].Reelbug != live[i].Reelbug)
                    diffs.Add($"entry {i}: {snapshot[i].Reelbug} in snapshot, {live[i].Reelbug} in game");
                else if (Math.Abs(snapshot[i].Weight - live[i].Weight) > 1e-6f)
                    diffs.Add($"entry {i} {live[i].Reelbug}: weight {snapshot[i].Weight} in snapshot, {live[i].Weight} in game");
            }
            return diffs;
        }

        /// <summary>True when the running game is not the build the snapshot was exported from
        /// (Unity version always; Steam build when known).</summary>
        public static bool VersionDiffers(SnapshotMeta meta, string unityVersion, string gameBuild) =>
            meta.UnityVersion != unityVersion || (gameBuild != null && meta.GameBuild != gameBuild);
    }
}
