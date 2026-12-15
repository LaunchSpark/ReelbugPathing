"""Launch Silksong with the ReelbugFishing mod profile and wait for the debug channel.

Starts the game exe with the Doorstop arguments the mod manager uses, so BepInEx loads from the
profile, then waits until the plugin's debug channel writes READY (needs Testing.DebugCommands =
true in the plugin config). With --restart, running game processes are stopped first. With --build,
the mod is built (and so deployed) after the game has stopped, while its DLLs are not locked.

    python tools/game_launch.py --restart --build
"""
import argparse
import os
import subprocess
import sys
import time

GAME_DIR = r"D:\SteamLibrary\steamapps\common\Hollow Knight Silksong"
PROFILE = os.path.join(os.environ.get("APPDATA", ""), "Thunderstore Mod Manager", "DataFolder",
                       "HollowKnightSilksong", "profiles", "ReelbugFishing")
EXE = "Hollow Knight Silksong.exe"


def running():
    out = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {EXE}", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True).stdout
    return [line.split('","')[1] for line in out.splitlines() if line.startswith(f'"{EXE}"')]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--restart", action="store_true", help="stop running game processes first")
    ap.add_argument("--build", action="store_true", help="dotnet build the mod (deploys it) before launching")
    ap.add_argument("--game-dir", default=GAME_DIR)
    ap.add_argument("--profile", default=PROFILE)
    ap.add_argument("--timeout", type=float, default=90)
    args = ap.parse_args()

    pids = running()
    if pids and not args.restart:
        print(f"Game already running (pids {', '.join(pids)}); use --restart to stop it first.")
        return 1
    for pid in pids:
        subprocess.run(["taskkill", "/PID", pid, "/F"], capture_output=True)
    deadline = time.time() + 15
    while running() and time.time() < deadline:
        time.sleep(0.5)
    if running():
        print("Could not stop the old game process.")
        return 1

    if args.build:
        repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        r = subprocess.run(["dotnet", "build", os.path.join(repo, "mod", "ReelbugFishing.sln")],
                           capture_output=True, text=True)
        lines = [l for l in r.stdout.splitlines() if " error " in l or "MSB30" in l or "Deployed" in l]
        print("\n".join(lines) or "build: no deploy needed")
        if r.returncode != 0:
            print("Build failed; game not started.")
            return 1

    out = os.path.join(args.profile, "BepInEx", "reelbug_debug", "out.txt")
    start = os.path.getsize(out) if os.path.exists(out) else 0
    preloader = os.path.join(args.profile, "BepInEx", "core", "BepInEx.Preloader.dll")
    subprocess.Popen([os.path.join(args.game_dir, EXE), "--doorstop-enabled", "true",
                      "--doorstop-target-assembly", preloader], cwd=args.game_dir)
    deadline = time.time() + args.timeout
    while time.time() < deadline:
        if os.path.exists(out) and os.path.getsize(out) > start:
            with open(out, encoding="utf-8", errors="replace") as f:
                f.seek(start)
                if "READY" in f.read():
                    print("Game started; debug channel READY.")
                    return 0
        time.sleep(0.5)
    print("Game started, but no READY from the debug channel (is Testing.DebugCommands on?).")
    return 1


if __name__ == "__main__":
    sys.exit(main())
