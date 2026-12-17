using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace ReelbugFishing.Core
{
    /// <summary>The data exported by tools/export_mod_snapshot.py.</summary>
    public class Snapshot
    {
        public SnapshotMeta Meta;
        public Dictionary<string, ReelbugInfo> Reelbugs;
        public Dictionary<string, List<GroupEntry>> Groups;
        public List<Spot> Spots;

        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            Converters = { new StringEnumConverter() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
        };

        public static Snapshot Parse(string json) => JsonConvert.DeserializeObject<Snapshot>(json, Settings);
    }

    public class SnapshotMeta
    {
        public string GameBuild;
        public string UnityVersion;
        public int DataVersion;
    }

    public class ReelbugInfo
    {
        public string Name;
        public string Collectible;
        public Lure? RequiredLure;
        public string Behaviour;
        public bool IsSpecies;
    }

    public class GroupEntry
    {
        public string Reelbug;
        public float Weight;
    }

    /// <summary>One castable body of water or lava (a ReelbugSource).</summary>
    public class Spot
    {
        /// <summary>"sceneName#index", unique; stable across exports of the same game build.</summary>
        public string Key;
        /// <summary>Base scene: the map piece, tilemap and save keys this spot belongs to.</summary>
        public string Scene;
        /// <summary>The scene the source object lives in (differs from Scene for sub-scenes like _festival).</summary>
        public string SourceScene;
        public string Go;
        public string Kind;
        public string MapZone;
        public string Group;
        public bool GroupIsZoneFallback;
        public float[] Anchor;
        public float[] SceneSize;
        /// <summary>[left, right] of the water inside the room, in room coordinates; null when the box
        /// lies outside the room.</summary>
        public float[] WaterX;
        public float? PoolWidth;
        public OneOff OneOff;
        public Variant Variant;
        public Unreachable Unreachable;

        public bool IsLava => Kind == "lava";
        public bool IsReachable => Unreachable == null;
    }

    /// <summary>Player-confirmed exclusion. Text is for the developer view only.</summary>
    public class Unreachable
    {
        public string Reason;
        public string Note;
    }

    /// <summary>ReelbugSource.reelbugGroupPersistent: a one-time item, saved in a PersistentBoolItem.</summary>
    public class OneOff
    {
        public string Group;
        public float Chance;
        public string BoolId;
        public string BoolScene;
    }

    /// <summary>Alternate-state water (data/alt_states.json).</summary>
    public class Variant
    {
        public string Set;
        public string Label;
        public VariantCondition Condition;
        /// <summary>With AttachTo: this variant adds a section for this lure to the attached spot's panel.</summary>
        public Lure? Lure;
        public string AttachTo;
    }

    /// <summary>Kinds: playerDataBool, playerDataInt, sceneBool, all, not, never, unknown.</summary>
    public class VariantCondition
    {
        public string Kind;
        public string Field;
        public string Op;
        public string Scene;
        public string Id;
        [JsonProperty("equals")] public bool? EqualsValue;
        public int? Value;
        public List<VariantCondition> Conditions;
        public VariantCondition Condition;
    }
}
