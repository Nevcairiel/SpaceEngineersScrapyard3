#!/usr/bin/env python3
"""Makes the world that Check-Content.ps1 -Steps tour saved into one to play and look at.

    python tools/Stage-Tour.py <output folder of the check> "<folder>/SY Tour"

The saved world has no character of a player. This puts the one of the test world into it, in
the air before the first row, and gives the world the name of its folder, Creative mode, offline, no
autosave, no trash removal, a sun that stands still behind the player, and a GPS marker at each
cluster whose description names its grids. The settings beside it switch the director off, so
that nothing else comes. The game looks for them under the world's name, so don't rename the
folder or the world. Load it once with tools/Load-World.ps1 before anyone plays it.

What else it takes is in docs/notes/testing.md, "A world for the maintainer to look at".
"""
import argparse
import copy
import datetime
import os
import re
import shutil
import sys
import xml.etree.ElementTree as ET

TEMPLATE = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "tests", "worlds", "SYTest")
SECTOR = "SANDBOX_0_0_0_.sbs"
XSI = "{http://www.w3.org/2001/XMLSchema-instance}"
# The identity of the player in the test world, whose character is taken over.
PLAYER = "144115188075855897"
SETTINGS = {"GameMode": "Creative", "EnableSpectator": "true", "EnableCopyPaste": "true", "AutoSaveInMinutes": "0",
            "TrashRemovalEnabled": "false", "EnableSunRotation": "false", "WeatherSystem": "false", "OnlineMode": "OFFLINE"}
# The first cluster of a theme is an ordinary one, and the others show what comes seldom.
FIRST_COLOUR, OTHER_COLOUR = "4294958912", "4294035829"
DIRECTOR_OFF = """<ScrapyardSettings Version="1">
  <!-- Nothing else comes while you look around. -->
  <Director><Enabled>false</Enabled></Director>
</ScrapyardSettings>
"""


def vector(text):
    return tuple(float(value) for value in text.split(","))


def moved(place, *steps):
    """The place after so many metres along each direction."""
    return tuple(place[i] + sum(metres * direction[i] for metres, direction in steps) for i in range(3))


def read_tour(path):
    """The directions of the layout, and (theme, number, place, names of the grids) of each cluster."""
    with open(path, encoding="utf-8-sig") as file:
        lines = file.read().splitlines()
    up, _, looks = (vector(text) for text in re.findall(r"\(([^)]*)\)", lines[1]))
    clusters, theme = [], ""
    for line in lines[2:]:
        if found := re.match(r"Theme (.+)$", line):
            theme = found[1]
        elif found := re.match(r"  (\d+): seed \d+ at \(([^)]*)\), radius", line):
            clusters.append((theme, int(found[1]), vector(found[2]), []))
        elif found := re.match(r"    [^:]*: (.*)$", line):
            clusters[-1][3].append(found[1].replace("(NPC-SY) ", ""))
    return up, looks, clusters


def write(tree, path):
    data = ET.tostring(tree.getroot(), encoding="utf-8", xml_declaration=True)
    # The game writes both, and ElementTree only those in use.
    if b"xmlns:xsd=" not in data:
        data = data.replace(b" xmlns:xsi=", b' xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi=', 1)
    with open(path, "wb") as file:
        file.write(data)


def set_vector(element, value):
    for name, number in zip("xyz", value):
        element.set(name, repr(number))


def is_a(entity, kind):
    return entity.get(XSI + "type") == "MyObjectBuilder_" + kind


def character(place, looks, up):
    """The character of the test world, out of its cockpit and with the jetpack on."""
    entities = ET.parse(os.path.join(TEMPLATE, SECTOR)).getroot().iter("MyObjectBuilder_EntityBase")
    found = copy.deepcopy(next(entity for entity in entities if is_a(entity, "Character")))
    at = found.find("PositionAndOrientation")
    for tag, value in (("Position", place), ("Forward", looks), ("Up", up)):
        set_vector(at.find(tag), value)
    # Else the game takes the direction from here.
    for parent, tag in [(at, "Orientation")] + [(found, tag) for tag in (
            "MovementState", "LocalPositionAndOrientation", "Name", "UsingLadder", "UsingLadderInfo", "IsPersistenceCharacter")]:
        old = parent.find(tag)
        if old is not None:
            parent.remove(old)
    found.find("JetpackEnabled").text = "true"
    return found


