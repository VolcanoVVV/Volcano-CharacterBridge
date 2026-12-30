"""Verify native-scale portrait triplets before placing them in local role packages."""
import argparse
import zipfile
import zlib
from pathlib import Path

from Prepare import ROLES, bundles, check_path, digest, require

PORTRAITS = "BepInEx/plugins/CharacterBridge/Portraits/"
SLOTS = ("head.png", "top.png", "bottom.png")
HEADER = bytes.fromhex("89504E470D0A1A0A0000000D4948445200000200000002000806000000")


def checked_cards(directory, role, avatar):
    i = role["id"]
    stem = i.lower()
    folder = check_path(directory / ("volcano_" + stem))
    require({file.name for file in folder.iterdir()} == {*SLOTS, "cards.txt"}, "Unexpected card set " + i)
    crc = 0
    with check_path(avatar).open("rb") as stream:
        while chunk := stream.read(1 << 20):
            crc = zlib.crc32(chunk, crc)
    rows = [f"CB1 {stem} {crc:08X}"]
    sprites = {}
    for name in SLOTS:
        file = check_path(folder / name)
        require(file.is_file() and 100 < file.stat().st_size <= 2 * 1024 * 1024, "Invalid sprite size " + str(file))
        with file.open("rb") as stream:
            require(stream.read(len(HEADER)) == HEADER, "Expected square RGBA sprite " + str(file))
        sprites[name] = digest(file)
        rows.append(sprites[name].upper() + "  " + name)
    require(len(set(sprites.values())) == 3, "Repeated slot image " + i)
    index = check_path(folder / "cards.txt")
    require(index.read_bytes() == ("\n".join(rows) + "\n").encode("ascii"), "Stale preview or avatar " + i)
    sprites[index.name] = digest(index)
    return {PORTRAITS + folder.name + "/" + name: (folder / name, sha) for name, sha in sprites.items()}


def attach(export):
    for role in ROLES:
        i = role["id"]
        archive = check_path(export / "Archives" / (i + ".zip"))
        avatar = export / "Roles" / i / bundles(role)["avatar"]
        cards = checked_cards(export / "Portraits", role, avatar)
        # Only newly generated SDK archives, before their first manifest and
        # registration test. Never append to, or alter, a published package.
        require(not (archive.parent / "SHA256SUMS.txt").exists(), "Archive already sealed")
        with zipfile.ZipFile(archive, "a", compression=zipfile.ZIP_DEFLATED) as dest:
            require(not any(k.startswith(PORTRAITS) for k in dest.namelist()), "Portraits already present " + i)
            for name, (file, _) in cards.items():
                dest.write(file, name)
        print("CARD ARCHIVE PASS", i, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path)
    path = check_path(parser.parse_args().export)
    require(path.name.startswith("RoleExport-") and path.parent.name == "Build", "Use a fresh role export")
    attach(path)
