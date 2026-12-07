"""python -I tools/make_icon.py: draws release/icon.png (256x256): a dotted orange trail across dark ground, around an
red-ringed pit, to a lit facility door. Our own art, no game assets."""
import math, os
from PIL import Image, ImageDraw, ImageFilter

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
S = 4 * 256
img = Image.new("RGB", (S, S), (8, 10, 12))
d = ImageDraw.Draw(img)
# ground haze
for i in range(60):
    y = int(S * 0.45 + i * S * 0.0095)
    c = 10 + i // 3
    d.rectangle([0, y, S, y + S // 100], fill=(c, c + 4, c + 2))
# facility wall and door
d.rectangle([int(S * .55), int(S * .12), int(S * .95), int(S * .52)], fill=(34, 38, 42))
d.rectangle([int(S * .68), int(S * .26), int(S * .82), int(S * .52)], fill=(16, 18, 20), outline=(255, 106, 0), width=S // 90)
# pit to go around
d.ellipse([int(S * .22), int(S * .58), int(S * .52), int(S * .74)], fill=(40, 30, 18), outline=(255, 26, 26), width=S // 120)
# the trail: a curve from the bottom left, around the pit, to the door
pts = []
for i in range(23):
    t = i / 22
    x = S * (0.08 + 0.67 * t)
    y = S * (0.95 - 0.43 * t) + math.sin(t * math.pi) * S * 0.18 * (1 if t < 0.6 else 0.6)
    pts.append((x, y))
glow = Image.new("RGB", (S, S), (0, 0, 0))
g = ImageDraw.Draw(glow)
for i, (x, y) in enumerate(pts):
    r = S * (0.026 - 0.014 * i / len(pts))
    g.ellipse([x - r * 2, y - r * 2, x + r * 2, y + r * 2], fill=(110, 45, 0))
    d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 106, 0))
img = Image.blend(img, Image.composite(glow.filter(ImageFilter.GaussianBlur(S // 60)), img, glow.convert("L").point(lambda v: 255 if v else 0)), 0.5)
img = img.resize((256, 256), Image.LANCZOS)
img.save(os.path.join(R, "release", "icon.png"))
print("icon written")