def take_control(root, body):
    """The player of the test world gets the character with this entity id."""
    for tag, value in (("CameraController", "Entity"), ("CameraEntity", body), ("ControlledObject", body)):
        element = root.find(tag)
        if element is None:
            element = ET.Element(tag)
            root.insert(4, element)
        element.text = value
    player = next(item for item in root.findall("AllPlayersData/dictionary/item") if item.findtext("Value/IdentityId") == PLAYER)
    player.find("Value/Connected").text = "true"
    player.find("Value/ForceRealPlayer").text = "true"
    controlled = root.find("ControlledEntities/dictionary")
    controlled.clear()
    item = ET.SubElement(controlled, "item")
    ET.SubElement(item, "Key").text = body
    key = copy.deepcopy(player.find("Key"))
    key.tag = "Value"
    item.append(key)
    identity = next(one for one in root.findall("Identities/MyObjectBuilder_Identity") if one.findtext("IdentityId") == PLAYER)
    identity.find("CharacterEntityId").text = body
    ET.SubElement(identity.find("SavedCharacters"), "long").text = body


def add_markers(root, clusters):
    entries = next(item for item in root.findall("Gps/dictionary/item") if item.findtext("Key") == PLAYER).find("Value/Entries")
    entries.clear()
    rows = list(dict.fromkeys(cluster[0] for cluster in clusters))
    for theme, number, place, grids in clusters:
        entry = ET.SubElement(entries, "Entry")
        ET.SubElement(entry, "name").text = "%02d-%d %s" % (1 + rows.index(theme), number, theme)
        ET.SubElement(entry, "description").text = ", ".join(grids)
        coords = ET.SubElement(entry, "coords")
        # 15 m up from the planet's centre, which is near the origin.
        height = sum(value * value for value in place) ** .5
        for name, value in zip("XYZ", place):
            ET.SubElement(coords, name).text = repr(value + 15 * value / height)
        for tag, value in (("isFinal", "true"), ("showOnHud", "true"), ("alwaysVisible", "false")):
            ET.SubElement(entry, tag).text = value
        colour = ET.SubElement(entry, "color")
        ET.SubElement(colour, "PackedValue").text = FIRST_COLOUR if number == 1 else OTHER_COLOUR


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("check", help="the output folder of the check, with Tour.txt and the folder Tour")
    parser.add_argument("target", help="the folder of the world to make, named like the world; it must not exist yet")
    args = parser.parse_args()
    title = os.path.basename(os.path.abspath(args.target))
    if os.path.exists(args.target):
        parser.error("there is something already: " + args.target)
    ET.register_namespace("xsi", XSI[1:-1])
    ET.register_namespace("xsd", "http://www.w3.org/2001/XMLSchema")

    up, looks, clusters = read_tour(os.path.join(args.check, "Tour.txt"))
    saved = os.path.join(args.check, "Tour")
    os.makedirs(args.target)
    for name in os.listdir(saved):
        if name.endswith((".vx2", ".sbs", ".sbc")):
            shutil.copyfile(os.path.join(saved, name), os.path.join(args.target, name))

    sector = ET.parse(os.path.join(args.target, SECTOR))
    entities = sector.getroot().find("SectorObjects")
    body = character(moved(clusters[0][2], (-60, looks), (25, up)), looks, up)
    body_id = body.findtext("EntityId")
    if any(entity.findtext("EntityId") == body_id for entity in entities):
        sys.exit("the saved world already has the character")
    entities.append(body)
    write(sector, os.path.join(args.target, SECTOR))

    for name in ("Sandbox.sbc", "Sandbox_config.sbc"):
        tree = ET.parse(os.path.join(args.target, name))
        root = tree.getroot()
        root.find("SessionName").text = title
        root.find("LastSaveTime").text = datetime.datetime.now().astimezone().isoformat()
        for key, value in SETTINGS.items():
            root.find("Settings/" + key).text = value
        if name == "Sandbox.sbc":
            take_control(root, body_id)
            # High up behind whoever looks along the rows.
            set_vector(next(root.iter("SunDirectionNormalized")), tuple(.8 * u - .6 * l for u, l in zip(up, looks)))
            add_markers(root, clusters)
            print("mods:", ", ".join(mod.findtext("Name") for mod in root.findall("Mods/ModItem")))
        write(tree, os.path.join(args.target, name))

    settings = os.path.join(args.target, "Storage", "ScrapyardCore_Scrapyard")
    os.makedirs(settings)
    with open(os.path.join(settings, "ScrapyardSettings.xml"), "w", encoding="utf-8", newline="\n") as file:
        file.write(DIRECTOR_OFF)
    print("%d clusters, %d grids" % (len(clusters), sum(is_a(entity, "CubeGrid") for entity in entities)))


if __name__ == "__main__":
    main()
