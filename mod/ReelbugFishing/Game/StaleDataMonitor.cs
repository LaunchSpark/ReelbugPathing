using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ReelbugFishing.Core;
using UnityEngine;

namespace ReelbugFishing.Game
{
    /// <summary>Compares the snapshot with the ReelbugGroups the game has loaded and with the Unity version.</summary>
    internal static class StaleDataMonitor
    {
        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static readonly FieldInfo EntriesField = typeof(ReelbugGroup).GetField("reelbugGroup", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>Null, or the footer text when the data looks out of date.</summary>
        public static string Warning { get; private set; }

        public static void Check()
        {
            bool stale = false;
            if (StaleCheck.VersionDiffers(Plugin.Data.Meta, Application.unityVersion, null))
            {
                stale = true;
                LogOnce("version", $"Unity {Application.unityVersion}, snapshot exported from {Plugin.Data.Meta.UnityVersion}");
            }
            foreach (var g in Resources.FindObjectsOfTypeAll<ReelbugGroup>())
            {
                if (!Plugin.Data.Groups.TryGetValue(g.name, out var snap)) continue;
                var live = ReadEntries(g);
                if (live == null) continue;
                var diffs = StaleCheck.Compare(snap, live);
                if (diffs.Count == 0) continue;
                stale = true;
                LogOnce(g.name, $"group '{g.name}': {string.Join("; ", diffs)}");
            }
            Warning = stale ? StaleCheck.Warning : null;
        }

        private static List<(string, float)> ReadEntries(ReelbugGroup g)
        {
            if (!(EntriesField?.GetValue(g) is IEnumerable arr)) return null;
            var list = new List<(string, float)>();
            foreach (var e in arr)
            {
                var t = e.GetType();
                var rb = t.GetField("Reelbug")?.GetValue(e) as UnityEngine.Object;
                var w = t.GetField("Probability")?.GetValue(e);
                list.Add((rb != null ? rb.name : null, w != null ? Convert.ToSingle(w) : 0f));
            }
            return list;
        }

        private static void LogOnce(string key, string msg)
        {
            if (Logged.Add(key)) Plugin.Log.LogWarning("Fishing data may be out of date: " + msg);
        }
    }
}
