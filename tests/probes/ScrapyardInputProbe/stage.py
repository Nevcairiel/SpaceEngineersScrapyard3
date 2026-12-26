"""Assemble the passive probe and optionally clone the designated Creative test save."""
import argparse
import hashlib
from pathlib import Path
import shutil
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
CORE = HERE.parents[2] / "mods/ScrapyardCore"
MOD = "SY11InputProbe"
WORLD = "SY11 Input Local"
BASE = "SY11 Motion Local"
SCRIPT = "Data/Scripts/ScrapyardInputProbe/InputSession.cs"
ASSETS = ("Data/Authoring/SYAuthoringTool.sbc", "Data/Authoring/SYAuthoringToolAnimation.sbc",
          "Models/SYMeter.mwm",
          "Textures/SYMeter.dds", "Textures/SYMeter_add.dds",
          "Textures/SYMeter_cm.dds", "Textures/SYMeter_ng.dds")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def reparse(path):
    return path.is_symlink() or bool(getattr(path.lstat(), "st_file_attributes", 0) & 1024)


def config(data, name, core):
    xml = ET.fromstring(data)
    for field, value in (("SessionName", name), ("Settings/GameMode", "Creative"),
                         ("Settings/OnlineMode", "OFFLINE"), ("Settings/AutoSaveInMinutes", "0"),
                         ("Settings/EnableCopyPaste", "true")):
        require(xml.findtext(field) == value, "Unexpected " + field)
    mods = xml.findall("Mods/ModItem")
    require([m.findtext("Name") for m in mods] == [core, "SY11MotionExample"], "Unexpected mod list")
    require(all(m.findtext("PublishedFileId", "0") == "0" for m in mods), "Expected local mods")


def clone(source, target):
    require(source.name == BASE and source.is_dir() and not reparse(source), "Expected offline test save")
    configs = {}
    for file in ("Sandbox.sbc", "Sandbox_config.sbc"):
        path = source / file
        require(not reparse(path), "Unexpected config link")
        data = path.read_bytes()
        config(data, BASE, "SY11MotionCore")
        if file == "Sandbox.sbc":
            require(b'SYAuthoringTool' in data, "Missing meter slot")
        data = data.replace(b"<SessionName>SY11 Motion Local</SessionName>",
                            b"<SessionName>SY11 Input Local</SessionName>")
        data = data.replace(b'FriendlyName="SY11MotionCore"', b'FriendlyName="SY11InputProbe"')
        data = data.replace(b"<Name>SY11MotionCore</Name>", b"<Name>SY11InputProbe</Name>")
        config(data, WORLD, MOD)
        configs[file] = data
    target.mkdir()
    for path in source.iterdir():
        if path.suffix.lower() not in (".vx2", ".sbs", ".sbsb5") and path.name != "thumb.jpg":
            continue
        require(not reparse(path) and path.is_file(), "Unexpected save entry")
        shutil.copyfile(path, target / path.name)
    require((target / "SANDBOX_0_0_0_.sbs").is_file(), "Missing world sector")
    for name, data in configs.items():
        (target / name).write_bytes(data)


def stage(out, world=None):
    require(not out.resolve().is_relative_to(HERE.parents[2]), "Stage outside the checkout")
    if world:
        require(not out.resolve().is_relative_to(world.resolve()), "Stage outside the source world")
    out.mkdir(parents=True)
    for rel in (SCRIPT, *ASSETS):
        dest = out / MOD / rel
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile((HERE if rel == SCRIPT else CORE) / rel, dest)
    if world:
        clone(world, out / WORLD)
    rows = [hashlib.sha256(p.read_bytes()).hexdigest() + "  " + p.relative_to(out).as_posix()
            for p in sorted(out.rglob("*")) if p.is_file()]
    (out / "files.sha256").write_text("\n".join(rows) + "\n", encoding="utf-8")
    print("Staged", len(rows), "files with local hashes.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    parser.add_argument("--world", type=Path)
    args = parser.parse_args()
    stage(args.out, args.world)
