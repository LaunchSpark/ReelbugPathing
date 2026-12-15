namespace ReelbugFishing.Core
{
    public enum SuperAction
    {
        RunOriginal,
        EnterFishing,
        ExitFishing,
    }

    /// <summary>Fishing as a fourth step of the zoomed map's S/Super cycle
    /// (MapPin.PinVisibilityStates: 0 PinsAndKey, 1 Pins, 2 None): None -> Fishing -> PinsAndKey.
    /// The persisted state stays None while fishing; leaving fishing runs the game's own None -> PinsAndKey step.</summary>
    public static class SuperCycle
    {
        public const int StateNone = 2;

        public static SuperAction Decide(int persistedState, bool fishingActive, bool addToCycle)
        {
            if (fishingActive) return SuperAction.ExitFishing;
            if (persistedState == StateNone && addToCycle) return SuperAction.EnterFishing;
            return SuperAction.RunOriginal;
        }
    }
}
