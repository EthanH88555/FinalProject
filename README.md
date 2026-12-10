# FinalProject

第一人稱 3D 外送遊戲：玩家扮演外送員，騎著後座載著保冰箱的機車，在台灣的街道上送餐。
場景依照真實路口的照片製作，包含四線道、中央分隔島、機車停車格、會切換的紅綠燈。

## 開始之前

| 需要 | 說明 |
|---|---|
| **Unity 6000.6.8f1** | 請安裝**完全相同**的版本（Unity Hub → 安裝 → 安裝編輯器 → 封存版本）。版本不同會讓專案被升級，造成組員之間的衝突 |

想建置網頁版的話，安裝 Unity 時要勾選 **Web Build Support** 模組。

## 下載與開啟專案

1. 打開 GitHub Desktop → **File → Clone repository** → 選 `FinalProject` → Clone
2. 打開 Unity Hub → **Add → Add project from disk** → 選剛剛下載的 `FinalProject` 資料夾
3. 開啟專案。**第一次開啟會花幾分鐘**，因為 Unity 要重建 `Library` 資料夾（這個資料夾不會上傳到 GitHub）
4. 在 Project 視窗打開 `Assets/Scenes/FirstPerson_CCU_Gate.unity`
5. 按上方的 ▶ **Play**，先點一下 Game 視窗再開始操作

## 操作方式

| 按鍵 | 功能 |
|---|---|
| W / ↑ | 油門 |
| S / ↓ / 空白鍵 | 煞車（停住後按住會慢慢倒退） |
| A / D 或 ← / → | 轉向 |
| 滑鼠 | 轉頭看 |
| C | 視角回到正前方 |
| Esc | 放開滑鼠游標（再點一下畫面恢復） |

手把：RT 油門、LT 煞車、左搖桿轉向、右搖桿轉頭。

## 團隊合作規則

- **兩個人不要同時修改同一個場景檔**（`.unity`）。場景檔合併很容易出錯，衝突時常常只能保留一方的修改。要改 `FirstPerson_CCU_Gate.unity` 前，先在群組說一聲
- 新內容盡量做成 **Prefab**，每個人負責不同的 Prefab 或腳本
- 開始工作前先 **Pull**（GitHub Desktop 的 Fetch / Pull origin），拿到大家最新的進度
- 完成一小段就 **Commit + Push**，不要累積好幾天
- 不要上傳 `Library/`、`Temp/`、`Logs/`、`UserSettings/`（`.gitignore` 已經設定好，正常操作不會上傳）
- 要加入大型素材（3D 模型、音效）前，先跟負責人確認 Git LFS 是否設定好

## 專案結構

```
Assets/
├── Scenes/FirstPerson_CCU_Gate.unity  主要場景（整張地圖）
├── CCU_Gate_Additions/        中正大學校門的素材
├── Scripts/                   遊戲程式（機車、引擎聲、HUD、紅綠燈）
├── Prefabs/                   可重複使用的物件（玩家機車、路邊機車、樹、路燈、石椅…）
├── Materials/                 材質
├── Road/                      道路用的貼圖與網格
└── UI/HUD/                    畫面介面圖示
```

座標規則：1 單位 = 1 公尺，+z 是北方，路口中心在原點。詳細的道路尺寸見 [道路與地圖規格](docs/ai-reference/roads.md)。

## 目前進度

- [x] 十字路口（四線道、分隔島、斑馬線、停止線、路面箭頭）
- [x] 人行道（地磚、導盲磚、植栽、石椅、凹入式機車停車格）
- [x] 可騎乘的外送機車（騎士視角、壓車、引擎聲）
- [x] 時速表 HUD
- [x] 會自動切換的紅綠燈
- [ ] 路邊店家
- [ ] 路人（隨機行為、等紅燈過馬路）
- [ ] 送餐玩法、上下車
- [ ] 網頁版（引擎聲需改為網頁相容的做法）、手機觸控操作

## 使用 AI 工具（Claude Code / Codex）

專案根目錄的 [AGENTS.md](AGENTS.md) 記錄 AI 工作規則；詳細規格與操作流程依檔內索引查閱 `docs/ai-reference/`：

- **Codex** 與 **Claude Code** 都會直接讀取 `AGENTS.md`（專案沒有 `CLAUDE.md`）

專案規則有變動時，**只要改 `AGENTS.md`**；詳細規格改在 `docs/ai-reference/` 對應的文件。
