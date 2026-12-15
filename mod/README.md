# Reelbug Fishing (Silksong mod)

A BepInEx 5 plugin that adds a fishing mode to the zoomed-in inventory map. Design:
[docs/superpowers/specs/2026-12-15-map-fishing-mode-design.md](../docs/superpowers/specs/2026-12-15-map-fishing-mode-design.md).

## Profile setup (once)

1. In Thunderstore Mod Manager, select Hollow Knight: Silksong and create a profile named `ReelbugFishing`.
2. Install `silksong_modding-BepInExPack_Silksong` 1.0.3 (BepInEx 5.4.23.4). The older
   `BepInEx-BepInExPack_Silksong` listing is deprecated.
3. Start modded once so BepInEx creates its folders.

The profile lives at:

```
%APPDATA%\Thunderstore Mod Manager\DataFolder\HollowKnightSilksong\profiles\ReelbugFishing
```

## Build and deploy

```
dotnet build mod/ReelbugFishing.sln
```

The build references `BepInEx.dll` and `0Harmony.dll` from the profile's `BepInEx\core` and the game's
assemblies from the install (never copied or committed). After building it copies `ReelbugFishing*.dll`
to the profile's `BepInEx\plugins\ReelbugFishing\`. Override the paths if yours differ:

```
dotnet build mod/ReelbugFishing.sln -p:SilksongDir="D:\...\Hollow Knight Silksong" -p:ProfileDir="C:\...\profiles\ReelbugFishing"
```

Then use "Start modded" in the mod manager. The plugin logs to `<profile>\BepInEx\LogOutput.log`.

## Notes

- Target framework: `netstandard2.1` (loads under BepInEx 5 on the game's Unity 6 Mono runtime).
- The game ships `Newtonsoft.Json.dll` 13.0.0.0; the odds library compiles against Newtonsoft.Json 13 and
  uses the game's copy at runtime.
