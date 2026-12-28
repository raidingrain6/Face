"""Draws the app icon: a padlock with a face. Needs Pillow.   python tools/make_icon.py"""
from pathlib import Path
from PIL import Image, ImageDraw
A = Path(__file__).parent.parent / "src/Face/Assets"; A.mkdir(exist_ok=True)
S = 1024
def draw(shut=True, tile=True):
    im = Image.new("RGBA", (S, S)); d = ImageDraw.Draw(im)
    if tile: d.rounded_rectangle((32, 32, 992, 992), 220, fill="#1b2130")
    d.arc((322, 160, 702, 600), 180, 360, fill="#8fa3bf", width=84)
    d.rectangle((322, 376, 405, 520), fill="#8fa3bf"); d.rectangle((619, 376, 702, 520), fill="#8fa3bf")
    d.rounded_rectangle((212, 436, 812, 872), 130, fill="#ffd34d")
    for x in (396, 628): d.rounded_rectangle((x-34, 556, x+34, 660), 34, fill="#1b2130")
    d.arc((412, 600, 612, 780), 25, 155, fill="#1b2130", width=44)
    return im
im = draw(); im.resize((256, 256), Image.LANCZOS).save(A / "face.png")
im.resize((256, 256), Image.LANCZOS).save(A / "face.ico", sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
