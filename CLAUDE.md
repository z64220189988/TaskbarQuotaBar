# TaskbarQuotaBar 專案說明

把 Claude Code 和 Antigravity 的額度嵌在 Windows 工作列上，旁邊有寵物區。公開在 GitHub，別人下載就用。

## 這是給別人用的：每次改完都要照這份清單測

別人的電腦跟開發者這台不一樣。下面每一種狀況，改完都要確認不會出事；這台做不出來的，用測試模式模擬。
寫程式時不准把這些當成固定值：都要每次去問 Windows、問 Claude「現在實際是怎樣」。

- **帳號**：Claude 換過帳號、只用桌面版沒用過命令列、設定資料夾搬到別處（環境變數 CLAUDE_CONFIG_DIR）
- **有哪幾家 AI**：只有 Claude、只有 Antigravity、兩家都沒有、Antigravity 關掉
- **畫面縮放**：100%、125%、150%、200%
- **螢幕**：一台、兩台、三台以上；副螢幕沒有工作列
- **工作列**：圖示置中／靠左、有沒有小工具區、自動隱藏、放在上方或左右兩側
- **系統語言**：中文顯示中文，其他一律英文
- **放在哪個資料夾**：可寫入、不能寫入（例如 Program Files）
- **版本**：版本號只寫在專案設定檔一個地方，程式讀執行檔本身

規格寫在 `docs/PLAN-*.md`，改功能前先讀、改完照裡面的測試項目走一遍。

## 開發與上線

- 打包：`.\build.ps1`（加 `-Launch` 會換掉本機安裝的版本並重開）
- 本機安裝位置：`%LOCALAPPDATA%\Programs\TaskbarQuotaBar\`；設定和紀錄：`%APPDATA%\TaskbarQuotaBar\`
- 測試模式：`--test-fetch`（抓一次額度印出來）、`--test-layout`（模擬各種工作列算擺放位置）、`--test-update`、`--test-render 資料夾`（四種排法 × 深淺色 × 各種狀態畫成圖，改額度條長相後逐張看；環境變數 TQB_LANG=en 看英文版）；環境變數 TQB_ACCOUNTS_DIR 指到空資料夾，可以模擬「沒有任何點額度條登入過的帳號」而不動到真的那份；TQB_HANG=網址片段 讓第一個符合的請求永遠不回來，看它會不會自己恢復
- 發版：改專案設定檔的版本 → 打包 → commit、push → `gh release create vX.Y.Z dist\TaskbarQuotaBar.exe dist\TaskbarQuotaBar.exe.sha256`；
  發完確認 GitHub 上最新版是這版，而且舊版開起來會跳「有新版」
