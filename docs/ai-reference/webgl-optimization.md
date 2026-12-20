# WebGL 效能優化紀錄（2026/12/20）

上架前的 WebGL 效能盤點與優化，已完成兩輪並合併到 main。第一輪分兩條互不重疊的工作線：A 線（場景渲染，Codex）與 B 線（設定、建置大小、素材匯入、執行期程式，Gemini），由 Claude 合併、驗證；第二輪只改設定與網頁範本。下面保留當時的基準、工作項目與驗證結果，方便日後追查。

## 基準（2026/12/20，Editor 開啟主場景、非 Play 模式量測）

| 項目 | 數值 | 說明 |
|---|---|---|
| 啟用中的 MeshRenderer | 17,949 | 只有 630 個標成 Batching Static，幾乎沒有靜態合批 |
| 投射陰影的 renderer | 14,322 | 包含樹的 LOD1/LOD2、上千個小方塊 |
| 三角形（所有 LOD 加總） | 約 1,426 萬 | 樹 948 棵 ×3 LOD 約 696 萬；校園植樹 699 棵 ×3 LOD 約 370 萬 |
| 內建 Cube renderer | 8,341 個 | 沒有 LOD、不是 static（例如 `DistrictRoads/DaxueRoad_Ext/Trees_W/PlanterLamp/Rung`） |
| 內建 Sphere renderer | 453 個 | `CCU_CampusBridge_Additions/Lakeside_Planting_And_Paths/*/Broad_Crown`，每個 768 面、沒有 LOD |
| 路邊停放機車 `StreetScooter` | 130 台 | 每台約 2k 面、沒有 LOD；停放汽車 Body 有 LOD |
| LODGroup | 1,713 | |
| 材質 | 373 個（URP Lit 348 個） | SRP Batcher 已開 |
| 世界空間 TMP | 260 個 | |
| Occlusion Culling | 未烘焙（資料大小 0） | 相機 `useOcclusionCulling` 已勾 |
| URP（所有品質等級共用 `UniversalRP`） | MSAA 4×、HDR、Soft Shadows、陰影距離 120 m、2 層、2048 | WebGL 預設品質等級 3（High，lodBias 1）；手機版另由 `GameSettings.ApplyMobileQuality` 執行期降級 |
| Player（WebGL） | Managed Stripping Minimal、IL2CPP Release、Gzip、Decompression Fallback | |
| 建置（`Builds/MobileWeb`，未精簡） | data 58.9 MB、wasm 10.6 MB（gzip 後） | `com.unity.ai.inference` 約 9.5 MB 被打進建置 |
| 字型 | `NotoSansTC-Bold-UI SDF` 8.1 MB、`-Treasure SDF` 8.2 MB、`-Shops SDF` 4.2 MB | |
| 音樂 | 17 個，Vorbis 品質 1.0、Decompress On Load | 總計約 9.4 MB |

執行期程式（`TrafficSystem`、HUD 等）先前已做過配置與 GC 優化，CPU 端不是主要瓶頸；主要成本在 **draw call 數、陰影 pass、三角形數** 與 **下載大小**。

## A 線：場景渲染（已完成）

以下是當時的工作項目；實際結果見「驗證結果」。

