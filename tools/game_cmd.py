"""Send test commands to the running game through the Reelbug Fishing debug channel.

Needs Testing.DebugCommands = true in the plugin config. Commands are read from the arguments or
from stdin, one per line (see mod/ReelbugFishing/Testing/DebugCommands.cs). Prints the batch's
results and returns when the game reports END, or after --timeout seconds.

    python tools/game_cmd.py "state" "key F" "wait 0.5" "shot fishing_on" "state"
"""
import argparse
import os
import sys
import time

DEFAULT_DIR = os.path.join(os.environ.get("APPDATA", ""), "Thunderstore Mod Manager", "DataFolder",
                           "HollowKnightSilksong", "profiles", "ReelbugFishing", "BepInEx", "reelbug_debug")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("commands", nargs="*", help="commands; read from stdin when none are given")
    ap.add_argument("--dir", default=DEFAULT_DIR)
    ap.add_argument("--timeout", type=float, default=60)
    args = ap.parse_args()
    cmds = args.commands or [l.rstrip("\n") for l in sys.stdin]
    out = os.path.join(args.dir, "out.txt")
    start = os.path.getsize(out) if os.path.exists(out) else 0
    tmp = os.path.join(args.dir, "cmd.tmp")
    with open(tmp, "w", encoding="ascii") as f:
        f.write("\n".join(cmds) + "\n")
    os.replace(tmp, os.path.join(args.dir, "cmd.txt"))
    deadline = time.time() + args.timeout
    pos = start
    while time.time() < deadline:
        if os.path.exists(out) and os.path.getsize(out) > pos:
            with open(out, encoding="utf-8", errors="replace") as f:
                f.seek(pos)
                chunk = f.read()
                pos = f.tell()
            sys.stdout.write(chunk.encode("ascii", "replace").decode("ascii"))
            sys.stdout.flush()
            if any(l.split(" ", 2)[1:2] == ["END"] for l in chunk.splitlines()):
                return 0
        time.sleep(0.2)
    print("TIMEOUT: no END from the game (is it running with DebugCommands on?)")
    return 1


if __name__ == "__main__":
    sys.exit(main())
