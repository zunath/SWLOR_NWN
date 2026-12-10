"""Write the torsos game clients are sent for an astromech's worn Chassis Plating.

  python -B tools/AstromechPlatingTorsos.py [--haks SWLOR_Haks] [--check]

Chassis Plating carries armor torso 240 (AstromechBody.PlatingTorso) so its inventory icon is a painted chassis. No
body has a model numbered 240, and a client that has to load one draws no barrel. The server sends a worn plating
as torso 340 + the wearer's barrel design instead (AstromechBody.GetWornTorso), so this tool writes, for both genders:

- `p?r0_chest341` .. `p?r0_chest348`: the barrel models `p?r0_chest001` .. `008` under the new number. Same-length
  names, so the compiled model is the barrel's own bytes with its name replaced. It names the barrel's materials, so
  the plating's paint reaches it unchanged.
- `ip?_chest341` .. `ip?_chest348`: copies of the plating icon `ip?_chest240`, the icon a worn plating shows.
- parts_chest.2da rows 341 to 348, filled like row 240.

Run it after a barrel model or the plating icon changes, then refresh the tint rows the copies need (the same
material rows as their barrels) with `SWLOR_Haks/tools/GenerateTintMapAssets.py --refresh-model-bindings`.
AstromechSpeciesTests fails until the copies and their tint rows match.
`--check` writes nothing and exits 1 when a file is out of step.
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

PLATING_TORSO = 240
WORN_BASE = 340
DESIGNS = range(1, 9)
GENDERS = ('m', 'f')


def expected_files(haks: Path) -> dict[Path, bytes]:
    files = {}
    for gender in GENDERS:
        icon = (haks / 'sw_pt_root' / f'ip{gender}_chest{PLATING_TORSO:03d}.plt').read_bytes()
        for design in DESIGNS:
            number = WORN_BASE + design
            barrel = f'p{gender}r0_chest{design:03d}'
            worn = f'p{gender}r0_chest{number:03d}'
            model = (haks / 'sw_pt_chest' / f'{barrel}.mdl').read_bytes()
            if model.count(barrel.encode()) == 0:
                raise SystemExit(f'{barrel}.mdl does not carry its own name')
            files[haks / 'sw_pt_chest' / f'{worn}.mdl'] = model.replace(barrel.encode(), worn.encode())
            files[haks / 'sw_pt_root' / f'ip{gender}_chest{number:03d}.plt'] = icon
    return files


def parts_chest(haks: Path) -> tuple[Path, bytes, bytes]:
    """The 2DA path, its bytes, and its bytes with rows 341-348 filled like row 240."""
    path = haks / 'sw_2da' / 'parts_chest.2da'
    data = path.read_bytes()
    text = data.decode('latin-1')
    newline = '\r\n' if '\r\n' in text else '\n'
    lines = text.split(newline)
    plating = next((line for line in lines if re.match(rf'^{PLATING_TORSO}\s', line)), None)
    if plating is None:
        raise SystemExit(f'parts_chest.2da has no row {PLATING_TORSO}')
    cells = plating.split(None, 1)[1]
    for design in DESIGNS:
        number = WORN_BASE + design
        index = next((i for i, line in enumerate(lines) if re.match(rf'^{number}\s', line)), None)
        if index is None:
            raise SystemExit(f'parts_chest.2da has no row {number}')
        lines[index] = f'{number} {cells}'
    return path, data, newline.join(lines).encode('latin-1')


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('--haks', type=Path, default=Path(__file__).resolve().parents[1] / 'SWLOR_Haks')
    parser.add_argument('--check', action='store_true', help='write nothing; exit 1 when a file is out of step')
    args = parser.parse_args(argv)

    files = expected_files(args.haks)
    path, current, wanted = parts_chest(args.haks)
    files[path] = wanted
    stale = [target for target, data in files.items() if not target.exists() or target.read_bytes() != data]
    if args.check:
        for target in stale:
            print(f'out of step: {target.relative_to(args.haks)}')
        return 1 if stale else 0

    for target in stale:
        target.write_bytes(files[target])
    print(f'{len(stale)} of {len(files)} files written under {args.haks}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
