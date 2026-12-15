namespace ReelbugFishing.Core
{
    /// <summary>Reelbug.LureTypes: the Linecaster (Basic), Lava and Lifeblood (Locket) lures.</summary>
    public enum Lure
    {
        Basic,
        Lava,
        Lifeblood,
    }

    public static class LureNames
    {
        /// <summary>"Basic"/"Lava"/"Lifeblood" to a lure; null or empty means "no lure required".</summary>
        public static Lure? Parse(string s)
        {
            switch (s)
            {
                case null:
                case "":
                    return null;
                case "Basic":
                    return Lure.Basic;
                case "Lava":
                    return Lure.Lava;
                case "Lifeblood":
                    return Lure.Lifeblood;
                default:
                    throw new System.FormatException($"Unknown lure '{s}'");
            }
        }
    }
}
