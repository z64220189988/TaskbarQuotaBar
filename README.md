# TaskbarQuotaBar

Windows 工作列 AI 額度監控條與電子寵物小工具。

## 功能特色

- **即時監控 AI 額度**：同時顯示 Claude Code 與 Antigravity 的 5 小時與 7 天額度（含剩餘／已用切換、上下／左右排法、多螢幕與自由拖曳）。
- **工作列電子寵物**：9 種寵物（貓、狗、魚、鳥、烏龜、青蛙、豬、鴨、盆栽）可同時飼養與互動，設定與狀態自動儲存在本機。
- **免安裝環境、不到 1 MB**：採用 Windows 10／11 內建的 .NET Framework 4.8，下載單一執行檔點開就能直接跑。
- **一鍵自動更新**：開機啟動時自動檢查 GitHub 最新發行版並跳出通知，也可隨時從右鍵選單點「檢查更新」一鍵下載、核對驗證碼、替換重開（設定與寵物完整保留）。

## 下載與使用

1. 到 [Releases](https://github.com/z64220189988/TaskbarQuotaBar/releases/latest) 下載 `TaskbarQuotaBar.exe`。
2. 直接點兩下執行即可（可放任意資料夾，建議放進固定資料夾再開啟「開機自動啟動」）。
3. 在額度條或右下角系統匣圖示按右鍵，可切換顯示方式、螢幕、寵物設定或檢查更新。

## 自行編譯

```powershell
.\build.ps1
```

編譯產物會輸出在 `dist/TaskbarQuotaBar.exe` 與 `dist/TaskbarQuotaBar.exe.sha256`。
