# TaskbarQuotaBar

English | [繁體中文](README.zh-TW.md)

A lightweight Windows taskbar widget that shows your Claude Code and Antigravity usage quotas, with optional taskbar pets right beside it.

Single executable (~128 KB) built on Windows 10/11's built-in .NET Framework 4.8 — download and run with no extra runtime needed.

**[Download TaskbarQuotaBar.exe](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)**　・　[All Releases](https://github.com/z64220189988/TaskbarQuotaBar/releases)

---

## 📊 What It Does

- Tracks 5-hour and 7-day quotas for Claude Code and Antigravity directly on the taskbar, with reset countdowns on hover
- Supports Used/Remaining % toggle, vertical/horizontal layouts, multi-monitor dragging, and automatic Light/Dark taskbar theming
- Optional taskbar pets area with 9 species (cat, dog, fish, bird, turtle, frog, pig, duck, plant) you can feed, pet, and customize
- Checks GitHub Releases on startup and lets you update in one click from the right-click menu

## 🚀 Getting Started

1. Download `TaskbarQuotaBar.exe` (the `.sha256` file on the release page is only used by the built-in updater).
2. Move it to a permanent folder you can write to (for example Documents, not Program Files, so updates can replace it) and double-click to run. If Windows SmartScreen appears on first launch, click **More info → Run anyway**.
3. Right-click the quota bar or tray icon for display options, monitor selection, auto-start, and updates. Right-click a pet to interact or adopt more.

Settings and pet state are saved under `%APPDATA%\TaskbarQuotaBar`, so updating won't reset anything.

## ❓ Quota Shows `--`

Hover over the bar to see why.

- **Claude Code**: the bar shows the account Claude is using right now. The first time an account shows "--", click the bar and approve in the browser; after that the bar follows every account switch in the Claude desktop app on its own (accounts already signed in to the Claude Code CLI need no click).
- **Antigravity**: make sure the Antigravity desktop app is running.

The bar only shows the AIs found on this computer. Then double-click the tray icon or right-click → Refresh now.

## 🛠️ Build from Source

```powershell
.\build.ps1
```

Outputs `TaskbarQuotaBar.exe` and `TaskbarQuotaBar.exe.sha256` to `dist/`.
