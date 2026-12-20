"""Create the preset and wardrobe icons from verify.csx editor captures."""

from pathlib import Path
import json
from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
work = ROOT / ".artifacts/sailors"
styles = json.loads(Path(__file__).with_name("styles.json").read_text("utf8"))
if len(set((work / "verified.txt").read_text("utf8").splitlines())) != 30:
    raise RuntimeError("Run the complete editor audit before publishing thumbnails.")
preview_dir = ROOT / "AgentPreview/PeriodSailors"
preview_dir.mkdir(parents=True, exist_ok=True)
dest = ROOT / "Assets/ImportedWardrobe/PeriodSailors"
lanczos = Image.Resampling.LANCZOS
for key, *_ in styles:
    for fit in "MFA":
        im = Image.open(work / f"{key}{fit}-Front.png").convert("RGB")
        clear = Image.new("RGB", im.size, im.getpixel((0, 0)))
        bounds = ImageChops.difference(im, clear).getbbox()
        if not bounds or bounds[1] > 125 or bounds[3] < 700 or bounds[0] <= 0:
            raise ValueError(f"Missing or unposed renderer: {key} {fit} {bounds}")
for key, *_ in styles:
    for part in ("Portrait", "Jumper", "Cap", "Trousers"):
        img = Image.open(work / (key + "-" + part + ".png")).convert("RGB")
        if part == "Portrait":
            # Keep the pompom and neck square inside even the smallest tile.
            img = img.crop((39, 27, 473, 461))
        elif part == "Cap":
            img = img.crop((16, 2, 240, 226))
        size = 256 if part == "Portrait" else 128
        img.resize((size, size), lanczos).save(
            dest / key / ((part if part == "Portrait" else part + "Preview") + ".png")
        )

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
font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 23)
small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 18)
for tag in ("Portraits", "Uniforms", "Female fit"):
    w, h = (285, 285) if tag == "Portraits" else (285, 495)
    banner = 51
    sheet = Image.new("RGB", (5 * w, (h + banner) * 2), (29, 40, 50))
    draw = ImageDraw.Draw(sheet)
    for i, (key, label, *_) in enumerate(styles):
        suffix = "M" if tag != "Female fit" else ("F" if i < 5 else "A")
        x, y = w * (i % 5), (h + banner) * (i // 5)
        source = work / (
            key + ("-Portrait" if tag == "Portraits" else suffix + "-Front") + ".png"
        )
        img = Image.open(source)
        img.thumbnail((w - 2, h), lanczos)
        draw.rectangle((x + 1, y, x + w - 2, y + h - 1), fill=img.getpixel((1, 1))[:3])
        sheet.paste(img, (x + (w - img.width) // 2, y + (h - img.height) // 2))
        draw.text(
            (x + w // 2, y + h + banner // 2),
            names[i]
            if tag != "Female fit"
            else names[i] + (" · Human" if i < 5 else " · Anime"),
            font=font if tag != "Female fit" else small,
            anchor="mm",
            fill=(240, 225, 193),
        )
    sheet.save(preview_dir / (tag.replace(" ", "") + ".jpg"), quality=92, subsampling=0)
