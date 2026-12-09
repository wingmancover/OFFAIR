"""Antialiased OFFAIR reticles; authored at equal luminance contrast for every hue."""
import math
from pathlib import Path
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[2] / 'Saved/CameraLesson/T_FeedbackReticles.png'


def build():
    atlas = Image.new('RGBA', (1024, 2048))
    for index in range(68):
        image = Image.new('RGBA', (256, 256))
        pen = ImageDraw.Draw(image)
        if index <= 64:
            pen.ellipse((8, 8, 248, 248), fill=(8, 13, 17, 242))
            pen.ellipse((36, 36, 220, 220), outline='#63686c', width=9)
            if index:
                # Keep the outside and inside of the completed arc wider than the track.
                angle = 360 * index / 64 - 90
                pen.arc((28, 28, 228, 228), -90, angle, fill='white', width=27)
                x = 128 + 87 * math.cos(math.radians(angle))
                y = 128 + 87 * math.sin(math.radians(angle))
                pen.ellipse((x-15, y-15, x+15, y+15), fill='white')
            pen.ellipse((71, 71, 185, 185), fill=(0, 0, 0, 0))
        elif index == 65:
            pen.ellipse((8, 8, 248, 248), fill='#12171b')
            pen.ellipse((38, 38, 218, 218), fill='white')
        elif index == 66:
            for dx, dy in ((1,1), (1,-1), (-1,1), (-1,-1)):
                points=[(128+dx*56,128+dy*56),(128+dx*98,128+dy*98)]
                pen.line(points,fill='#15191d',width=27)
                pen.line(points,fill='white',width=13)
        else:
            pen.ellipse((13,13,243,243),fill='#10191e',outline='white',width=11)
            pen.line([(66,130),(110,170),(191,84)],fill='white',width=18)
        atlas.paste(image.resize((128,128), Image.Resampling.LANCZOS),
                    ((index%8)*128,(index//8)*128))
    OUT.parent.mkdir(parents=True,exist_ok=True)
    atlas.save(OUT)


if __name__=='__main__':
    build()