- **A1 小物件陰影與距離剔除**：擴充 `Assets/Editor/ScenePerformancePass.cs`（「Tools → 效能 → 套用場景最佳化」）。① 樹與植栽的 LOD1/LOD2 改用 `ShadowCastingMode.Off`（LOD0 保留）；② 包圍盒最長邊 < 0.6 m 的小物件不投陰影；③ 對沒有 LODGroup 的小型細節物件（燈柱零件、欄杆、花台方塊、停放機車等，依包圍盒大小判斷）加只負責剔除的 LODGroup（例如畫面佔比 < 1.5% 時不畫），或改用既有 `_Far` 網格。仍需可重複執行、第二次無變更，略過 `Player`、`PlayerMotorcycle`、`Traffic`、寶物與執行期會移動的物件。
- **A2 靜態合批**：為不會移動的環境物件設定 Batching Static。先列出執行期會移動、切割、讀頂點或換網格的物件並排除（`PlayerMotorcycle`、`Traffic` 與 `TrafficSystem` 產生物、寶物、`GateEntranceSequence`／`DeliveryStory` 會動的角色與欄杆、咖啡店 `a咖美食_阿梅簡餐`、`DeliveryFrog`、`StreetColliders` 產生物）。**注意記憶體**：靜態合批會把每個實例的網格複製一份，樹（3 LOD × 1,650 棵）不要合批，優先合批「數量多、面數少」的物件（Cube、路面標線、欄杆）。比較合批前後的 data 大小與 Editor Stats 的 Batches／SetPass。若 `StreetCollidersBuilder` 依賴非合批狀態，確認它仍是在 Editor 非 Play 狀態讀取。
- **A3 高面數重複物件**：`Lakeside_Broadleaf_Tree/Broad_Crown` 等 453 個內建 Sphere 換成低面數球體（比照 `Flower_Bed` 的低面數做法，產生到新的 `.asset`，原網格保留）；停放機車 `StreetScooter` 130 台加 LOD（用 Blender 匯出的 `_Far` 或簡化版）。改動若由產生器維護（`CCU_CampusBridge` 或 `TrafficBuilder` 等），同步修改產生器。
- **A4 樹的 LOD 距離**：檢查 `Tree.prefab` 與校園植樹的 LOD 切換比例在 WebGL 預設品質（lodBias 1）下是否合理，必要時把 LOD0 距離縮短、cull 距離配合霧。不重建樹木模型與貼圖。
- **A5（可選，量得到效果才保留）Occlusion Culling**：烘焙並比較資料大小與城市街道視角的 renderer 數；資料大於 5 MB 或效果不明顯就不保留並記錄結果。
- 完成後依 `AGENTS.md`：有新增／移動會擋路物件才跑「更新街道物件碰撞」，只改渲染屬性不需要；不需重跑路網與小地圖（外觀不變），若外觀改變則重跑小地圖。

## B 線：設定、建置大小、素材匯入、程式（已完成）

不改任何場景檔。以下是當時的工作項目；實際結果見「驗證結果」。

- **B1 WebGL 專用 URP 資產**：複製 `UniversalRP.asset` 為 `UniversalRP_Web.asset`（含對應的 Renderer 設定），只指派給 WebGL 預設的品質等級（或新增一個 WebGL 專用等級並設為 WebGL 預設），桌機 Editor／Standalone 畫質不變。建議值：MSAA 2×、HDR 關（Bloom 強度為 0，確認 `LookBuilder` 的 Tonemapping 在 LDR 下的觀感並截圖比較）、陰影距離 80 m、陰影圖 2048→1024 或保留 2048 但 Soft Shadows 用 Low、Additional Lights 若場景只有一盞方向光就關掉。確認 `GameSettings.ApplyMobileQuality` 複製 URP 設定的邏輯改用目前生效的資產，不會拿錯。
- **B2 建置大小**：① Managed Stripping Level Minimal → Medium（必要時加 `Assets/link.xml` 保護反射用到的型別），用 batchmode 建置確認無執行期 `MissingMethodException`；② 找出被打進建置但遊戲未使用的套件／模組（2D 系列、`com.unity.visualscripting`、`com.unity.learn.iet-framework`、`Assets/Welcome`、未使用的內建模組如 Cloth、Terrain、Vehicles、XR、VR、Wind、Video 等）。**`com.unity.ai.assistant`／`com.unity.ai.inference`／`com.unity.pipeline` 不要移除**（Editor 與 AI 工具會用），只調查能否讓 inference 不進建置並在報告中說明。移除前用 grep 確認專案沒有引用。
- **B3 字型圖集**：調查 `NotoSansTC-Bold-UI SDF` 與 `-Treasure SDF`（各 8 MB）的圖集尺寸、字元數與重疊；若能在不缺字的前提下縮小（例如合併重複字元、Atlas 4096→2048 多頁、移除未用的 Fallback），依 `docs/ai-reference/systems.md`／`shops.md` 的字型流程處理，保留所有既有字元。做不到就只寫調查結果。
- **B4 音訊匯入**：`Assets/Resources/Music` 與 `BossAudio` 的 Vorbis 品質 1.0 → 0.5～0.6，`BattleCatsClear.ogg` 改 Force To Mono（若無立體聲需求）。比較建置大小。WebGL 由瀏覽器解碼，Load Type 不必改。
- **B5 貼圖**：`homePage.jpg`、`2d-template.png`（若未使用就從建置排除）、活動中心看板等大圖加 WebGL 覆寫上限；UI 貼圖維持無 mipmap。
- **B6 執行期程式**：用 Editor Profiler（Deep Profile 關）在自由模式與闖關模式各跑 30 秒，列出每幀 GC Alloc > 0 的呼叫並修正；`Object.FindObjectsByType(..., FindObjectsSortMode)` 已過時，改成新版 overload。尊重 `PauseMenu.IsPaused`、`CursorLock`、不使用 `OnAudioFilterRead` 與多執行緒。
## 驗證結果（2026/12/20，分支 `perf/webgl-verify` = A 線 `perf/codex-scene` + B 線 `perf/gemini-settings`）

