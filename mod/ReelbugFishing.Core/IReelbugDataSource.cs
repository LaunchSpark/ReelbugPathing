using System.Collections.Generic;

namespace ReelbugFishing.Core
{
    /// <summary>Where spots, catch tables and reelbugs come from. v1: the embedded snapshot; a runtime
    /// reader of the game's own assets can replace it later without touching the odds or the UI.</summary>
    public interface IReelbugDataSource
    {
        SnapshotMeta Meta { get; }
        IReadOnlyList<Spot> Spots { get; }
        IReadOnlyDictionary<string, List<GroupEntry>> Groups { get; }
        IReadOnlyDictionary<string, ReelbugInfo> Reelbugs { get; }
    }

    public class EmbeddedSnapshotSource : IReelbugDataSource
    {
        private readonly Snapshot _snapshot;

        public EmbeddedSnapshotSource(string json)
        {
            _snapshot = Snapshot.Parse(json);
        }

        public SnapshotMeta Meta => _snapshot.Meta;
        public IReadOnlyList<Spot> Spots => _snapshot.Spots;
        public IReadOnlyDictionary<string, List<GroupEntry>> Groups => _snapshot.Groups;
        public IReadOnlyDictionary<string, ReelbugInfo> Reelbugs => _snapshot.Reelbugs;
    }
}
