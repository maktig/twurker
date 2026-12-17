"""Draws the tray icons src/Twurker/Resources/TrayOn.ico and TrayOff.ico.

The tray glyph is the app icon's purple chat bubble and eye without the dark rounded
square, so it fills the whole tray slot. Every frame is drawn at its own size (16 px at
100% scaling up to 64 px), with straight edges on whole pixels so small sizes stay sharp.

    python windows/scripts/make_tray_icons.py      (needs Pillow)
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

SIZES = [16, 20, 24, 28, 32, 36, 40, 48, 64]
SUPERSAMPLE = 16
PURPLE = (0x91, 0x46, 0xFF, 255)
GRAY = (0x8A, 0x8A, 0x96, 255)
GRAY_IRIS = (0x5A, 0x5A, 0x64, 255)
WHITE = (255, 255, 255, 255)
PUPIL = (0x18, 0x18, 0x1B, 255)
OUT = Path(__file__).resolve().parent.parent / "src" / "Twurker" / "Resources"


def glyph(size: int, active: bool) -> Image.Image:
    k = SUPERSAMPLE
    big = size * k
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    body = PURPLE if active else GRAY

    # Bubble: full width, 80% of the height, bottom edge on a whole pixel.
    body_h = round(size * 0.80)
    radius = max(2, round(size * 0.19)) * k
    d.rounded_rectangle([0, 0, big - 1, body_h * k - 1], radius=radius, fill=body)
    # Tail at the bottom left, reaching the last row.
    tail_x = round(size * 0.22) * k
    tail_w = round(size * 0.28) * k
    d.polygon([(tail_x, body_h * k - k), (tail_x + tail_w, body_h * k - k), (tail_x, big)], fill=body)

    # Eye: an almond centered in the bubble, then iris and pupil.
    cx, cy = big / 2, body_h * k / 2
    half_w, half_h = size * 0.80 * k / 2, body_h * 0.62 * k / 2
    steps = [math.pi * i / 180 for i in range(361)]
    d.polygon(
        [(cx + half_w * math.cos(t), cy + half_h * math.copysign(abs(math.sin(t)) ** 1.15, math.sin(t))) for t in steps],
        fill=WHITE,
    )
    iris = body_h * 0.27 * k
    d.ellipse([cx - iris, cy - iris, cx + iris, cy + iris], fill=body if active else GRAY_IRIS)
    pupil = max(body_h * 0.12, 1.0) * k
    d.ellipse([cx - pupil, cy - pupil, cx + pupil, cy + pupil], fill=PUPIL)
    return img.resize((size, size), Image.BOX)


def main() -> None:
    for active, name in [(True, "TrayOn.ico"), (False, "TrayOff.ico")]:
        frames = [glyph(s, active) for s in SIZES]
        frames[-1].save(
            OUT / name,
            sizes=[(s, s) for s in SIZES],
            append_images=frames[:-1],
            bitmap_format="bmp",
        )
        print(f"wrote {OUT / name}")


if __name__ == "__main__":
    main()