| 項目 | 優化前 | 優化後 |
|---|---:|---:|
| 啟用且 enabled 的 MeshRenderer | 11,619 | 11,749（+130 台停放機車遠景 LOD） |
| 投影 renderer | 7,992 | 5,416（−32%） |
| Batching Static | 630 | 1,991（只限 ≤100 頂點的道路零件） |
| LODGroup | 1,713 | 3,039（新增 1,196 個小零件剔除群組＋機車） |
| 出生點 Draw Calls（Editor） | 1,673 | 1,507（−10%） |
| WebGL data（Gzip，未精簡） | 58.9 MB | 43.1 MB |
| WebGL wasm（Gzip） | 10.6 MB | 9.0 MB |
| 建置總大小 | 66.4 MB | 49.9 MB（−25%） |

- 基準表上方的 17,949 個 MeshRenderer 含 6,330 個 `enabled = false` 的元件，上表改以實際會畫的 renderer 計算。
- Editor 編譯 0 錯誤；Play 模式（品質等級 WebGL／`UniversalRP_Web`）0 錯誤 0 警告，訂單卡字型無缺字。
- WebGL 批次建置成功；headless Edge（SwiftShader）首頁、自由模式、騎乘 0 主控台錯誤，Managed Stripping Medium 沒有出現 `MissingMethodException`。截圖：`FinalProject-WebGLBuild/qa/t_verify/`。
- `ActivityCenterName`／`ActivityBusStop` 的 Sprite 警告是既有問題（原圖 1024×100／90，Sprite 範圍設 220／200 高），不是本次造成；這兩張的 WebGL 上限維持 1024 以保留看板字。
- A5 Occlusion Culling 烘焙約 398 KiB、量不到改善，未保留。`com.unity.ai.inference` 仍會打包約 9.5 MB（未壓縮），要排除需另行決定。
- **未驗證**：實機 FPS（桌機瀏覽器、手機 Safari／Chrome）、闖關三關全程與 a咖店內燈光（WebGL 每物件附加光源上限改 2）、Vorbis 0.55 音樂聽感、`-slimMeshes -astc` 手機版建置。SwiftShader 截圖不能代表 GPU 效能。

## 第二輪（2026/12/20，分支 `perf/gemini-webgl2`，Gemini 實作、Claude 驗收後合併 main）

只改設定與網頁範本，不動場景；桌機 Editor／Standalone 用的 `UniversalRP.asset` 不變。

