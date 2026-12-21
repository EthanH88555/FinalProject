# FinalProject

第一人稱 3D 外送遊戲：玩家扮演外送員，騎著載著外送箱的機車，在中正大學校門與校園裡送餐。
地圖依照空拍圖和街景照片重現神農路、大學路一帶的店家與路口，以及校門、寧靜湖橋、校園大道、活動中心、社科院、文學院到工學院一帶；路上有會切換的紅綠燈，還有汽車、機車、腳踏車和行人等 NPC。

**線上試玩（WebGL）：<https://ethanh88555.github.io/CCU-Delivery-Hell/>**（電腦瀏覽器或橫向的手機瀏覽器）

## 遊戲內容

從首頁「開始遊戲」→「選擇模式」，有兩種玩法：

- **闖關模式**：一局連續三關外送，開局帶 **10 份餐點**。
  1. 從萊爾富出發騎到 a咖，在店門口停下、按 E 下車走進店裡取餐，回到機車上車後開始計時
  2. **第 1 關**：a咖 → 校門口圓環，限時 25 秒
  3. **第 2 關**：在寧靜湖橋前的斑馬線急煞、平衡托盤保住餐點，再過橋沿校園大道騎到活動中心，限時 20 秒；抵達後遇到研究生
  4. **第 3 關**：從活動中心出發，右轉沿工學院東側道路騎到資工館側門的黃色卸貨區停車，限時 55 秒（步行不計時）；按 E（手把 A）下車，走到資工館正門按 E／A 交餐，通過三題「收餐資格考」後進入奶蛙結局
  - 撞到行人或車輛會扣餐（行人／腳踏車 1 份、機車／汽車 2 份、卡車／公車 3 份）；第 2、3 關到站時至少要剩 6 份，否則失敗
  - 第 1、2 關路上可以撿寶物，過關時再抽一個獎勵；途中會隨機遇到闖紅燈、突然右轉、行人穿越、腳踏車群等突發狀況
- **自由模式**：沒有任務和時間限制，自由騎遍整張地圖

詳細數值與規則見 [關卡與寶物](docs/ai-reference/gameplay.md)、[外送劇情](docs/ai-reference/delivery-story.md)，所有對話與畫面文字見 [全遊戲文本](docs/全遊戲文本.md)。

## 操作方式

| 功能 | 鍵盤 | 手把 |
|---|---|---|
| 油門 | W / ↑ | RT |
| 煞車（停住後按住會倒退） | S / ↓ | LT |
| 轉向 | A / D 或 ← / → | 左搖桿 |
| 轉頭看 | 滑鼠 | 右搖桿 |
| 視角回正 | C | — |
| 喇叭 | 空白鍵 / H | X |
| 下車／上車、和店員互動、交餐 | E | A |
| 暫停選單 | Esc | Start |

- 下車後用 W / A / S / D 走路、滑鼠看。
- 寧靜湖橋前的小遊戲：按住煞車急煞，再用 A / D（或 ← / →、左搖桿）平衡托盤；失敗按 R（手把 X）重試。
- **手機**：橫向遊玩。左側搖桿轉向，右側按住油門或煞車，空白處滑動轉頭；需要下車、取餐或交餐時點「互動」，右上角可暫停。

## 開始之前

| 需要 | 說明 |
|---|---|
| **Unity 6000.6.8f1** | 請安裝**完全相同**的版本（Unity Hub → 安裝 → 安裝編輯器 → 封存版本）。版本不同會讓專案被升級，造成組員之間的衝突 |

想建置網頁版的話，安裝 Unity 時要勾選 **Web Build Support** 模組。

## 下載與開啟專案

1. 打開 GitHub Desktop → **File → Clone repository** → 選 `FinalProject` → Clone
2. 打開 Unity Hub → **Add → Add project from disk** → 選剛剛下載的 `FinalProject` 資料夾
3. 開啟專案。**第一次開啟會花幾分鐘**，因為 Unity 要重建 `Library` 資料夾（這個資料夾不會上傳到 GitHub）
4. 在 Project 視窗打開場景，按上方的 ▶ **Play**，先點一下 Game 視窗再開始操作：
   - `Assets/Scenes/MainMenu.unity`：首頁，從選擇模式開始，和實際遊戲流程相同
   - `Assets/Scenes/FirstPerson_CCU_Gate.unity`：主場景（整張地圖），直接按 Play 一律是闖關模式

## 建置與發布網頁版

