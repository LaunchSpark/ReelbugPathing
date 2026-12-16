"""Where a spot's marker goes inside its room."""
from pathlib import Path
import sys

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from export_mod_snapshot import anchor, water_x


def src(cx, width, scale=1.0, y=2.0):
    # pos + colliderOffset * scale = cx; collider width * scale = width
    return {"pos": [cx - 10.0 * scale, y], "colliderOffset": [10.0, 0.0], "scale": [scale, 1.0],
            "colliderSize": [width / scale, 4.0]}


def test_water_inside_the_room_keeps_its_centre():
    assert anchor(src(300.0, 100.0), [630, 198]) == [300.0, 2.0]


def test_open_sea_water_centred_left_of_the_room_moves_to_its_part_inside():
    # Gamorga's left water: centre -434, 1343 wide -> spans -1105..237; inside the room 0..237
    x, y = anchor(src(-434.4, 1343.0, scale=8.26), [630, 198])
    assert x == pytest.approx(118.6, abs=0.1)
    assert y == 2.0


def test_open_sea_water_centred_right_of_the_room_moves_to_its_part_inside():
    x, _ = anchor(src(1241.8, 1737.0, scale=8.26), [630, 198])
    assert x == pytest.approx((1241.8 - 868.5 + 630) / 2, abs=0.1)


def test_water_with_no_part_inside_the_room_is_left_where_it_is():
    assert anchor(src(141.0, 67.4), [30, 30]) == [141.0, 2.0]


def test_water_x_is_the_part_of_the_box_inside_the_room():
    lo, hi = water_x(src(-434.4, 1343.0, scale=8.26), [630, 198])
    assert lo == 0.0
    assert hi == pytest.approx(237.1, abs=0.1)


def test_water_x_of_water_wholly_inside_is_the_box():
    assert water_x(src(300.0, 100.0), [630, 198]) == [250.0, 350.0]


def test_water_x_of_water_outside_the_room_is_none():
    assert water_x(src(141.0, 67.4), [30, 30]) is None
