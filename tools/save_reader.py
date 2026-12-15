"""Read caught reelbugs from a Silksong PC save (userN.dat).

Format: .NET BinaryFormatter string record (22-byte header + 7-bit length prefix) holding
base64(AES-256-ECB(JSON)) with the same key as TeamCherry.SharedUtils.Encryption.

Usage: python -I save_reader.py <userN.dat>   -> prints JSON {deposited: [...], inBag: {...}}
"""
import base64
import json
import sys

from Crypto.Cipher import AES

KEY = b"UKu52ePUBwetZ9wNX88o54dnfKRu0T1l"


def decode_save(raw: bytes) -> dict:
    pos = 22
    length = shift = 0
    while True:  # 7-bit encoded int
        b = raw[pos]
        pos += 1
        length |= (b & 0x7F) << shift
        shift += 7
        if not b & 0x80:
            break
    dec = AES.new(KEY, AES.MODE_ECB).decrypt(base64.b64decode(raw[pos:pos + length]))
    return json.loads(dec[:-dec[-1]].decode("utf-8"))


def find_player_data(root):
    cur = root
    for _ in range(5):
        if isinstance(cur, dict) and isinstance(cur.get("playerData"), dict):
            return cur["playerData"]
        if isinstance(cur, dict) and "saveGameData" in cur:
            cur = cur["saveGameData"]
            if isinstance(cur, str):
                cur = json.loads(cur)
            continue
        break
    raise ValueError("playerData not found")


def caught_reelbugs(pd: dict) -> dict:
    """Collectible item names the player has: deposited with Scratch, or carried (amount > 0)."""
    deposited, in_bag = [], {}
    rd = pd.get("ReelbugsDeposited") or {}
    for entry in rd.get("savedData", []):
        if entry.get("Data", {}).get("IsDeposited"):
            deposited.append(entry["Name"])
    coll = pd.get("Collectables") or {}
    for entry in coll.get("savedData", []):
        amt = entry.get("Data", {}).get("Amount", 0)
        if amt > 0:
            in_bag[entry["Name"]] = amt
    return {"deposited": sorted(deposited), "inBag": in_bag,
            "linecasterToolState": pd.get("LinecasterToolState"),
            "ownedLures": ["Basic"] + (["Lava"] if pd.get("hasLavaLure") else [])
                          + (["Lifeblood"] if pd.get("HasLocketLure") else [])}


def persistent_bools(root: dict) -> dict:
    """SceneData persistent bools {(SceneName, ID): Value} (semi-persistent ones are never saved)."""
    pb = (root.get("sceneData") or {}).get("persistentBools") or {}
    return {(e["SceneName"], e["ID"]): bool(e["Value"]) for e in pb.get("serializedList", [])}


if __name__ == "__main__":
    pd = find_player_data(decode_save(open(sys.argv[1], "rb").read()))
    print(json.dumps(caught_reelbugs(pd), indent=1))