網頁版放在另一個公開 repo [CCU-Delivery-Hell](https://github.com/EthanH88555/CCU-Delivery-Hell)，那裡只放建置後的檔案，不放原始碼：

1. 以 Unity 6000.6.8f1 執行 `MobileWebBuild.Build` 建置 WebGL，輸出到 `Builds/MobileWeb`（指令見 [系統與操作](docs/ai-reference/systems.md#手機瀏覽器與觸控)）
2. 執行 `Tools/deploy-pages.sh`，把 `index.html` 與 `Build/` 推到 CCU-Delivery-Hell，GitHub Pages 會自動更新
3. （可選）也要放到 Vercel 時，執行 `Tools/deploy-vercel.sh`（加 `--preview` 只產生預覽網址）。第一次先執行 `npx vercel login` 登入

## 團隊合作規則

- **兩個人不要同時修改同一個場景檔**（`.unity`）。場景檔合併很容易出錯，衝突時常常只能保留一方的修改。要改 `FirstPerson_CCU_Gate.unity` 前，先在群組說一聲
- 新內容盡量做成 **Prefab**，每個人負責不同的 Prefab 或腳本；三關共用同一張地圖，不要為了新關卡複製整個場景
- 開始工作前先 **Pull**（GitHub Desktop 的 Fetch / Pull origin），拿到大家最新的進度
- 完成一小段就 **Commit + Push**，不要累積好幾天
- 不要上傳 `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`Builds/`（`.gitignore` 已經設定好，正常操作不會上傳）
- 要加入大型素材（3D 模型、音效）前，先跟負責人確認 Git LFS 是否設定好
- 很多道路、店家、車流是由 **Tools** 選單的產生器建立的，直接在場景裡手改，下次重新產生時可能被蓋掉；改之前先查 [AGENTS.md](AGENTS.md) 索引裡對應的文件

## 專案結構

```
Assets/
├── Scenes/
│   ├── MainMenu.unity               首頁（建置時的第一個場景）
│   └── FirstPerson_CCU_Gate.unity   主場景（整張地圖，三關共用）
├── Scripts/                         遊戲程式
│   ├── （根目錄）                    機車操控與音效、送餐流程與劇情、HUD、小地圖、紅綠燈
│   ├── Menu/                        首頁、暫停選單、設定、遊戲模式
│   ├── Mobile/                      手機觸控介面與輸入
│   ├── Traffic/                     NPC 車流與行人、突發交通事件
│   └── Treasure/                    寶物與闖關進度
├── Editor/                          場景與素材的產生器（Tools 選單）、建置與測試工具
├── Prefabs/                         可重複使用的物件（玩家機車、道路、店家、樹、路燈…）
├── Resources/                       遊戲執行時才載入的資源（配樂、字型、結局動畫、寶物資料…）
├── Traffic/                         車流路網與 NPC 車輛、行人的資料
├── Treasures/                       各寶物的設定檔
├── CCU_Gate_Additions/              中正大學校門、校園大道與活動中心的素材
├── CCU_CampusBridge/                寧靜湖橋的素材
├── CCU_SocAndLib/                   社科院與文學院建築模型
├── EngineeringBuilding/             工學院建築模型
├── Models/ Trees/ Road/ Materials/  NPC 模型、樹木、道路網格、材質
├── Audio/ Fonts/ UI/                音效、字型、介面圖片
├── Settings/                        URP 渲染設定（含網頁版專用設定）
├── WebGLTemplates/                  網頁版的 HTML 樣板
└── Plugins/WebGL/                   網頁版專用的瀏覽器端程式（.jslib）
Tools/                               配樂產生、Blender 模型腳本、網頁版發布腳本
docs/                                規格文件與全遊戲文本
```

座標規則：1 單位 = 1 公尺，+z 是北方，神農一街／二街路口中心在原點。詳細的道路尺寸見 [道路與地圖規格](docs/ai-reference/roads.md)。

## 完成內容

- **地圖**：神農路、大學路與周邊道路、校門、寧靜湖橋、校園大道、活動中心、社科院、文學院、工學院一帶
- **路口設施**：分隔島、斑馬線、停止線、路面標線、會切換的紅綠燈與行人號誌
- **店家**：神農路一帶的路邊店家與招牌
- **機車**：可騎乘的外送機車（騎士視角、壓車、引擎聲、撞擊反應）
- **NPC**：車流與行人（汽車、機車、腳踏車、等紅燈過馬路、午餐人潮）
- **介面**：首頁、選擇模式、暫停選單與設定（音量、滑鼠靈敏度、全螢幕）、小地圖導航
- **闖關模式**：三關外送、劇情對話、下車取餐、橋前救餐小遊戲、寶物、突發交通事件、收餐資格考與奶蛙結局
- **自由模式**：不限時間自由騎乘整張地圖
- **平台**：網頁版（WebGL）已上線並做過效能優化，支援鍵盤滑鼠、手把與手機觸控

## 未來可以再加強

- 補齊缺少街景照片的店家與周邊建築
- 其他路口的行人號誌與倒數計時器、窄巷車流
- 在更多手機實機上測試觸控操作與效能

詳細紀錄見 [待辦清單](docs/ai-reference/backlog.md)。

## 使用 AI 工具（Claude Code / Codex）

**Codex** 與 **Claude Code** 都直接讀取專案根目錄的 [AGENTS.md](AGENTS.md)（專案沒有 `CLAUDE.md`），詳細規格與操作流程依檔內索引查閱 `docs/ai-reference/`。專案規則有變動時**只要改 `AGENTS.md`**，詳細規格改在 `docs/ai-reference/` 對應的文件。
