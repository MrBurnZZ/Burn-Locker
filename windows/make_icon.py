from PIL import Image, ImageDraw
import math

SIZE = 512
img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
draw = ImageDraw.Draw(img)

# Palette
mauve = (155, 107, 142, 255)       # main locker body
mauve_dark = (110, 70, 100, 255)   # shading / shackle
mauve_light = (185, 145, 172, 255) # highlight
vent_dark = (60, 35, 55, 255)      # vent slot shadow
flame_outer = (232, 93, 47, 255)   # deep orange
flame_mid = (255, 140, 66, 255)    # orange
flame_inner = (255, 210, 63, 255)  # yellow

cx = SIZE // 2

# --- Shackle (the U-shaped bar on top of a padlock) ---
shackle_w = 200
shackle_h = 190
shackle_top = 60
shackle_thickness = 34
draw.arc(
    [cx - shackle_w // 2, shackle_top, cx + shackle_w // 2, shackle_top + shackle_h * 2],
    start=180, end=360, fill=mauve_dark, width=shackle_thickness,
)

# --- Locker body (rounded rectangle) ---
body_left = 96
body_top = 200
body_right = SIZE - 96
body_bottom = SIZE - 70
draw.rounded_rectangle(
    [body_left, body_top, body_right, body_bottom],
    radius=46, fill=mauve,
)

# subtle highlight strip down the left side of the body
draw.rounded_rectangle(
    [body_left + 18, body_top + 18, body_left + 46, body_bottom - 18],
    radius=14, fill=mauve_light,
)

# --- Vent slot (small rounded rectangle) low on the body, flames rise from it ---
vent_w = 150
vent_h = 30
vent_x = cx - vent_w // 2
vent_y = body_bottom - 92
draw.rounded_rectangle(
    [vent_x, vent_y, vent_x + vent_w, vent_y + vent_h],
    radius=10, fill=vent_dark,
)
# a couple of vent slats
for i in range(3):
    sx = vent_x + 18 + i * 46
    draw.rounded_rectangle([sx, vent_y + 6, sx + 26, vent_y + vent_h - 6], radius=6, fill=(40, 22, 36, 255))

# --- Flames rising from the vent ---
def flame(draw, base_x, base_y, height, width, colors):
    # colors: list of (color, scale) from outer to inner, each a smaller/shorter teardrop
    for color, scale in colors:
        h = height * scale
        w = width * scale
        pts = [
            (base_x, base_y),
            (base_x - w / 2, base_y - h * 0.45),
            (base_x - w * 0.18, base_y - h * 0.8),
            (base_x, base_y - h),
            (base_x + w * 0.22, base_y - h * 0.72),
            (base_x + w / 2, base_y - h * 0.4),
        ]
        draw.polygon(pts, fill=color)

flame_base_y = vent_y + 4
flame(draw, cx - 46, flame_base_y, 150, 74, [(flame_outer, 1.0), (flame_mid, 0.72), (flame_inner, 0.42)])
flame(draw, cx, flame_base_y - 6, 190, 88, [(flame_outer, 1.0), (flame_mid, 0.7), (flame_inner, 0.4)])
flame(draw, cx + 48, flame_base_y, 140, 70, [(flame_outer, 1.0), (flame_mid, 0.72), (flame_inner, 0.42)])

# --- Keyhole below the vent, near the bottom of the body ---
key_cx, key_cy = cx, body_bottom - 34
draw.ellipse([key_cx - 14, key_cy - 14, key_cx + 14, key_cy + 14], fill=mauve_dark)
draw.polygon(
    [(key_cx - 7, key_cy + 6), (key_cx + 7, key_cy + 6), (key_cx + 11, key_cy + 34), (key_cx - 11, key_cy + 34)],
    fill=mauve_dark,
)

img.save("/home/claude/password-vault/windows/BurnLocker/Assets/icon_preview.png")

sizes = [16, 24, 32, 48, 64, 128, 256]
imgs = [img.resize((s, s), Image.LANCZOS) for s in sizes]
imgs[-1].save(
    "/home/claude/password-vault/windows/BurnLocker/Assets/icon.ico",
    format="ICO",
    sizes=[(s, s) for s in sizes],
)
print("done")
