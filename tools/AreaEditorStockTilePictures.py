"""Builds the pack of stock tile map pictures the in-game Area Editor draws from.

The game server's copy of the base game has its images removed, so the server cannot read the map
picture of a stock tile the way it reads one from a hak. This tool reads those pictures from an
installed game and writes them, reduced to small colour grids, to one file built into the server:

    SWLOR.Game.Server/Service/AreaEditorService/StockTilePictures.bin

Run it again only when the base game's tilesets change:

    python tools/AreaEditorStockTilePictures.py --game "<NWN install folder>" --haks SWLOR_Haks

File layout (little endian): "SWTP", version (1 byte), colours per side (1 byte), picture count (4 bytes),
unpacked length (4 bytes), then a zlib stream holding every name (1 length byte + ASCII, sorted)
followed by every picture (side x side x 3 bytes of RGB, rows from the top).
"""
import argparse
import io
import re
import struct
import zlib
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent

SIDE = 16
# Colours keep their five high bits: no visible loss at this size, and the file packs to under half.
COLOUR_MASK = 0xF8
IMAGE_LINE = re.compile(r"(?im)^\s*ImageMap2D\s*=\s*(\S+)")
OUTPUT = ROOT / "SWLOR.Game.Server/Service/AreaEditorService/StockTilePictures.bin"


# KEY/BIF resource types this tool reads from the base game, by extension.
STOCK_TYPES = {3: "tga", 2033: "dds", 2013: "set"}


def read_key(path):
    """(resource name with extension, BIF path, resource index) for every STOCK_TYPES entry of a KEY file."""
    data = path.read_bytes()
    if data[:8] != b"KEY V1  ":
        raise ValueError(f"Not a KEY file: {path}")
    bif_count, key_count, file_table, key_table = struct.unpack_from("<IIII", data, 8)
    bifs = []
    for i in range(bif_count):
        _, name_offset, name_size, _ = struct.unpack_from("<IIHH", data, file_table + i * 12)
        relative = data[name_offset:name_offset + name_size].rstrip(b"\0").decode("ascii").replace("\\", "/")
        bifs.append(path.parent.parent / relative)
    for i in range(key_count):
        resref, restype, resource_id = struct.unpack_from("<16sHI", data, key_table + i * 22)
        extension = STOCK_TYPES.get(restype)
        if extension:
            stem = resref.rstrip(b"\0").decode("ascii").lower()
            yield f"{stem}.{extension}", bifs[resource_id >> 20], resource_id & 0xFFFFF


class StockResources:
    """The base game's KEY/BIF resources, by lower-case file name."""

    def __init__(self, game):
        self.entries = {}
        self.tables = {}
        for key in sorted((Path(game) / "data").glob("*.key")):
            for name, bif, index in read_key(key):
                self.entries[name] = (str(bif), index)
        if not self.entries:
            raise ValueError(f"No installed NWN KEY/BIF resources found under {game}")

    def names(self, extension):
        return [name for name in self.entries if name.endswith(extension)]

    def read(self, name):
        entry = self.entries.get(name)
        if entry is None:
            return None
        path, index = entry
        with open(path, "rb") as stream:
            if path not in self.tables:
                header = stream.read(20)
                if header[:8] != b"BIFFV1  ":
                    raise ValueError(f"Invalid BIF: {path}")
                count, _, offset = struct.unpack_from("<III", header, 8)
                stream.seek(offset)
                table = stream.read(count * 16)
                self.tables[path] = {
                    resource_id & 0xFFFFF: (start, size)
                    for resource_id, start, size, _ in struct.iter_unpack("<IIII", table)
                }
            start, size = self.tables[path][index]
            stream.seek(start)
            return stream.read(size)


def image_names(text):
    return {match.group(1).strip().lower() for match in IMAGE_LINE.finditer(text)}


def hak_files(haks):
    """Lower-case names of every file in the hak folders: the server reads those itself."""
    if haks is None or not Path(haks).is_dir():
        return set(), []
    names = set()
    sets = []
    for file in Path(haks).glob("*/*"):
        if file.is_file():
            names.add(file.name.lower())
            if file.suffix.lower() == ".set":
                sets.append(file)
    return names, sets


def build(game, haks):
    stock = StockResources(game)
    hak_names, hak_sets = hak_files(haks)

    wanted = set()
    for name in stock.names(".set"):
        wanted |= image_names(stock.read(name).decode("latin1"))
    for file in hak_sets:
        wanted |= image_names(file.read_bytes().decode("latin1"))

    pictures = {}
    skipped = []
    for name in sorted(wanted):
        if not re.fullmatch(r"[a-z0-9_\-]{1,16}", name):
            continue
        if name + ".tga" in hak_names or name + ".dds" in hak_names:
            continue
        data = stock.read(name + ".tga")
        if data is None:
            # A stock .dds map picture would need the BioWare DDS reader; the base game has none.
            if stock.read(name + ".dds") is not None:
                skipped.append(name)
            continue
        try:
            image = Image.open(io.BytesIO(data)).convert("RGB")
        except Exception:
            skipped.append(name)
            continue
        pixels = image.resize((SIDE, SIDE), Image.BOX).tobytes()
        pictures[name] = bytes(value & COLOUR_MASK for value in pixels)
    return pictures, skipped


def pack(pictures):
    names = sorted(pictures)
    body = bytearray()
    for name in names:
        encoded = name.encode("ascii")
        body.append(len(encoded))
        body += encoded
    for name in names:
        body += pictures[name]
    header = b"SWTP" + bytes([1, SIDE]) + struct.pack("<ii", len(names), len(body))
    return header + zlib.compress(bytes(body), 9)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--game", type=Path, required=True, help="Installed Neverwinter Nights: Enhanced Edition folder")
    parser.add_argument("--haks", type=Path, default=ROOT / "SWLOR_Haks",
                        help="Hak source folders; their tilesets are read and their own images left out")
    parser.add_argument("--output", type=Path, default=OUTPUT)
    args = parser.parse_args()

    pictures, skipped = build(args.game, args.haks)
    data = pack(pictures)
    args.output.write_bytes(data)
    print(f"{len(pictures)} pictures, {len(data)} bytes -> {args.output}")
    if skipped:
        print(f"{len(skipped)} unreadable: {', '.join(skipped[:20])}")


if __name__ == "__main__":
    main()
