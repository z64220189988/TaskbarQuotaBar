<div align="center">

# 📊 TaskbarQuotaBar

**Windows 工作列 AI 額度監控條 × 桌面電子寵物**  
*Windows Taskbar AI Quota Monitor × Desktop Pets*

[![Latest Release](https://img.shields.io/github/v/release/z64220189988/TaskbarQuotaBar?style=flat-square&color=4c9aff&label=Release)](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?style=flat-square&logo=windows)](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest)
[![Size](https://img.shields.io/badge/Single%20EXE-~128%20KB-2ea44f?style=flat-square)](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)
[![Runtime](https://img.shields.io/badge/Dependencies-None%20(.NET%204.8)-8b5cf6?style=flat-square)](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest)

<br>

**[⬇️ 下載最新版 TaskbarQuotaBar.exe / Download Latest](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)**

[🇹🇼 繁體中文](#-繁體中文) ・ [🇺🇸 English](#-english)

</div>

---

## 🇹🇼 繁體中文

### ✨ 功能特色

- **⚡ 即時監控 AI 額度**：直接嵌在 Windows 工作列上，同時顯示 **Claude Code** 與 **Antigravity** 的 **5 小時**與 **7 天**額度（支援滑鼠懸停看詳細重置時間）
- **🎨 彈性排版與多螢幕**：支援切換「已用 %／剩餘 %」、上下排或左右排、自由拖曳位置與指定主／副螢幕，並自動配合淺色／深色工作列
- **🐾 工作列電子寵物**：可在額度條旁同時養多隻寵物，內建 **9 種物種**（貓、狗、魚、鳥、烏龜、青蛙、豬、鴨、盆栽，多種品種與花色），支援餵食、摸摸、陪玩與自動互動
- **🪶 不到 1 MB、免安裝任何環境**：採用 Windows 10／11 內建的 .NET Framework 4.8，單一執行檔約 **128 KB**，下載點開就能直接跑
- **🔄 一鍵自動更新**：開機啟動會自動檢查 GitHub 最新版並跳通知，也可隨時右鍵點「檢查更新」一鍵替換重開，原本設定與寵物資料完整保留

### 🚀 三步驟快速開始

1. 前往 **[最新版下載連結](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)** 下載 `TaskbarQuotaBar.exe`（發行頁上的 `.sha256` 是給自動更新驗證用的，不需要手動下載）。
2. 把執行檔放到你喜歡的固定資料夾（例如 `C:\Tools\TaskbarQuotaBar\`）後點兩下執行。
3. 在工作列額度條或右下角系統匣圖示上按**右鍵**，即可調整顯示方式、切換螢幕、開關「開機自動啟動」或檢查更新；在寵物身上按**右鍵**可餵食、換品種或新增寵物。

### 🔄 自動更新怎麼運作

- **開機自動檢查**：每次啟動幾秒後在背景檢查 GitHub 最新發行版，發現新版會跳出右下角通知，點通知或右鍵選單都能直接更新。
- **安全驗證＋無痛替換**：下載新版後會自動核對 SHA-256 指紋驗證碼，確認檔案完整後透過背景接力腳本覆蓋舊檔並自動重開。
- **資料不遺失**：所有設定、位置與寵物狀態都存在本機使用者目錄（`%APPDATA%\TaskbarQuotaBar`），更新執行檔不會洗掉紀錄。

### ❓ 常見問題

- **第一次執行跳出 Windows SmartScreen 藍色警告？**  
  因為這支個人開源小工具沒有購買商業數位簽章，點「其他資訊」→「仍要執行」即可。
- **額度顯示 `--` 怎麼辦？**  
  確認本機已登入 Claude Code（憑證存在 `~/.claude/.credentials.json`）或已開啟 Antigravity 桌面服務，接著在圖示上雙擊或右鍵點「立即重新整理」。

### 🛠️ 自行編譯

```powershell
.\build.ps1
```

編譯完成後會在 `dist/` 產出單一執行檔 `TaskbarQuotaBar.exe` 與驗證檔 `TaskbarQuotaBar.exe.sha256`。

---

## 🇺🇸 English

### ✨ Features

- **⚡ Live AI Quota Monitor**: Docks cleanly onto the Windows taskbar to track **5-hour** and **7-day** usage for both **Claude Code** and **Antigravity** (hover for full reset countdowns).
- **🎨 Flexible Layout & Multi-Monitor**: Switch between Used % / Remaining %, vertical or horizontal layouts, drag freely across monitors, and auto-adapt to Windows Light/Dark taskbar themes.
- **🐾 Taskbar Pets**: Raise multiple animated pets right beside your quota bar — **9 species** (Cat, Dog, Fish, Bird, Turtle, Frog, Pig, Duck, Plant) with breeds/coats, feeding, petting, toys, and idle interactions.
- **🪶 ~128 KB, Zero Dependencies**: Built for Windows 10/11's built-in .NET Framework 4.8 — just download one tiny `.exe` and run, no runtime installation required.
- **🔄 One-Click Auto-Update**: Checks GitHub Releases automatically on startup and lets you update anytime from the right-click menu with SHA-256 verification, keeping all settings and pets intact.

### 🚀 Quick Start

1. Download **`TaskbarQuotaBar.exe`** directly from **[Latest Release](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)** (the `.sha256` file on the release page is only used internally for update verification).
2. Place it in a permanent folder (e.g. `C:\Tools\TaskbarQuotaBar\`) and double-click to launch.
3. **Right-click** the quota bar or system tray icon to change layout, switch monitors, toggle Start with Windows, or check for updates. **Right-click** any pet to feed, play, switch breeds, or adopt more.

### 🔄 How Auto-Update Works

- **Automatic Startup Check**: Silently checks GitHub Releases shortly after launch and pops a tray notification when a newer version is available.
- **Verified Relay Swap**: Downloads the new executable, verifies its SHA-256 checksum, swaps the binary safely after exit, and relaunches automatically.
- **Settings Preserved**: All preferences and pet states are stored separately in `%APPDATA%\TaskbarQuotaBar`, so updating never resets your setup.

### ❓ FAQ

- **Windows SmartScreen warning on first run?**  
  This is an unsigned open-source personal utility. Click **More info** → **Run anyway** to launch.
- **Quota shows `--`?**  
  Make sure Claude Code is signed in (`~/.claude/.credentials.json`) or the Antigravity desktop service is running, then double-click the tray icon or right-click → Refresh.

### 🛠️ Build from Source

```powershell
.\build.ps1
```

Outputs `dist/TaskbarQuotaBar.exe` and `dist/TaskbarQuotaBar.exe.sha256`.
