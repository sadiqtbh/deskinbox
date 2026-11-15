#!/usr/bin/env python3
"""
DeskInbox — Generate 4 1920x1080 Microsoft Store Partner Center screenshots
from the live DeskInbox application UI.
"""

import os
import subprocess
from pathlib import Path
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parent.parent
SRC_INDEX = REPO_ROOT / "src" / "index.html"
STORE_DIR = REPO_ROOT / "store"

CHROME_CANDIDATES = [
    Path(os.environ.get("LOCALAPPDATA", "")) / "ms-playwright" / "chromium-1248" / "chrome-win64" / "chrome.exe",
    Path(r"C:\Program Files\Google\Chrome\Application\chrome.exe"),
    Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
]


def find_browser() -> Path:
    for candidate in CHROME_CANDIDATES:
        if candidate.exists():
            return candidate
    raise FileNotFoundError("No Chromium/Edge browser found for headless screenshot capture.")


def capture_screenshots() -> None:
    STORE_DIR.mkdir(parents=True, exist_ok=True)
    browser = find_browser()
    base_uri = SRC_INDEX.as_uri()

    shots = [
        ("1", STORE_DIR / "screenshot-1-inbox-dark.png"),
        ("2", STORE_DIR / "screenshot-2-inbox-light.png"),
        ("3", STORE_DIR / "screenshot-3-quick-capture-dark.png"),
        ("4", STORE_DIR / "screenshot-4-reminders-settings-light.png"),
        ("5", STORE_DIR / "screenshot-5-quick-capture-screenshot-dark.png"),
    ]

    for shot_id, out_path in shots:
        url = f"{base_uri}?shot={shot_id}"
        cmd = [
            str(browser),
            "--headless=new",
            "--disable-gpu",
            "--hide-scrollbars",
            "--force-device-scale-factor=1",
            "--window-size=1920,1080",
            "--virtual-time-budget=1500",
            f"--screenshot={out_path}",
            url,
        ]
        subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        with Image.open(out_path) as im:
            if im.size != (1920, 1080):
                im = im.resize((1920, 1080), Image.Resampling.LANCZOS)
                im.save(out_path, format="PNG", optimize=True)
        print(f"Captured {out_path.name} ({out_path.stat().st_size:,} bytes, 1920x1080)")


if __name__ == "__main__":
    capture_screenshots()
