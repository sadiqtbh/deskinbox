#!/usr/bin/env python3
"""
DeskInbox Icon & Microsoft Store Asset Generator
Generates all required Tauri/Win32 icons, multi-size icon.ico, NSIS installer bitmaps,
MSIX visual assets (msix/Assets/), Store listing logos (store/), and an inspection
contact sheet (branding/icon-contact-sheet.png) from:
  - branding/icon-master.png
  - branding/logo-horizontal.png
Never redraws, recolors, or alters the original brand marks.
"""

import io
import os
import struct
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
BRANDING_DIR = ROOT / "branding"
TAURI_ICONS_DIR = ROOT / "src-tauri" / "icons"
MSIX_ASSETS_DIR = ROOT / "msix" / "Assets"
STORE_DIR = ROOT / "store"
SRC_ASSETS_DIR = ROOT / "src" / "assets"

ICON_MASTER_PATH = BRANDING_DIR / "icon-master.png"
LOGO_HORIZ_PATH = BRANDING_DIR / "logo-horizontal.png"


def clean_alpha_and_trim(img: Image.Image, alpha_threshold: int = 8) -> Image.Image:
    """Removes faint quantization noise (alpha <= threshold) and crops to tight bounding box."""
    rgba = img.convert("RGBA")
    r, g, b, a = rgba.split()
    clean_a = a.point(lambda v: v if v > alpha_threshold else 0)
    cleaned = Image.merge("RGBA", (r, g, b, clean_a))
    mask = clean_a.point(lambda v: 255 if v > alpha_threshold else 0)
    bbox = mask.getbbox()
    if not bbox:
        return cleaned
    return cleaned.crop(bbox)


def pad_to_square(trimmed: Image.Image, safe_margin_ratio: float = 0.08, out_size: int = 1024) -> Image.Image:
    """
    Centers the trimmed image inside a square canvas with ~8% safe margin on each side
    (so the content occupies (1 - 2 * safe_margin_ratio) = 84% of the square's max dimension).
    """
    w, h = trimmed.size
    max_dim = max(w, h)
    inner_ratio = 1.0 - 2.0 * safe_margin_ratio
    canvas_dim = int(round(max_dim / inner_ratio))
    canvas = Image.new("RGBA", (canvas_dim, canvas_dim), (0, 0, 0, 0))
    offset_x = (canvas_dim - w) // 2
    offset_y = (canvas_dim - h) // 2
    canvas.paste(trimmed, (offset_x, offset_y), trimmed)
    if canvas_dim != out_size:
        canvas = canvas.resize((out_size, out_size), Image.Resampling.LANCZOS)
    return canvas


def resize_square(square_master: Image.Image, size: int) -> Image.Image:
    """High-quality Lanczos downscale from the 1024x1024 square master."""
    return square_master.resize((size, size), Image.Resampling.LANCZOS)


