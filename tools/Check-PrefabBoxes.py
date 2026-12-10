#!/usr/bin/env python3
"""Works out the footprint box of single-grid prefab files, as a second opinion.

For each file: reads the grid's blocks and the game's block sizes, turns the grid so that
its Remote Control looks forward and stands upright (a grid without one keeps its own
axes), and prints the box around the blocks as seen from the bottom centre: x to the
right, y up, -z forward, in metres.

The line it prints has the form of the "measured:" line in
mods/ScrapyardTests/Expected/PrefabMeasures.txt, so the two can be compared. The script
shares no code with the engine. It knows nothing of the content files (Up, Forward, Yaw,
Pivot, Footprint), does not handle prefabs of several grids, and always takes the first Remote
Control: where the game would ask a working cockpit first, its box is not the engine's.

    python tools/Check-PrefabBoxes.py --without-type RemoteControl --without-name DeleteThisBlock <prefab.sbc>...

--without-type and --without-name leave blocks out of the box, which stands in for the
processing rules. The game's Content\\Data folder is taken from --game-data, else from the
environment variable SCRAPYARD_GAME_DATA.
"""
import argparse
import glob
import os
import sys
import xml.etree.ElementTree as ET

XSI_TYPE = "{http://www.w3.org/2001/XMLSchema-instance}type"
PREFIX = "MyObjectBuilder_"
DIRECTIONS = {
    "Forward": (0, 0, -1), "Backward": (0, 0, 1), "Left": (-1, 0, 0),
    "Right": (1, 0, 0), "Up": (0, 1, 0), "Down": (0, -1, 0),
}


def plain(type_name):
    return type_name[len(PREFIX):] if type_name.startswith(PREFIX) else type_name


def xyz(element, default):
    """A vector written as attributes (x="1") or, as some block sizes are, as elements (<X>1</X>)."""
    if element is None:
        return default
    return tuple(int(element.get(axis) or element.findtext(axis.upper()) or 0) for axis in "xyz")


def read_block_sizes(game_data):
    """(type, subtype) -> (cube size, size in cells)"""
    sizes = {}
    for path in glob.glob(os.path.join(game_data, "CubeBlocks", "*.sbc")):
        for definition in ET.parse(path).getroot().iter("Definition"):
            block_id, cube_size = definition.find("Id"), definition.findtext("CubeSize")
            if block_id is None or cube_size is None:
                continue
            key = (plain(block_id.findtext("TypeId") or ""), block_id.findtext("SubtypeId") or "")
            size = xyz(definition.find("Size"), (1, 1, 1))
            if 0 in size:
                sys.exit("%s: the size of block %s/%s could not be read" % (path, key[0], key[1]))
            sizes[key] = (cube_size, size)
    return sizes


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def orientation(block):
    element = block.find("BlockOrientation")
    if element is None:
        return DIRECTIONS["Forward"], DIRECTIONS["Up"]
    return DIRECTIONS[element.get("Forward", "Forward")], DIRECTIONS[element.get("Up", "Up")]


def number(value):
    text = "%.3f" % value
    return "0.000" if text == "-0.000" else text


def check(path, sizes, without_types, without_names):
    try:
        root = ET.parse(path).getroot()
    except (OSError, ET.ParseError) as error:
        return None, "could not be read: %s" % error

    # Not iter(): a projector holds grids of its own further down.
    grids = root.findall("./Prefabs/Prefab/CubeGrids/CubeGrid")
    if len(grids) != 1:
        return None, "%d grids; this script handles one" % len(grids)

    grid = grids[0]
    large = grid.findtext("GridSizeEnum") == "Large"
    cell = 2.5 if large else 0.5

    forward, up = DIRECTIONS["Forward"], DIRECTIONS["Up"]
    corners, skipped = [], 0
    remote_found = False
    for block in grid.find("CubeBlocks"):
        block_type = plain(block.get(XSI_TYPE, "CubeBlock"))
        size = sizes.get((block_type, block.findtext("SubtypeName") or ""))
        if size is None or (size[0] == "Large") != large:
            skipped += 1
            continue

        block_forward, block_up = orientation(block)
        if block_type == "RemoteControl" and not remote_found:
            remote_found = True
            forward, up = block_forward, block_up

        if block_type in without_types or (block.findtext("CustomName") or "") in without_names:
            continue

        # The block's own z runs along its forward axis, its y along its up axis, its x along the third.
        third = cross(block_forward, block_up)
        cells = [abs(third[i]) * size[1][0] + abs(block_up[i]) * size[1][1] + abs(block_forward[i]) * size[1][2] for i in range(3)]
        low = [m * cell - cell / 2 for m in xyz(block.find("Min"), (0, 0, 0))]
        high = [low[i] + cells[i] * cell for i in range(3)]
        for x in (low[0], high[0]):
            for y in (low[1], high[1]):
                for z in (low[2], high[2]):
                    corners.append((x, y, z))

    if not corners:
        return None, "no block left"

    # Seen by the Remote Control: right, up, backward.
    right = cross(forward, up)
    seen = [(dot(c, right), dot(c, up), -dot(c, forward)) for c in corners]
    low = [min(c[i] for c in seen) for i in range(3)]
    high = [max(c[i] for c in seen) for i in range(3)]
    pivot = ((low[0] + high[0]) / 2, low[1], (low[2] + high[2]) / 2)
    box = "(%s) to (%s)" % (", ".join(number(low[i] - pivot[i]) for i in range(3)), ", ".join(number(high[i] - pivot[i]) for i in range(3)))
    note = "" if skipped == 0 else "   [%d blocks left out: the game's files don't have them]" % skipped
    return "measured: " + box + ("" if remote_found else "   [no Remote Control: the grid's own axes]") + note, None


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("prefabs", nargs="+", metavar="prefab.sbc")
    parser.add_argument("--game-data", default=os.environ.get("SCRAPYARD_GAME_DATA"), help="the game's Content\\Data folder")
    parser.add_argument("--without-type", action="append", default=[], metavar="T", help="leave out blocks of this type, such as RemoteControl")
    parser.add_argument("--without-name", action="append", default=[], metavar="N", help="leave out blocks with this custom name")
    arguments = parser.parse_args()

    if not arguments.game_data or not os.path.isdir(os.path.join(arguments.game_data, "CubeBlocks")):
        sys.exit("give the game's Content\\Data folder with --game-data or in SCRAPYARD_GAME_DATA")

    sizes = read_block_sizes(arguments.game_data)
    without_types = {plain(t) for t in arguments.without_type}
    failed = False
    for path in arguments.prefabs:
        line, problem = check(path, sizes, without_types, set(arguments.without_name))
        print(os.path.basename(path))
        print("  " + (line or problem))
        failed = failed or line is None

    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
