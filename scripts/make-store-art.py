import os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from pathlib import Path

repo = Path(r'C:\Users\sadiq\.gemini\antigravity\scratch\deskinbox-app')
store = repo / 'store'
art = Path(r'C:\Users\sadiq\.gemini\antigravity\brain\61e4e219-f0b4-43d7-87b1-1c481fb6fae8')
master_icon = Image.open(repo / 'branding' / 'icon-master.png').convert('RGBA')

# ----------------- 1. Generate 9:16 Poster Art (1440x2160 & 720x1080) -----------------
W, H = 1440, 2160
poster = Image.new('RGBA', (W, H), (20, 21, 38, 255))
draw = ImageDraw.Draw(poster)

for y in range(H):
    t = y / H
    r = int(18 * (1 - t) + 24 * t)
    g = int(20 * (1 - t) + 22 * t)
    b = int(38 * (1 - t) + 48 * t)
    draw.line([(0, y), (W, y)], fill=(r, g, b, 255))

glow_center_x, glow_center_y = W // 2, 780
glow_im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
glow_draw = ImageDraw.Draw(glow_im)
for radius in range(520, 0, -20):
    alpha = int(45 * (1 - radius / 520)**1.8)
    glow_draw.ellipse(
        [glow_center_x - radius, glow_center_y - radius, glow_center_x + radius, glow_center_y + radius],
        fill=(79, 63, 224, alpha)
    )
glow_im = glow_im.filter(ImageFilter.GaussianBlur(40))
poster = Image.alpha_composite(poster, glow_im)

icon_sz = 620
icon_resized = master_icon.resize((icon_sz, icon_sz), Image.Resampling.LANCZOS)
ix = (W - icon_sz) // 2
iy = glow_center_y - icon_sz // 2
poster.paste(icon_resized, (ix, iy), icon_resized)

draw = ImageDraw.Draw(poster)
font_title = ImageFont.truetype(r'C:\Windows\Fonts\segoeuib.ttf', 96)
font_sub = ImageFont.truetype(r'C:\Windows\Fonts\segoeuib.ttf', 44)
font_badge = ImageFont.truetype(r'C:\Windows\Fonts\segoeui.ttf', 32)

title_text = 'DeskInbox'
sub_text = 'A universal "save it for later" for Windows'

bbox_t = draw.textbbox((0, 0), title_text, font=font_title)
tw = bbox_t[2] - bbox_t[0]
draw.text(((W - tw) // 2, 1200), title_text, fill=(255, 255, 255, 255), font=font_title)

bbox_s = draw.textbbox((0, 0), sub_text, font=font_sub)
sw = bbox_s[2] - bbox_s[0]
draw.text(((W - sw) // 2, 1330), sub_text, fill=(185, 188, 218, 255), font=font_sub)

badges = ['Instant Auto-Save', 'Ctrl+Shift+Space', '100% Offline SQLite']
badge_imgs = []
total_badges_w = 0
for b_text in badges:
    bb = draw.textbbox((0, 0), b_text, font=font_badge)
    bw = bb[2] - bb[0] + 48
    bh = 58
    b_im = Image.new('RGBA', (bw, bh), (0, 0, 0, 0))
    b_dr = ImageDraw.Draw(b_im)
    b_dr.rounded_rectangle([0, 0, bw, bh], radius=29, fill=(35, 36, 58, 220), outline=(79, 83, 128, 255), width=2)
    b_dr.text((24, (bh - (bb[3] - bb[1])) // 2 - 2), b_text, fill=(225, 228, 248, 255), font=font_badge)
    badge_imgs.append(b_im)
    total_badges_w += bw

spacing = 20
total_badges_w += spacing * (len(badges) - 1)
bx = (W - total_badges_w) // 2
for b_im in badge_imgs:
    poster.paste(b_im, (bx, 1450), b_im)
    bx += b_im.width + spacing

poster_1440 = poster.convert('RGB')
poster_1440.save(store / 'PosterArt-1440x2160.png', format='PNG', optimize=True)
poster_1440.save(art / 'PosterArt-1440x2160.png', format='PNG', optimize=True)

poster_720 = poster_1440.resize((720, 1080), Image.Resampling.LANCZOS)
poster_720.save(store / 'PosterArt-720x1080.png', format='PNG', optimize=True)
poster_720.save(art / 'PosterArt-720x1080.png', format='PNG', optimize=True)
print('Poster art generated: 1440x2160 and 720x1080')

# ----------------- 2. Generate 1:1 Box Art (2160x2160 & 1080x1080) -----------------
BW, BH = 2160, 2160
box = Image.new('RGBA', (BW, BH), (20, 21, 38, 255))
bdraw = ImageDraw.Draw(box)

for y in range(BH):
    t = y / BH
    r = int(18 * (1 - t) + 25 * t)
    g = int(20 * (1 - t) + 23 * t)
    b = int(38 * (1 - t) + 50 * t)
    bdraw.line([(0, y), (BW, y)], fill=(r, g, b, 255))

bglow_im = Image.new('RGBA', (BW, BH), (0, 0, 0, 0))
bglow_dr = ImageDraw.Draw(bglow_im)
cx, cy = BW // 2, BH // 2
for radius in range(750, 0, -25):
    alpha = int(45 * (1 - radius / 750)**1.8)
    bglow_dr.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], fill=(79, 63, 224, alpha))
bglow_im = bglow_im.filter(ImageFilter.GaussianBlur(50))
box = Image.alpha_composite(box, bglow_im)

b_icon_sz = 1350
b_icon_res = master_icon.resize((b_icon_sz, b_icon_sz), Image.Resampling.LANCZOS)
bix = (BW - b_icon_sz) // 2
biy = (BH - b_icon_sz) // 2
box.paste(b_icon_res, (bix, biy), b_icon_res)

box_2160 = box.convert('RGB')
box_2160.save(store / 'BoxArt-2160x2160.png', format='PNG', optimize=True)
box_2160.save(art / 'BoxArt-2160x2160.png', format='PNG', optimize=True)

box_1080 = box_2160.resize((1080, 1080), Image.Resampling.LANCZOS)
box_1080.save(store / 'BoxArt-1080x1080.png', format='PNG', optimize=True)
box_1080.save(art / 'BoxArt-1080x1080.png', format='PNG', optimize=True)
print('Box art generated: 2160x2160 and 1080x1080')
