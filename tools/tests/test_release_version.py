"""The plugin, the Thunderstore package and the changelog name the same version."""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]


def test_versions_agree():
    plugin = re.search(r'Version = "([^"]+)"', (ROOT / "mod/ReelbugFishing/Plugin.cs").read_text(encoding="utf-8")).group(1)
    package = re.search(r'^versionNumber = "([^"]+)"', (ROOT / "mod/thunderstore/thunderstore.toml").read_text(encoding="utf-8"), re.M).group(1)
    changelog = re.search(r"^## (\S+)", (ROOT / "mod/thunderstore/CHANGELOG.md").read_text(encoding="utf-8"), re.M).group(1)
    assert re.fullmatch(r"\d+\.\d+\.\d+", package), "Thunderstore needs Major.Minor.Patch"
    assert plugin == package == changelog