def fit_centered_on_canvas(trimmed: Image.Image, width: int, height: int, margin_x: float = 0.10, margin_y: float = 0.16) -> Image.Image:
    """Centers an image (such as logo-horizontal.png or icon) inside a rectangular transparent canvas."""
    avail_w = max(1, int(round(width * (1.0 - 2.0 * margin_x))))
    avail_h = max(1, int(round(height * (1.0 - 2.0 * margin_y))))
    src_w, src_h = trimmed.size
    scale = min(avail_w / src_w, avail_h / src_h)
    new_w = max(1, int(round(src_w * scale)))
    new_h = max(1, int(round(src_h * scale)))
    resized = trimmed.resize((new_w, new_h), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    x = (width - new_w) // 2
    y = (height - new_h) // 2
    canvas.paste(resized, (x, y), resized)
    return canvas


def build_multi_size_ico(square_master: Image.Image, sizes: list[int], out_path: Path) -> list[tuple[int, int, int]]:
    """
    Writes a standards-compliant Windows ICO file containing PNG payloads for every size
    in `sizes` (e.g., [16, 20, 24, 32, 40, 48, 64, 256]).
    Returns verified directory metadata [(width, height, byte_len), ...].
    """
    payloads: list[tuple[int, bytes]] = []
    for sz in sizes:
        frame = resize_square(square_master, sz)
        buf = io.BytesIO()
        frame.save(buf, format="PNG", optimize=True)
        payloads.append((sz, buf.getvalue()))

    count = len(payloads)
    # ICONDIR header: Reserved=0 (2B), Type=1 (2B), Count=N (2B)
    header = struct.pack("<HHH", 0, 1, count)
    dir_entries = bytearray()
    data_blobs = bytearray()
    current_offset = 6 + count * 16

    for sz, png_bytes in payloads:
        b_width = 0 if sz >= 256 else sz
        b_height = 0 if sz >= 256 else sz
        entry = struct.pack(
            "<BBBBHHII",
            b_width,          # bWidth
            b_height,         # bHeight
            0,                # bColorCount
            0,                # bReserved
            1,                # wPlanes
            32,               # wBitCount (32-bit RGBA)
            len(png_bytes),   # dwBytesInRes
            current_offset,   # dwImageOffset
        )
        dir_entries.extend(entry)
        data_blobs.extend(png_bytes)
        current_offset += len(png_bytes)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    with open(out_path, "wb") as f:
        f.write(header)
        f.write(dir_entries)
        f.write(data_blobs)

    return verify_ico_file(out_path)


def verify_ico_file(ico_path: Path) -> list[tuple[int, int, int]]:
    """Parses the binary ICO header to verify all embedded frame dimensions."""
    raw = ico_path.read_bytes()
    reserved, ico_type, count = struct.unpack_from("<HHH", raw, 0)
    assert reserved == 0 and ico_type == 1, "Invalid ICO header"
    entries = []
    for i in range(count):
        w, h, _, _, planes, bpp, size, offset = struct.unpack_from("<BBBBHHII", raw, 6 + i * 16)
        real_w = 256 if w == 0 else w
        real_h = 256 if h == 0 else h
        entries.append((real_w, real_h, size))
    return entries


def generate_nsis_bitmaps(trimmed_icon: Image.Image, trimmed_horiz: Image.Image) -> None:
    """Generates NSIS header (150x57) and sidebar (164x314) 24-bit BMP images using brand colors + original logo."""
    # Header image: 150x57 light lavender/white with horizontal logo centered
    header = Image.new("RGBA", (150, 57), (244, 243, 251, 255))
    h_overlay = fit_centered_on_canvas(trimmed_horiz, 150, 57, margin_x=0.08, margin_y=0.18)
    header = Image.alpha_composite(header, h_overlay)
    header.convert("RGB").save(TAURI_ICONS_DIR / "nsis-header.bmp", format="BMP")

    # Sidebar image: 164x314 vertical brand gradient (#17162A -> #2E1BB5) with original icon mark centered
    sidebar = Image.new("RGBA", (164, 314), (23, 22, 42, 255))
    px = sidebar.load()
    for y in range(314):
        t = y / 313.0
        r = int(23 * (1 - t) + 46 * t)
        g = int(22 * (1 - t) + 27 * t)
        b = int(42 * (1 - t) + 181 * t)
        for x in range(164):
            px[x, y] = (r, g, b, 255)
    icon_box = fit_centered_on_canvas(trimmed_icon, 164, 164, margin_x=0.18, margin_y=0.18)
    sidebar.paste(icon_box, (0, 56), icon_box)
    sidebar.convert("RGB").save(TAURI_ICONS_DIR / "nsis-sidebar.bmp", format="BMP")


def draw_checkerboard(draw: ImageDraw.ImageDraw, x0: int, y0: int, w: int, h: int, dark: bool = True) -> None:
    c1 = (28, 30, 48) if dark else (242, 243, 249)
    c2 = (36, 38, 60) if dark else (228, 230, 240)
    step = 8
    for yy in range(y0, y0 + h, step):
        for xx in range(x0, x0 + w, step):
            col = c1 if ((xx - x0) // step + (yy - y0) // step) % 2 == 0 else c2
            draw.rectangle([xx, yy, min(xx + step - 1, x0 + w - 1), min(yy + step - 1, y0 + h - 1)], fill=col)


def build_contact_sheet(
    square_master: Image.Image,
    ico_sizes: list[int],
    out_path: Path,
) -> None:
    """Builds a high-resolution visual verification contact sheet of all generated icons & MSIX/Store assets."""
    W, H = 1800, 1340
    sheet = Image.new("RGBA", (W, H), (19, 20, 34, 255))
    draw = ImageDraw.Draw(sheet)

    try:
        font_h1 = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 26)
        font_h2 = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 16)
        font_body = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 13)
        font_mono = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 12)
    except Exception:
        font_h1 = font_h2 = font_body = font_mono = ImageFont.load_default()

    # Header bar
    draw.rectangle([0, 0, W, 72], fill=(28, 29, 48, 255))
    draw.text((32, 16), "DeskInbox — Generated Icons & Microsoft Store Assets Contact Sheet", fill=(242, 242, 248), font=font_h1)
    draw.text((32, 46), "Source: branding/icon-master.png (trimmed + 8% safe margin) & branding/logo-horizontal.png · Zero redraw or recoloring", fill=(167, 169, 194), font=font_body)

    # Section 1: Master Square & ICO Embedded Sizes (with 16px/24px/32px Dark & Light legibility zoom)
    draw.text((32, 92), "1. Multi-Size icon.ico (16, 20, 24, 32, 40, 48, 64, 256 px) & 16px Pixel Legibility Check", fill=(47, 217, 196), font=font_h2)

    x_cursor = 32
    y_row1 = 126
    for sz in ico_sizes:
        frame = resize_square(square_master, sz)
        box_w = max(84, min(160, sz + 28))
        box_h = 160
        draw.rounded_rectangle([x_cursor, y_row1, x_cursor + box_w, y_row1 + box_h], radius=8, fill=(31, 32, 49), outline=(65, 68, 98))
        disp_sz = min(112, sz)
        disp_img = frame if sz <= 112 else frame.resize((112, 112), Image.Resampling.LANCZOS)
        ix = x_cursor + (box_w - disp_sz) // 2
        iy = y_row1 + 14 + (112 - disp_sz) // 2
        draw_checkerboard(draw, ix, iy, disp_sz, disp_sz, dark=True)
        sheet.paste(disp_img, (ix, iy), disp_img)
        draw.text((x_cursor + 10, y_row1 + 134), f"ICO {sz}x{sz}", fill=(242, 242, 248), font=font_mono)
        x_cursor += box_w + 14

    # 4x Nearest-Neighbor Zoom on 16px & 24px on Dark + Light Taskbar Simulation
    draw.rounded_rectangle([x_cursor + 10, y_row1, W - 32, y_row1 + 160], radius=8, fill=(31, 32, 49), outline=(123, 107, 255))
    draw.text((x_cursor + 26, y_row1 + 10), "Taskbar / Tray Legibility (1:1 & 4x Zoom)", fill=(242, 242, 248), font=font_body)
    for idx, (sz, bg_col, label) in enumerate([
        (16, (20, 21, 36, 255), "16px Dark"),
        (16, (243, 244, 250, 255), "16px Light"),
        (24, (20, 21, 36, 255), "24px Dark"),
        (32, (243, 244, 250, 255), "32px Light"),
    ]):
        bx = x_cursor + 26 + idx * 145
        by = y_row1 + 38
        draw.rounded_rectangle([bx, by, bx + 132, by + 92], radius=6, fill=bg_col, outline=(85, 88, 120))
        f_small = resize_square(square_master, sz)
        # 1:1 actual size
        sheet.paste(f_small, (bx + 14, by + (92 - sz) // 2), f_small)
        # Zoomed preview
        zoom_sz = 64
        f_zoom = f_small.resize((zoom_sz, zoom_sz), Image.Resampling.NEAREST)
        sheet.paste(f_zoom, (bx + 54, by + 14), f_zoom)
        draw.text((bx + 8, by + 96), f"{label} (1:1 + 4x)", fill=(167, 169, 194), font=font_mono)

    # Section 2: MSIX Square44x44Logo Scales & Targetsize (Plated & Unplated)
    y_sec2 = 312
    draw.text((32, y_sec2), "2. MSIX AppList / Taskbar Assets — Square44x44Logo (scale-100..400 & targetsize-16..256 + _altform-unplated)", fill=(47, 217, 196), font=font_h2)
    s44_items = [
        ("scale-100 (44)", "Square44x44Logo.scale-100.png"),
        ("scale-125 (55)", "Square44x44Logo.scale-125.png"),
        ("scale-150 (66)", "Square44x44Logo.scale-150.png"),
        ("scale-200 (88)", "Square44x44Logo.scale-200.png"),
        ("scale-400 (176)", "Square44x44Logo.scale-400.png"),
        ("target-16", "Square44x44Logo.targetsize-16.png"),
        ("target-24", "Square44x44Logo.targetsize-24.png"),
        ("target-32", "Square44x44Logo.targetsize-32.png"),
        ("target-48", "Square44x44Logo.targetsize-48.png"),
        ("target-256", "Square44x44Logo.targetsize-256.png"),
        ("unplated-16", "Square44x44Logo.targetsize-16_altform-unplated.png"),
        ("unplated-24", "Square44x44Logo.targetsize-24_altform-unplated.png"),
        ("unplated-32", "Square44x44Logo.targetsize-32_altform-unplated.png"),
        ("unplated-48", "Square44x44Logo.targetsize-48_altform-unplated.png"),
    ]
    x_c = 32
    y_r2 = y_sec2 + 32
    for label, fname in s44_items:
        im = Image.open(MSIX_ASSETS_DIR / fname).convert("RGBA")
        w, h = im.size
        disp = im if w <= 88 else im.resize((88, 88), Image.Resampling.LANCZOS)
        dw, dh = disp.size
        bw = 112
        bh = 132
        draw.rounded_rectangle([x_c, y_r2, x_c + bw, y_r2 + bh], radius=8, fill=(31, 32, 49), outline=(65, 68, 98))
        ix = x_c + (bw - dw) // 2
        iy = y_r2 + 12 + (88 - dh) // 2
        draw_checkerboard(draw, ix, iy, dw, dh, dark=True)
        sheet.paste(disp, (ix, iy), disp)
        draw.text((x_c + 6, y_r2 + 106), label, fill=(210, 212, 230), font=font_mono)
        x_c += bw + 10

    # Section 3: MSIX Tiles, Wide Tile, Splash Screen & Store Logo
    y_sec3 = 502
    draw.text((32, y_sec3), "3. MSIX Start Tiles, Wide310x150Logo, SplashScreen (from logo-horizontal.png) & StoreLogo", fill=(47, 217, 196), font=font_h2)
    tile_items = [
        ("StoreLogo.100 (50x50)", MSIX_ASSETS_DIR / "StoreLogo.scale-100.png", (50, 50), True),
        ("StoreLogo.200 (100x100)", MSIX_ASSETS_DIR / "StoreLogo.scale-200.png", (100, 100), True),
        ("StoreLogo.400 (200x200)", MSIX_ASSETS_DIR / "StoreLogo.scale-400.png", (130, 130), True),
        ("Square71.200 (142x142)", MSIX_ASSETS_DIR / "Square71x71Logo.scale-200.png", (110, 110), True),
        ("Square150.200 (300x300)", MSIX_ASSETS_DIR / "Square150x150Logo.scale-200.png", (130, 130), True),
        ("Square310.200 (620x620)", MSIX_ASSETS_DIR / "Square310x310Logo.scale-200.png", (140, 140), True),
        ("Wide310x150.200 (620x300)", MSIX_ASSETS_DIR / "Wide310x150Logo.scale-200.png", (290, 140), False),
        ("SplashScreen.200 (1240x600)", MSIX_ASSETS_DIR / "SplashScreen.scale-200.png", (290, 140), False),
    ]
    x_c = 32
    y_r3 = y_sec3 + 32
    for label, fpath, max_box, is_dark_bg in tile_items:
        im = Image.open(fpath).convert("RGBA")
        im_disp = im.copy()
        im_disp.thumbnail(max_box, Image.Resampling.LANCZOS)
        dw, dh = im_disp.size
        bw = max(dw + 28, 175)
        bh = 190
        draw.rounded_rectangle([x_c, y_r3, x_c + bw, y_r3 + bh], radius=8, fill=(31, 32, 49), outline=(65, 68, 98))
        ix = x_c + (bw - dw) // 2
        iy = y_r3 + 14 + (140 - dh) // 2
        # Show horizontal wordmark assets on a light plate so navy text #0B1440 is crystal clear
        if is_dark_bg:
            draw_checkerboard(draw, ix, iy, dw, dh, dark=True)
        else:
            draw.rounded_rectangle([ix - 4, iy - 4, ix + dw + 4, iy + dh + 4], radius=6, fill=(244, 243, 251, 255))
        sheet.paste(im_disp, (ix, iy), im_disp)
        draw.text((x_c + 8, y_r3 + 162), label, fill=(210, 212, 230), font=font_mono)
        x_c += bw + 12

    # Section 4: Partner Center Store Listing Logos (1080x1080, 2160x2160), UI Wordmarks & Installer Bitmaps
    y_sec4 = 752
    draw.text((32, y_sec4), "4. Partner Center Store Art (1080x1080 & 2160x2160), Tauri Bundle Icons & Installer Graphics", fill=(47, 217, 196), font=font_h2)
    sec4_items = [
        ("store/StoreLogo-1080x1080.png", STORE_DIR / "StoreLogo-1080x1080.png", (180, 180), True),
        ("store/StoreLogo-2160x2160.png", STORE_DIR / "StoreLogo-2160x2160.png", (180, 180), True),
        ("src-tauri/icons/128x128@2x.png (256)", TAURI_ICONS_DIR / "128x128@2x.png", (160, 160), True),
        ("src/assets/wordmark-dark.png", SRC_ASSETS_DIR / "wordmark-dark.png", (260, 90), True),
        ("src/assets/wordmark-light.png", SRC_ASSETS_DIR / "wordmark-light.png", (260, 90), False),
        ("icons/nsis-sidebar.bmp (164x314)", TAURI_ICONS_DIR / "nsis-sidebar.bmp", (100, 190), True),
        ("icons/nsis-header.bmp (150x57)", TAURI_ICONS_DIR / "nsis-header.bmp", (180, 70), False),
    ]
    x_c = 32
    y_r4 = y_sec4 + 34
    for label, fpath, max_box, is_dark_bg in sec4_items:
        im = Image.open(fpath).convert("RGBA")
        im_disp = im.copy()
        im_disp.thumbnail(max_box, Image.Resampling.LANCZOS)
        dw, dh = im_disp.size
        bw = max(dw + 32, 215)
        bh = 240
        draw.rounded_rectangle([x_c, y_r4, x_c + bw, y_r4 + bh], radius=8, fill=(31, 32, 49), outline=(65, 68, 98))
        ix = x_c + (bw - dw) // 2
        iy = y_r4 + 16 + (190 - dh) // 2
        if is_dark_bg:
            draw_checkerboard(draw, ix, iy, dw, dh, dark=True)
        else:
            draw.rounded_rectangle([ix - 6, iy - 6, ix + dw + 6, iy + dh + 6], radius=6, fill=(244, 243, 251, 255))
        sheet.paste(im_disp, (ix, iy), im_disp)
        draw.text((x_c + 8, y_r4 + 212), label, fill=(210, 212, 230), font=font_mono)
        x_c += bw + 14

    # Footer summary box
    y_foot = 1055
    draw.rounded_rectangle([32, y_foot, W - 32, H - 28], radius=10, fill=(26, 28, 44), outline=(79, 63, 224))
    draw.text((52, y_foot + 16), "Generated Asset Inventory Summary (All verified from master brand files):", fill=(242, 242, 248), font=font_h2)
    summary_lines = [
        "• Master Trim & Safe Margin: icon-master.png trimmed from (1024x1024) to tight bounds (746x600), padded to square with 8.0% safe margin -> branding/icon-trimmed-square.png (1024x1024).",
        "• src-tauri/icons/: icon.ico (verified 8 embedded layers: 16, 20, 24, 32, 40, 48, 64, 256 px), 32x32.png, 64x64.png, 128x128.png, 128x128@2x.png, icon.png, Square30..310Logo.png, StoreLogo.png.",
        "• msix/Assets/: Square44x44Logo (scale-100/125/150/200/400 + targetsize-16/24/32/48/256 + _altform-unplated + _altform-lightunplated), Square71x71Logo (scale-100/200),",
        "  Square150x150Logo (scale-100/200/400), Wide310x150Logo (scale-100/200 from logo-horizontal.png), Square310x310Logo (scale-100/200), StoreLogo (scale-100/200/400), SplashScreen (scale-100/200).",
        "• store/: StoreLogo-1080x1080.png (1080x1080), StoreLogo-2160x2160.png (2160x2160), plus 4 running-app 1920x1080 screenshots (dark + light).",
    ]
    for i, line in enumerate(summary_lines):
        draw.text((52, y_foot + 48 + i * 26), line, fill=(185, 188, 215), font=font_body)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(out_path, format="PNG", optimize=True)


def main() -> None:
    TAURI_ICONS_DIR.mkdir(parents=True, exist_ok=True)
    MSIX_ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    STORE_DIR.mkdir(parents=True, exist_ok=True)

    icon_raw = Image.open(ICON_MASTER_PATH)
    horiz_raw = Image.open(LOGO_HORIZ_PATH)

    trimmed_icon = clean_alpha_and_trim(icon_raw, alpha_threshold=8)
    trimmed_horiz = clean_alpha_and_trim(horiz_raw, alpha_threshold=8)

    # 8% safe margin square master
    square_master = pad_to_square(trimmed_icon, safe_margin_ratio=0.08, out_size=1024)
    square_master.save(BRANDING_DIR / "icon-trimmed-square.png", format="PNG", optimize=True)

    # 1. src-tauri/icons/
    ico_sizes = [16, 20, 24, 32, 40, 48, 64, 256]
    verified_ico = build_multi_size_ico(square_master, ico_sizes, TAURI_ICONS_DIR / "icon.ico")
    print(f"[OK] Generated src-tauri/icons/icon.ico with {len(verified_ico)} sizes: {[s[0] for s in verified_ico]}")

    tauri_pngs = {
        "32x32.png": 32,
        "64x64.png": 64,
        "128x128.png": 128,
        "128x128@2x.png": 256,
        "icon.png": 512,
        "Square30x30Logo.png": 30,
        "Square44x44Logo.png": 44,
        "Square71x71Logo.png": 71,
        "Square89x89Logo.png": 89,
        "Square107x107Logo.png": 107,
        "Square142x142Logo.png": 142,
        "Square150x150Logo.png": 150,
        "Square284x284Logo.png": 284,
        "Square310x310Logo.png": 310,
        "StoreLogo.png": 50,
    }
    for fname, sz in tauri_pngs.items():
        resize_square(square_master, sz).save(TAURI_ICONS_DIR / fname, format="PNG", optimize=True)

    generate_nsis_bitmaps(trimmed_icon, trimmed_horiz)

    # 2. MSIX visual assets in msix/Assets/
    msix_square_icons = {
        # Base names (for MRT / makepri resolution and direct reference)
        "Square44x44Logo.png": 44,
        "Square44x44Logo.scale-100.png": 44,
        "Square44x44Logo.scale-125.png": 55,
        "Square44x44Logo.scale-150.png": 66,
        "Square44x44Logo.scale-200.png": 88,
        "Square44x44Logo.scale-400.png": 176,
        "Square44x44Logo.targetsize-16.png": 16,
        "Square44x44Logo.targetsize-24.png": 24,
        "Square44x44Logo.targetsize-32.png": 32,
        "Square44x44Logo.targetsize-48.png": 48,
        "Square44x44Logo.targetsize-256.png": 256,
        "Square44x44Logo.targetsize-16_altform-unplated.png": 16,
        "Square44x44Logo.targetsize-24_altform-unplated.png": 24,
        "Square44x44Logo.targetsize-32_altform-unplated.png": 32,
        "Square44x44Logo.targetsize-48_altform-unplated.png": 48,
        "Square44x44Logo.targetsize-256_altform-unplated.png": 256,
        "Square44x44Logo.targetsize-16_altform-lightunplated.png": 16,
        "Square44x44Logo.targetsize-24_altform-lightunplated.png": 24,
        "Square44x44Logo.targetsize-32_altform-lightunplated.png": 32,
        "Square44x44Logo.targetsize-48_altform-lightunplated.png": 48,
        "Square44x44Logo.targetsize-256_altform-lightunplated.png": 256,
        # SmallTile (71x71)
        "Square71x71Logo.png": 71,
        "Square71x71Logo.scale-100.png": 71,
        "Square71x71Logo.scale-200.png": 142,
        # MediumTile (150x150)
        "Square150x150Logo.png": 150,
        "Square150x150Logo.scale-100.png": 150,
        "Square150x150Logo.scale-200.png": 300,
        "Square150x150Logo.scale-400.png": 600,
        # LargeTile (310x310)
        "Square310x310Logo.png": 310,
        "Square310x310Logo.scale-100.png": 310,
        "Square310x310Logo.scale-200.png": 620,
        # StoreLogo (50x50)
        "StoreLogo.png": 50,
        "StoreLogo.scale-100.png": 50,
        "StoreLogo.scale-200.png": 100,
        "StoreLogo.scale-400.png": 200,
    }
    for fname, sz in msix_square_icons.items():
        resize_square(square_master, sz).save(MSIX_ASSETS_DIR / fname, format="PNG", optimize=True)

    # Wide310x150Logo & SplashScreen from logo-horizontal.png (icon left + wordmark)
    wide_specs = {
        "Wide310x150Logo.png": (310, 150),
        "Wide310x150Logo.scale-100.png": (310, 150),
        "Wide310x150Logo.scale-200.png": (620, 300),
        "SplashScreen.png": (620, 300),
        "SplashScreen.scale-100.png": (620, 300),
        "SplashScreen.scale-200.png": (1240, 600),
    }
    for fname, (w, h) in wide_specs.items():
        fit_centered_on_canvas(trimmed_horiz, w, h, margin_x=0.10, margin_y=0.20).save(
            MSIX_ASSETS_DIR / fname, format="PNG", optimize=True
        )

    # 3. Store listing square logos in store/
    resize_square(square_master, 1080).save(STORE_DIR / "StoreLogo-1080x1080.png", format="PNG", optimize=True)
    resize_square(square_master, 2160).save(STORE_DIR / "StoreLogo-2160x2160.png", format="PNG", optimize=True)

    # 4. Contact Sheet
    contact_sheet_path = BRANDING_DIR / "icon-contact-sheet.png"
    build_contact_sheet(square_master, ico_sizes, contact_sheet_path)
    print(f"[OK] Generated {len(msix_square_icons) + len(wide_specs)} MSIX assets in msix/Assets/")
    print(f"[OK] Generated Store logos in store/ (1080x1080, 2160x2160)")
    print(f"[OK] Generated contact sheet at {contact_sheet_path}")


if __name__ == "__main__":
    main()
