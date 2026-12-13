# TaskbarQuotaBar

[English](README.md) | 繁體中文

把 Claude Code 跟 Antigravity 的額度直接嵌在 Windows 工作列上，旁邊可以順便養幾隻小寵物。

單一執行檔（約 128 KB），吃 Windows 10／11 內建的 .NET 4.8，下載點開就能跑，不用另外裝環境。

**[下載最新版 TaskbarQuotaBar.exe](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest/download/TaskbarQuotaBar.exe)**　・　[查看所有版本](https://github.com/z64220189988/TaskbarQuotaBar/releases)

---

## 📊 功能

- 同時顯示 Claude Code 與 Antigravity 的 5 小時與 7 天額度，滑鼠移過去會顯示重置倒數
- 可切換已用／剩餘百分比、上下或左右排法，支援多螢幕與拖曳定位，會跟著工作列深淺色變換
- 旁邊可開啟工作列寵物區，有貓、狗、魚、鳥、烏龜、青蛙、豬、鴨、盆栽 9 種，可餵食、互動、換花色
- 開機啟動時會自動檢查 GitHub 新版並跳通知，右鍵點「檢查更新」就能直接下載替換並重開

## 🚀 使用方式

1. 下載 `TaskbarQuotaBar.exe`（發行頁上的 `.sha256` 是給自動更新比對用的，不用載）。
2. 放進可以寫入的固定資料夾（例如「文件」，不要放 Program Files，不然沒辦法自動更新）後點兩下打開即可；第一次若跳出 Windows 保護視窗，點「其他資訊 → 仍要執行」。
3. 在額度條或右下角圖示按右鍵可調整顯示方式、切換螢幕、開關開機啟動或檢查更新；在寵物身上按右鍵可互動或新增寵物。

設定與寵物紀錄存在 `%APPDATA%\TaskbarQuotaBar`，更新執行檔不會洗掉。

## ❓ 額度顯示 `--`

滑鼠移到額度條上會寫原因。

- **Claude Code**：額度條顯示 Claude 目前用的帳號。某個帳號第一次顯示「--」時，點一下額度條，在瀏覽器按授權就好；之後在 Claude 桌面版怎麼切帳號，額度條都會自己跟著換（命令列登入過的帳號不用再點）
- **Antigravity**：確認 Antigravity 桌面端有開著

額度條只顯示這台電腦有的 AI。確認後雙擊圖示或右鍵點「立即重新整理」就會重新抓取。

## 🛠️ 自行編譯

```powershell
.\build.ps1
```

編譯完會在 `dist/` 產出 `TaskbarQuotaBar.exe` 與 `TaskbarQuotaBar.exe.sha256`。
