"""Shared UV layout. Positions run from bottom left, in texture coordinates."""

from pathlib import Path
import json

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUT = ROOT / ".artifacts/wardrobe/PeriodInfantry"
rows = json.loads((HERE / "styles.json").read_text("utf8"))
tiles = dict(
    front=(0, 0.40, 0.50, 1),
    back=(0.50, 0.40, 0.77, 1),
    arm=(0.77, 0.40, 1, 1),
    legs=(0, 0, 0.26, 0.40),
    shell=(0.26, 0, 0.45, 0.40),
    band=(0.45, 0.20, 0.61, 0.40),
    leather=(0.45, 0, 0.61, 0.20),
    pouch=(0.61, 0, 0.82, 0.25),
    belt=(0.61, 0.25, 0.82, 0.40),
    device=(0.82, 0, 1, 0.22),
    brass=(0.82, 0.22, 0.90, 0.40),
    black=(0.90, 0.22, 1, 0.40),
)


def uv(tile, u, v):
    a, b, c, d = tiles[tile]
    return (
        a + (c - a) * max(0.013, min(0.987, u)),
        b + (d - b) * max(0.013, min(0.987, v)),
    )