| 項目 | 改動 | 檔案 |
|---|---|---|
| C1 桌機解析度倍率 | 非手機也限制 `config.devicePixelRatio`：渲染長邊約 1920 px、倍率 1～裝置值 | `Assets/WebGLTemplates/Delivery/index.html` |
| C2 初始記憶體 | `webGLInitialMemorySize` 32 → 256 MB | `ProjectSettings/ProjectSettings.asset` |
| C3 陰影 | 2 層 80 m → 1 層 60 m（軟陰影 Low 保留；手機版仍由 `ApplyMobileQuality` 降為 1 層 45 m） | `Assets/Settings/UniversalRP_Web.asset` |
| C4 LOD 漸變 | `m_EnableLODCrossFade` 1 → 0；只有 5 個樹 Prefab 用 CrossFade，樹 shader 的 `LOD_FADE_CROSSFADE` 都有 `#if` 保護，關掉後改為直接切換 | `Assets/Settings/UniversalRP_Web.asset` |

驗收（headless Edge／SwiftShader，1280×720）：
- 模擬 Retina（devicePixelRatio 2）：canvas 寬度由 2560 降為 1920，畫面與 UI 文字正常；首頁、自由模式、騎乘 0 主控台錯誤。
- WASM heap：舊版 32 MB 起跳，進自由模式後成長到 362 MB、騎乘後 435 MB；新版 256 MB 起跳，進自由模式後 369 MB，騎乘後不再成長。主場景本來就需要 360 MB 以上，256 MB 初始值不會提高峰值，只會減少成長次數。
- 建置（Gzip，未精簡）：data 44.5 MB、wasm 9.0 MB、總計 51.2 MiB。data 比第一輪的 43.1 MB 大，是因為 main 新增了社科院／文學院等內容，本輪設定不增加資源。
- 已知限制：C1 的倍率只在載入時計算一次，小視窗開啟後再全螢幕會沿用較高倍率；需要時可在 `resize` 時更新 `game.Module.devicePixelRatio`。
- **未驗證**：真機 FPS（桌機 Retina、手機）、iOS Safari 在 256 MB 初始記憶體下的穩定度、樹木 LOD 硬切換在實際騎乘的觀感。

## 早期網頁版問題

2026/12/13 WebGL 建置實測（headless Edge／Apple M3 Pro，兩種模式都能玩、60 FPS），2026/12/18 重新建置複測：

- 已修：瀏覽器拒絕滑鼠鎖定（例如按 Esc 後 1 秒內又點畫面）時，`requestPointerLock()` 的 Promise 沒處理，會跳出「An error occurred running the Unity content」對話框；現在 `Assets/Plugins/WebGL/PointerLockGuard.jslib`（由 `CursorLock` 在啟動時安裝）吃掉拒絕，游標維持放開，下次點畫面再鎖。
- 不是錯誤：Bloom 從 2026/12/09 起強度就是 0（`LookBuilder.BloomIntensity`，避免頭燈把路面洗白），Editor 與建置版都沒有 Bloom；12/13 記成被 shader stripping 剝掉是誤判。之後若要開 Bloom，需確認建置版有包含 Bloom 變體（URP 的 Strip Unused Post Processing Variants 可能不會計入掛在 URP 設定檔上的 Profile）。
- 12/18 未重現：從首頁按開始到主場景出現約 1.7 秒、最長停頓 0.37 秒（GPU）；改用軟體繪圖（SwiftShader）最長停頓 2.5 秒。12/13 記錄的停在 100% 約 8～14 秒，需在較慢的電腦或 GitHub Pages 上實測再確認。
- 已改：壓縮改 Gzip 並開 Decompression Fallback，伺服器沒設定壓縮標頭（例如 GitHub Pages）也能載入；代價是瀏覽器要自己解壓，本機測試開頁到可用從 0.7 秒變 2.0 秒。

## 剩下的候選

未做：放寬靜態合批頂點上限或依區塊合併網格、世界空間 TMP 遠處剔除（需改主場景與 `ScenePerformancePass`）；建置時排除 `com.unity.ai.inference`（需小組決定）；`webGLExceptionSupport` 改 None（上架前再評估）。
