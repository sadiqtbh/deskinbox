<div align="center">

  <img src="branding/icon-master.png" alt="DeskInbox Logo" width="128" height="128" />

  # DeskInbox

  **A fast, local-first “save it for later” desktop inbox for Windows 10 & 11.**

  [![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?style=flat-square&logo=windows&logoColor=white)](https://www.deskinbox.online)
  [![License](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](LICENSE)
  [![Version](https://img.shields.io/badge/release-v1.0.0-0A8A5F?style=flat-square)](https://github.com/sadiqtbh/deskinbox/releases)
  [![Database](https://img.shields.io/badge/storage-SQLite%20FTS5-003B57?style=flat-square&logo=sqlite&logoColor=white)](https://www.sqlite.org)
  [![Framework](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
  [![Website](https://img.shields.io/badge/website-deskinbox.online-4F3FE0?style=flat-square)](https://www.deskinbox.online)

  <br />

  <p align="center">
    <a href="https://www.deskinbox.online"><b>Official Website</b></a> •
    <a href="https://www.deskinbox.online/privacy"><b>Privacy Policy</b></a> •
    <a href="#-key-features"><b>Features</b></a> •
    <a href="#-shortcuts"><b>Shortcuts</b></a> •
    <a href="#-build-from-source"><b>Build Guide</b></a>
  </p>

</div>

---

<div align="center">
  <img src="store/screenshot-1-inbox-dark.png" alt="DeskInbox Dark Theme Main Stream" width="900" />
</div>

---

## 💡 Why DeskInbox?

We lose dozens of important links in 50 open browser tabs, scatter code snippets across temporary files, and lose screenshots in cluttered download folders. 

**DeskInbox** gives your Windows PC a single, centralized, local-first inbox for everything you want to save for later. Summon it over any app with `Ctrl+Shift+Space`, paste anything, and get right back to work.

- 🔒 **100% Local-First**: No mandatory accounts, zero cloud lock-in, zero telemetry.
- ⚡ **Instant Auto-Save**: Paste screenshots or snippets with `Ctrl+V` and they save immediately.
- 🔍 **Instant Offline Search**: Powered by SQLite FTS5 for sub-millisecond full-text queries.
- 🎨 **Native Windows 11 Craft**: Fluent Mica glass materials, Dark & Light mode system sync.

---

## ✨ Key Features

### 🚀 Capture & Ingestion
- **Instant Auto-Save on Paste (`Ctrl+V`)**: Paste any screenshot, image, or clipboard snippet directly into DeskInbox. It auto-saves to your local database and writes high-resolution PNGs without waiting for extra confirmation clicks.
- **One-Click Screen Capture**: Built-in screen capture utility grabs full-resolution desktop screenshots in one click.
- **Global Quick Capture HUD (`Ctrl+Shift+Space`)**: Summon the capture modal over any full-screen app, browser, or IDE without switching windows.
- **Robust Windows Snipping Tool Integration**: Dedicated retry loop handles Windows clipboard locks (`0x800401D0`) from `Win+Shift+S`, extracting 32-bit ARGB PNG streams and DIBs seamlessly.
- **Universal Drag & Drop**: Drop files, PDFs, or images directly onto the window to pin and index them.
- **Smart Content Detection**: Automatically distinguishes between web URLs, code snippets, notes, and local files.

### 📂 Organization & Search
- **5 Native Content Types**: Dedicated support for **Links**, **Snippets**, **Screenshots**, **Files**, and **Tasks**.
- **Sidebar Workflow Views**: Filter through `Inbox`, `Starred`, `Reminders`, `Archive`, and `Trash`.
- **Live Full-Text Search (SQLite FTS5)**: Instant search across titles, descriptions, URLs, and tags.
- **Dynamic Tag Cloud**: Add `#tags` to any item and filter with single-click tag pills.
- **Multiple Sort Modes**: View items by `Newest First`, `Oldest First`, `Title (A–Z)`, or `Due Date`.

### 🖥️ Inspector & Productivity Tools
- **Live Autosaving Inspector**: Edit titles and descriptions with instant, debounced background persistence.
- **Full-Screen Screenshot Lightbox**: Inspect screenshots in detail with one-click **Copy image to clipboard**.
- **Smart Reminders**: Set reminders for `Later Today (+3h)`, `Tomorrow (9:00 AM)`, or `Next Week (Mon 9:00 AM)`.
- **Local File & Link Launcher**: Open web URLs in your default browser or launch local files directly in File Explorer.

### 🪟 Windows Desktop Integration
- **System Tray Resident**: Runs unobtrusively in the Windows taskbar tray with quick capture and clipboard actions.
- **Close-to-Tray**: Keep DeskInbox background-ready with the optional close-to-tray toggle.
- **Start with Windows**: Toggle automatic startup on Windows sign-in via system settings.
- **16:10 Aspect Ratio & Taskbar Clamping**: Designed to respect `Screen.WorkingArea`, ensuring the Windows taskbar/dock is never obscured.
- **Zero Black Borders**: Custom borderless non-client window handling (`WM_NCCALCSIZE`) with native DWM drop shadows.

---

## 📸 Screenshots Showcase

<div align="center">

| Dark Theme (Mica Glass) | Light Theme (Clean Minimal) |
|:---:|:---:|
| <img src="store/screenshot-1-inbox-dark.png" width="440" /> | <img src="store/screenshot-2-inbox-light.png" width="440" /> |
| *Main stream with dark Mica backdrop & inspector* | *Light theme with clean typography & starred view* |

| Global Quick Capture (`Ctrl+Shift+Space`) | Screenshot Tab & Auto-Save Badge |
|:---:|:---:|
| <img src="store/screenshot-3-quick-capture-dark.png" width="440" /> | <img src="store/screenshot-5-quick-capture-screenshot-dark.png" width="440" /> |
| *Quick Capture HUD over active apps* | *Dedicated screenshot paste & screen capture* |

</div>

---

## ⌨️ Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl + Shift + Space` | Open Global Quick Capture from any app |
| `Ctrl + V` | Instant auto-save clipboard screenshot, snippet, or link |
| `Ctrl + N` | Open Quick Capture for a new note |
| `Ctrl + Shift + S` | Open Quick Capture for a screenshot |
| `Ctrl + F` / `Ctrl + E` | Focus the instant search bar |
| `Esc` | Close modals, lightbox, or dismiss dialogs |

---

## 🛡️ Privacy & Local-First Architecture

DeskInbox is built on the principle of **absolute data sovereignty**:

- **No Remote Servers**: Your notes, screenshots, and links never leave your machine.
- **No Analytics / No Tracking**: Zero telemetry, zero usage tracking, and zero advertising SDKs.
- **Standard SQLite Format**: Data is stored locally in `%LOCALAPPDATA%\DeskInbox\deskinbox.db`.
- **One-Click JSON Backup**: Export your entire inbox to a plain JSON file or restore anytime.

---

## 📦 Downloads & Installation

### Option 1: Microsoft Store (Recommended)
Download directly from the Microsoft Store for automatic background updates and sandboxed security:
*(Store submission in review)*

### Option 2: Windows Setup Installer (`.exe`)
Download [`DeskInbox-Setup-x64.exe`](https://github.com/sadiqtbh/deskinbox/releases/download/v1.0.0/DeskInbox-Setup-x64.exe) from [GitHub Releases](https://github.com/sadiqtbh/deskinbox/releases/tag/v1.0.0):
```powershell
# Silent installation
DeskInbox-Setup-x64.exe /S
```

### Option 3: Windows MSI Installer (`.msi`)
Download [`DeskInbox-Setup-x64.msi`](https://github.com/sadiqtbh/deskinbox/releases/download/v1.0.0/DeskInbox-Setup-x64.msi) for standard per-user Windows Installer deployment.

### Option 4: Store MSIX Package (`.msix`)
Download [`DeskInbox_x64.msix`](https://github.com/sadiqtbh/deskinbox/releases/download/v1.0.0/DeskInbox_x64.msix) from the release assets (unsigned Partner Center build; sign with `scripts\sign-msix-local.ps1` if sideloading locally).

### Cryptographic Checksums (SHA-256)
See [`SHA256SUMS.txt`](SHA256SUMS.txt):
```text
7D7934A37B9DA6FE932C7B481F3C2DDBE4CD6F94F602A289C74AF77D1EB2C6CC  DeskInbox-Setup-x64.exe
74BA3A83C84762321130C214CC3D1FE662D11F471FEEAAA0E680658DB221EEF6  DeskInbox-Setup-x64.msi
C4B0CC40E2FD8E1173EBC0E719B4E00118E7C3724428C6CD98F756353539EEE0  DeskInbox_x64.msix
```

---

## 🛠️ Build from Source

### Prerequisites
- **Windows 10** (build 17763+) or **Windows 11** (x64)
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**
- **[Node.js 18+](https://nodejs.org)**
- **Python 3.11+** with `Pillow` (`pip install Pillow`)

### Steps

```powershell
# 1. Clone the repository
git clone https://github.com/sadiqtbh/deskinbox.git
cd deskinbox

# 2. Run unit & integration tests
npm test

# 3. Launch in development mode
npm run dev

# 4. Build standalone installer (dist/DeskInbox-Setup-x64.exe)
npm run build:exe

# 5. Build Windows MSI installer (dist/DeskInbox-Setup-x64.msi)
npm run build:msi

# 6. Build Microsoft Store MSIX package (dist/DeskInbox_x64.msix)
npm run build:msix
```

---

## 👨‍💻 Creator & License

Developed with passion by **Yeasin Arafat Sadiq** (`sadiqtbh`).

- **Website**: [https://sadiqtbh.dev](https://sadiqtbh.dev)
- **GitHub**: [@sadiqtbh](https://github.com/sadiqtbh)
- **Product Support**: [support@deskinbox.online](mailto:support@deskinbox.online)

Released under the **[MIT License](LICENSE)**.
