# FinalProject — AI 工作說明（Claude Code / Codex 共用）

本檔是 AI 工作規則的正本，Claude Code 與 Codex 都直接讀取本檔（專案沒有 `CLAUDE.md`）。詳細規格與操作流程依下方索引查閱，不必每次載入全部文件。

## 專案與技術環境

- 地圖依 `Reference/` 的空拍圖與街景照片重現；新增區域沿用已確認的照片與小組決定。
- 主要目標是 WebGL／GitHub Pages（github.io），桌機與手機瀏覽器都支援；改動 UI 或操作時需兼顧觸控，見 [系統與操作](docs/ai-reference/systems.md#手機瀏覽器與觸控)。
- Unity **6000.6.8f1**、URP Universal（3D）Renderer；版本以 `ProjectSettings/ProjectVersion.txt` 核對，不自行升級。
- 使用新版 Input System，禁止舊版 `Input.GetKey` 等 API。沿用現有 `Keyboard.current`／`Gamepad.current` 寫法；需要輸入綁定、觸控或重新映射時可使用 Input Actions 等新版功能。
- UI 使用 uGUI + TextMeshPro（Screen Space Overlay）。
- 主場景：`Assets/Scenes/FirstPerson_CCU_Gate.unity`；首頁：`Assets/Scenes/MainMenu.unity`。
- 三關連續、共用同一張地圖；新區域優先做成 Prefab 加入主場景，不為每關複製整個場景。

## 溝通與自主工作

- 用繁體中文回答。說明 Editor 操作時寫出具體路徑，例如「Hierarchy 點選 X → Inspector 找 Y」。
- 改動場景或刪除物件前，先簡短說明影響範圍。
- 使用者已授權的任務，例行實作、局部修正與驗證可自行完成，不必反覆確認。
- 缺少必要資訊、需要決定尚未定案的玩法，或將覆蓋不在授權範圍內的組員成果時，才針對該部分詢問；其餘不受阻的工作繼續進行。
- 回報時說明改了什麼、做了哪些驗證、還有哪些未驗證；只有診斷時，明確說明沒有修改檔案。

## 場景與產生器

- 修改或儲存場景前，確認 `Application.isPlaying == false`，且 Editor 沒有正在進入 Play 模式。
- 兩人不要同時修改同一個場景檔。使用者告知有人正在修改某場景時，該場景只做唯讀檢查。
- 只讀檢查、獨立腳本與不寫入場景的 Prefab 修改可先進行。會自動儲存場景的選單／工具也適用上述協調規則。
- 預設局部修改，保留場景覆寫與組員手動調整。變更會由產生器維護的內容時，同步修正產生器，避免下次重建復原。
- 執行產生器前，確認會重建哪些 Prefab、網格、材質及場景實例。優先使用既有的局部重建或 `BuildPrefabOnly()`；僅在該工具確實提供此功能時使用。
- 任務明確需要整體重建時，先檢查並說明覆寫範圍，保留需保護的成果；不要直接還原整個場景或蓋掉不相關修改。
- 已停用的範本與原始網格保留；裁切網格優先建立複本。刪除它們需有涵蓋該範圍的任務授權。

## WebGL 與執行期整合

- 以下限制適用於遊戲執行期：不新增依賴 `OnAudioFilterRead` 或多執行緒的功能，避免每幀大量配置記憶體；Editor 與離線素材工具依其執行環境選擇實作。
- 新的操控腳本需尊重 `PauseMenu.IsPaused`；滑鼠靈敏度套用 `GameSettings.MouseSensitivity`。
- 游標鎖定統一呼叫 `CursorLock.Set(true/false)`，避免直接寫 `Cursor.lockState`。
- `PauseMenu`、`TreasureSystem` 由執行期自動產生，新增功能前先檢查既有初始化方式，避免在場景放入重複實例。
- 新增 TMP 文字時檢查對應字型子集與圖集是否含所有新字，保留既有字元；依相關文件更新，不為補字直接重建無關內容。

## 世界與美術的共通規格

- 1 Unity 單位 = 1 m；+z = 北、+x = 東。神農一街／二街路口為原點。
- 神農路既有路口位置是小組確認的基準，其他道路配合它；不要因地圖量測略有差異就自行搬動。
- 所有道路的白色車道虛線及黃／白分向虛線：長 **4 m**、間隔 **6 m**。路口導引短虛線另依規格（0.5 m／0.5 m）。
- 店家與招牌採模型、純色材質與 TMP 文字，不貼街景照片或 Logo 圖檔；真實店名與配色可依照片使用。
- 上述店家規則不限制首頁背景照片；樹木、地磚等程式產生貼圖依各自規格維護。
- 尚未決定的玩法，不自行定案；先完成不依賴這些決定的部分。

## 變更後的必要更新與驗證

- 道路、路口、斑馬線或號誌變更：檢查道路、停止線、號誌與路網的對應，只修改受影響的資料，再執行「Tools → 交通 → 只更新路網」。
- 地圖的道路、建築或鋪面外觀變更：執行「Tools → 小地圖 → 重新產生小地圖」；新區域超出範圍時同步調整 `WorldRect`。
- 街上新增或移動會擋路的小物件（路障、立牌、燈柱等）時：執行「Tools → 地圖 → 更新街道物件碰撞」（只寫入 `Assets/Resources/StreetColliders.asset`，不改場景）。
- 新增／移動地面、道路、區域或出生點等使可達範圍改變時：執行「Tools → 地圖 → 重新產生自動邊界牆」，再用「檢查地圖邊界」確認沒有缺口。
- 上述工具若會寫入主場景，先遵守場景協調規則；不能執行時，明確列出待完成的更新，不宣稱已完成。
- 依改動範圍驗證：程式變更檢查編譯與相關功能；道路／碰撞變更檢查實際通行；畫面／UI 變更檢查截圖、文字與缺字。歷史測試紀錄不能代替本次驗證。
- 只改文件時檢查內容、連結與差異，不必啟動 Unity 或重建資產。

## Git 與團隊合作

- 開始前檢查分支與工作區，保留使用者尚未提交的修改；需要同步遠端時，在工作區狀態允許且任務需要的情況下再 Pull。
- Commit／Push 依本次任務或既有明確授權執行，單純檢查與修改不自動觸發提交或推送。
- 不提交 `Library/`、`Temp/`、`Logs/`、`UserSettings/`。新增大型模型、音效等二進位素材前，檢查 Git LFS 設定。
- 新內容盡量拆成獨立 Prefab／腳本，減少多人同時修改主場景。

## 按任務查閱的文件

修改對應系統前，先讀相關文件及目前程式；跨系統變更再補讀相關項目。

| 任務 | 參考文件 | 主要程式／入口 |
|---|---|---|
| 神農路、大學路、周邊道路、號誌、圓角、邊界 | [道路與地圖](docs/ai-reference/roads.md) | `ShennongRoadBuilder`、`DistrictRoadsBuilder`、`SignalKit`、`CornerKit`、`MapBoundaryBuilder` |
| 校園大道標線、貼地、校園側人行道與圍牆、資工館外牆、建築館名、管理學院正背面 | [校園設施](docs/ai-reference/campus.md) | `CampusAvenueBuilder`、`CampusGroundingBuilder`、`CampusFrontageBuilder`、`CsieFacadeBuilder`、`CampusHallNamesBuilder`、`ManagementFacadeBuilder` |
| 店家、招牌、店名字型 | [路邊店家](docs/ai-reference/shops.md) | `ShennongShopsBuilder` 與其分檔 |
| 樹木、材質、光影與後處理 | [樹木與畫面](docs/ai-reference/visuals.md) | `TreeBuilder`、`LookBuilder`、`SkyBuilder` |
| 場景、音訊、首頁、暫停、小地圖、操作、手機觸控 | [系統與操作](docs/ai-reference/systems.md) | `Assets/Scripts/`、相關 Editor Builder |
| NPC 車流、行人、路網、碰撞反應 | [車流與行人](docs/ai-reference/traffic.md) | `TrafficBuilder`、`Assets/Scripts/Traffic/` |
| 關卡、寶物效果與整合介面 | [關卡與寶物](docs/ai-reference/gameplay.md) | `TreasureBuilder`、`Assets/Scripts/Treasure/` |
| 外送劇情、取餐／交餐、資格考、奶蛙結局、配樂 | [外送劇情](docs/ai-reference/delivery-story.md) | `DeliveryStory`、`DeliveryFinalQuiz`、`DeliveryMusic` |
| 介面外觀：配色、單據卡片、按鈕、HUD 面板、介面圖形 | [介面設計](docs/ai-reference/ui-design.md) | `UiKit`、`UiKitBuilder`、`MainMenuBuilder`、`DeliveryHUD` |
| 遊戲內對話與畫面文字 | [全遊戲文本](docs/全遊戲文本.md) | 修改文本後需同步改程式，Markdown 不會自動套用 |
| WebGL 效能、建置大小、網頁畫質設定 | [WebGL 優化紀錄](docs/ai-reference/webgl-optimization.md) | `ScenePerformancePass`、`MobileWebBuild`、`UniversalRP_Web` |
| 待辦、未完成系統與缺少的參考照片 | [待辦清單](docs/ai-reference/backlog.md) | 開始相關任務時核對現況 |

## 文件維護

- 工作與授權規則改在本檔；尺寸、工具流程、設計表與歷史背景改在對應參考文件，避免持續膨脹主檔。
- 參考文件中的「目前」、效能數字及測試結果只代表紀錄當時，不是即時保證。
- 最新使用者要求與已確認的小組決定優先；實作狀態需核對程式、Prefab 與場景。規格與現況不一致時，先區分未實作、過期文件或程式缺陷，再修正相關內容。
- 具體任務完成後，只更新受影響的規格、狀態與待辦，不重複抄寫整段修改歷史。
