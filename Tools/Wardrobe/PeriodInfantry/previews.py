"""Create the preset and wardrobe icons from verify.csx editor captures."""

from pathlib import Path
import json
import re
import sys
from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
early = "--early" in sys.argv
collection = "EarlyInfantry" if early else "PeriodInfantry"
preview_dir = ROOT / "AgentPreview" / collection
work = preview_dir / "captures"
styles = json.loads(
    (ROOT / "Tools/Wardrobe" / collection / "styles.json").read_text("utf8")
)
expected = {
    f"{row[0]} / {race}"
    for row in styles
    for race in ("Human Male 3.0", "Human Female 3.0", "Anime Female")
}
if set((work / "verified.txt").read_text("utf8").splitlines()) != expected:
    raise RuntimeError("Run the complete editor audit before publishing thumbnails.")
dest = ROOT / "Assets/ImportedWardrobe" / collection
lanczos = Image.Resampling.LANCZOS
for key, *_ in styles:
    for fit in "MFA":
        im = Image.open(work / f"{key}{fit}-Front.png").convert("RGB")
        clear = Image.new("RGB", im.size, im.getpixel((0, 0)))
        bounds = ImageChops.difference(im, clear).getbbox()
        if (
            not bounds
            or bounds[1] > (165 if early else 125)
            or bounds[3] < 700
            or bounds[0] <= 0
        ):
            raise ValueError(f"Missing or unposed renderer: {key} {fit} {bounds}")
for key, *_ in styles:
    for part in ("Portrait", "Tunic", "Headgear", "Trousers"):
        img = Image.open(work / (key + "-" + part + ".png")).convert("RGB")
        if part == "Portrait":
            # Keep the campaign crown and tunic front inside even the smallest tile.
            img = img.crop((21, 8, 491, 478) if early else (39, 27, 473, 461))
        elif part == "Headgear":
            if not early:
                img = img.crop((16, 2, 240, 226))
        size = 256 if part == "Portrait" else 128
        img.resize((size, size), lanczos).save(
            dest / key / ((part if part == "Portrait" else part + "Preview") + ".png")
        )

shoes = "HuaiShoes/ShoesPreview.png" if early else "Boots/BootsPreview.png"
Image.open(work / "M-Boots.png").resize((128, 128), lanczos).save(dest / shoes)
names = [
    "Britain",
    "Germany",
    "United States",
    "Japan",
    "France",
    "Russia",
    "Austria-Hungary",
    "Italy",
    "Spain",
    "China · Qing",
]
if early:
    names = [
        "Qing · Huai",
        "Japan · Summer",
        "Japan",
        "Prussia",
        "France",
        "Britain · Home",
        "Britain · India",
        "United States",
        "Austria-Hungary",
        "Italy",
        "Russia · Summer",
        "Spain · Cuba",
    ]
cols = 6 if early else 5
font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 21)
small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 18)
for tag in ("Portraits", "Uniforms", "Female fit"):
    w, h = (285, 285) if tag == "Portraits" else (285, 495)
    banner = 64 if early else 51
    sheet = Image.new("RGB", (cols * w, (h + banner) * 2), (29, 40, 50))
    draw = ImageDraw.Draw(sheet)
    for i, (key, label, *_) in enumerate(styles):
        suffix = "M" if tag != "Female fit" else ("F" if i < cols else "A")
        x, y = w * (i % cols), (h + banner) * (i // cols)
        source = work / (
            key + ("-Portrait" if tag == "Portraits" else suffix + "-Front") + ".png"
        )
        img = Image.open(source)
        img.thumbnail((w - 2, h), lanczos)
        draw.rectangle((x + 1, y, x + w - 2, y + h - 1), fill=img.getpixel((1, 1))[:3])
        sheet.paste(img, (x + (w - img.width) // 2, y + (h - img.height) // 2))
        match = re.search(r" ((?:c\. )?\d{4}(?:-\d{4})?|\(Undated\))$", label)
        if not match:
            raise ValueError(f"Missing date in preset label: {label}")
        date = match.group(1).strip("()")
        badge = " · Human" if i < cols else " · Anime"
        title = names[i]
        if early:
            detail = date + (badge if tag == "Female fit" else "")
            draw.text(
                (x + w // 2, y + h + 46),
                detail,
                font=small,
                anchor="mm",
                fill=(211, 221, 230),
            )
        else:
            title += badge if tag == "Female fit" else " · " + date
        draw.text(
            (x + w // 2, y + h + (18 if early else banner // 2)),
            title,
            font=small if not early and tag == "Female fit" else font,
            anchor="mm",
            fill=(240, 225, 193),
        )
    sheet.save(preview_dir / (tag.replace(" ", "") + ".jpg"), quality=92, subsampling=0)
