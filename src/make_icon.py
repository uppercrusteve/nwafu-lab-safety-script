from PIL import Image, ImageDraw, ImageFont

img = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([10, 10, 246, 246], radius=48, fill=(14, 124, 102, 255))
d.polygon(
    [
        (128, 42),
        (206, 74),
        (206, 126),
        (164, 198),
        (128, 218),
        (92, 198),
        (50, 126),
        (50, 74),
    ],
    fill=(255, 255, 255, 235),
)
try:
    font = ImageFont.truetype(r"C:\Windows\Fonts\msyhbd.ttc", 110)
except Exception:
    font = ImageFont.load_default()
t = "安"
bb = d.textbbox((0, 0), t, font=font)
d.text(
    (128 - (bb[2] - bb[0]) / 2 - bb[0], 128 - (bb[3] - bb[1]) / 2 - bb[1]),
    t,
    font=font,
    fill=(14, 124, 102, 255),
)
img.save(
    r"E:\codingspace\nwafu-lab-safety-app\app.ico",
    sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)],
)
img.save(r"E:\codingspace\nwafu-lab-safety-app\app.png")
print("icon written")
