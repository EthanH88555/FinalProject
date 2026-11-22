# FinalProject — AI 工作說明（Claude Code / Codex 共用）

> 這是唯一的正本。`CLAUDE.md` 只是引用這個檔案，規則請改在這裡。

## 專案概要
- 第一人稱 3D 遊戲：玩家是**外送員**，騎機車（速克達，後座有保冰箱）在台灣街道上送餐。
- 目前場景是依實際路口的照片（衛星圖＋街景）重現的十字路口；之後新增內容也以照片為準。
- 最終要做成**網頁版（WebGL）**放上 itch.io 讓玩，之後可能支援手機。

## 溝通方式
- 用**繁體中文**回答。
- 組員多為 Unity 初學者：說明 Editor 操作時要具體，例如「Hierarchy 點選 X → Inspector 找 Y」。
- 改動場景或刪除東西前，先說明會影響什麼。

## 技術環境
- Unity **6000.6.8f1**、URP、**新版 Input System**（只用 `Keyboard.current` / `Gamepad.current`，不要用舊的 `Input.GetKey`）
- UI：uGUI + TextMeshPro（Screen Space Overlay）
- 專案原本從 2D 範本建立，已改成 3D；URP 預設渲染器是 Universal（3D）
- 修改場景前先確認 `Application.isPlaying == false`：組員常在 Play 模式測試，Play 模式中的修改都會消失

## 網頁版相容性（新功能必須遵守）
- 不要用 `OnAudioFilterRead`、多執行緒、每幀大量配置記憶體
- 已知問題：`EngineAudio.cs` 用 `OnAudioFilterRead` 即時合成引擎聲，**網頁版會沒有聲音**，之後要改成預先產生的音檔加上音高調整
- 手機版還需要觸控按鈕（尚未製作）

## 世界座標與道路規格
- 1 單位 = 1 公尺；**+z = 北**，+x = 東；靠右行駛
- 路口中心在原點；主要道路沿 z 軸（z = -100 ~ 100），橫向道路沿 x 軸（半寬 4 m）
- 主要道路橫斷面（從中心往外，|x|）：
  - 0–1.5 分隔島（高 0.2 m，種樹，|z| < 9.5 斷開；兩側有黃色實線）
  - 1.75–5.25 內車道、5.25–8.75 外車道（各 3.5 m，白虛線分隔；停止線前 30 m 改白實線）
  - 8.75–9.75 路肩（白色邊線在 8.75–8.9）、9.75–10.25 水泥排水溝
  - 10.25–10.5 路緣石；人行道 10.5–16.5（高 0.15 m），其中 15–16.5 是店門口的紅色花磚
  - 機車停車格：人行道凹進去，與路面同高（x 10.25–12.5），位於 |z| = 14.5–21.5、24.5–31.5、…、54.5–61.5；停車格之間是植栽島
- 斑馬線 |z| 4.5–8.5；停止線 |z| 10.5；店家建築（尚未製作）應放在 |x| > 16.5
- 道路、人行道、街道設施是用編輯器腳本一次產生的：修改時要針對特定物件，不要整條重建，以免蓋掉組員的手動調整

## 場景與資料夾
- 主要場景（整張地圖只有這一個）：`Assets/Scenes/FirstPerson_CCU_Gate.unity`，包含十字路口與中正大學校門；`SampleScene` 是範本留下的，沒在用
- 三個關卡共用同一張地圖，不要為了新區域或新關卡複製整個場景；新區域做成 Prefab 再放進主場景
- `Assets/Scripts/`
  - `MotorcycleController.cs`：機車操控（Rigidbody，前進、轉向、壓車、騎士視角）
  - `EngineAudio.cs`：程式合成的引擎聲
  - `MotorcycleHUD.cs`：畫面上的時速表
  - `TrafficLightController.cs`：紅綠燈週期（綠 30 → 黃 3 → 全紅 2 → 橫向綠 15 → 黃 3 → 全紅 2 秒）
  - `FirstPersonController.cs`：走路用的玩家控制（Player 物件目前停用，之後做「下車送餐」）
- `Assets/Prefabs/`：PlayerMotorcycle、Scooter（路邊停的機車）、Tree、StreetLight、PlanterLamp、MedianLight、StoneBench
- `Assets/Materials/`：所有材質；`Assets/Road/Textures/`：人行道地磚貼圖；`Assets/UI/HUD/`：HUD 圖示
- `Assets/CCU_Gate_Additions/`：中正大學校門的材質、網格、貼圖與產生用的編輯器腳本

## 操作方式
- W/S：油門／煞車（停住後按住 S 會倒退）　A/D：轉向
- 滑鼠：轉頭看　C：視角回正　Esc：放開滑鼠游標
- 手把：RT 油門、LT 煞車、左搖桿轉向、右搖桿轉頭

## 團隊合作規則（GitHub）
- **兩個人不要同時修改同一個場景檔**；要改 `FirstPerson_CCU_Gate.unity` 前先在群組說一聲
- 新內容盡量做成 Prefab，各自負責不同的 Prefab 或腳本
- 開始工作前先 Pull；完成一小段就 Commit + Push
- 不要上傳 `Library/`、`Temp/`、`Logs/`、`UserSettings/`（.gitignore 已設定）
- 新增大型素材（3D 模型、音效）之前要先設定好 Git LFS

## 待辦
- 路人隨機行為（NavMesh、等紅燈過馬路）
- 路邊店家（一層樓店面、綠色鐵皮屋頂、雨棚、招牌，店名用虛構的）
- 送餐玩法、上下車
- 行人號誌、倒數計時器
- 網頁版引擎聲修正、觸控操作
