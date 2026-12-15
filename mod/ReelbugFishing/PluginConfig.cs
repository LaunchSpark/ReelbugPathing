using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace ReelbugFishing
{
    internal class PluginConfig
    {
        public readonly ConfigEntry<bool> Enabled;
        public readonly ConfigEntry<Key> ToggleKey;
        public readonly ConfigEntry<bool> AddToSuperCycle;
        public readonly ConfigEntry<bool> ShowUnreachableSpots;
        public readonly ConfigEntry<bool> TestIgnoreCaught;
        public readonly ConfigEntry<bool> DebugCommands;

        public PluginConfig(ConfigFile cfg)
        {
            Enabled = cfg.Bind("General", "Enabled", true, "Turn the fishing mode on or off.");
            ToggleKey = cfg.Bind("General", "ToggleKey", Key.F, "Keyboard key that toggles fishing mode in the zoomed-in map.");
            AddToSuperCycle = cfg.Bind("General", "AddToSuperCycle", true,
                "Add Fishing as a fourth step of the map's pin cycle (the Needolin key, D by default): None -> Fishing -> Pins and key.");
            ShowUnreachableSpots = cfg.Bind("General", "ShowUnreachableSpots", false,
                "Developer view: show player-confirmed unreachable fishing spots as dull markers with their notes.");
            TestIgnoreCaught = cfg.Bind("Testing", "TestIgnoreCaught", false,
                "Testing only: the fishing map treats every species as uncaught, so markers light up as for a new save. "
                + "Your save is never changed.");
            DebugCommands = cfg.Bind("Testing", "DebugCommands", false,
                "Developer only: run test commands from BepInEx/reelbug_debug/cmd.txt (key presses, waits, screenshots, "
                + "state dumps). While on, the game keeps running and reading input in the background.");
        }
    }
}
