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
- 路口中心在原點；主要道路沿 z 軸（z = -260 ~ 65.5，北端接校門區；原本道路 z 65.5 以北的部分已截掉），橫向道路沿 x 軸（半寬 4 m）
- 主要道路橫斷面（從中心往外，|x|）：
  - 0–1.5 分隔島（高 0.2 m，種樹，兩側有黃色實線；原點路口不斷開，見下方）
  - 1.75–5.25 內車道、5.25–8.75 外車道（各 3.5 m，白虛線分隔；路口前**不畫**禁止變換車道的實線：駛近路口時最後一段虛線剛好接到停止線，駛離路口時斑馬線後 1 m 就開始畫虛線）
  - 8.75–9.75 路肩（白色邊線在 8.75–8.9）、9.75–10.25 水泥排水溝
  - 10.25–10.5 路緣石；人行道 10.5–16.5（高 0.15 m），其中 15–16.5 是店門口的紅色花磚
  - 機車停車格：人行道凹進去，與路面同高（x 10.25–12.5），位於 |z| = 14.5–21.5、24.5–31.5、…、54.5–61.5；停車格之間是植栽島
- **所有道路**的車道虛線（白色車道線、黃色／白色分向虛線）一律**長 4 m、間隔 6 m**（台灣標線規格），新做的道路也要照這個規格
- 原點路口的斑馬線 |z| 4.5–8.5、停止線 |z| 10.5、箭頭與紅綠燈是其他路口複製用的範本（神農路方向的已停用，但不要刪除）；店家建築放在 |x| > 16.5（見下方「路邊店家」）
- 道路、人行道、街道設施是用編輯器腳本一次產生的：修改時要針對特定物件，不要整條重建，以免蓋掉組員的手動調整
- 主要道路是**神農路**，路口位置依 Google 地圖量測，以神農一街／二街為原點，由北到南（z）：
  - 相鄰路口之間的**道路長度**量的是**支線道路邊緣到下一條支線道路邊緣**（路口中心 ± 支線半寬；不是斑馬線或人行道；路中斑馬線用斑馬線邊緣）：校門區十字路口–原點 70.5 m、原點–B 60 m、B–T 40 m、T–C 60.5 m、C–S 30 m
  - 校門區的十字路口（橫向道路，支線寬 14 m）+81.5；`CCU_Gate_Additions` 整區往南移了 34.5 m，根物件 z = -2.5；這個路口與原點之間沒有其他路口
  - 十字路口往北的神農路（z 88.5–150，產生器補上）：這段量的是**斑馬線到斑馬線 45 m**（十字路口北側斑馬線外緣 z 92.5 → 大學路口斑馬線 z 137.5；不同於上面「道路邊緣到道路邊緣」的量法），北端以 T 字路口接到**大學路一段**（依空拍圖；注意十字路口的橫向道路**不是**大學路）
  - 大學路一段：斜向，往東偏南 **20°**；南側路緣在神農路中線上 z = 150（大學路口斑馬線往北 12.5 m）；路緣到路緣 22 m（每向：水溝 0.5、慢車道 3.5＋白實線、兩快車道 3.5＋4/6 m 虛線，中間雙黃線）；兩側路緣石＋4 m 人行道；路口兩側各一道跨大學路的斑馬線、停止線，東行在路口東邊、西行在路口西邊各有公車停靠區；沿路往兩側各延伸 120 m。物件在 `ShennongRoad` Prefab 的 `DaxueRoad_Sec1`（局部座標 x' 沿路、z' 橫越路）
  - 神農路北端：各條帶沿大學路斜切；路口南側有斑馬線（z 137.5–141.5）、北上停止線與箭頭；沒有紅綠燈
  - 路口導引線（依空拍圖）：三條白色短虛線（長 0.5 m、間隔 0.5 m、寬 0.15 m；不是車道線，不套用 4/6 m 規格）：大學路西側中線 → 往圓環道路中線、大學路西側中線 → 神農路中線、神農路中線 → 大學路東側中線。在 `DaxueRoad_Sec1/GuideLines`
  - 圓環標線（依空拍圖）：圓環單向**逆時針**（從往圓環道路的東半邊進、繞北邊、從西半邊出）；中央島南側到大學路之間是黃色槽化線（外框＋斜紋，尖端對著路口導引線），把南側那段環道封起來、分開進出車流；環道東、北、西各一個逆時針方向箭頭，進出口各一個直行箭頭。在 `DaxueRoad_Sec1/RoundaboutMarkings`，尺寸跟著校門區的環道（中央島鋪面外緣 r 11.55、柏油外緣 r 16.52，圓心在大學路座標 x' 0、z' ≈ 42.5）
  - 只要重畫導引線和圓環標線：Tools → 神農路 → 重畫大學路口導引線與圓環標線（只換掉這兩組，不重建整個 Prefab，也不動場景）
  - 圓環在大學路**北側**：校門區裡十字路口以北的物件（廣場、圓環、校門、環道、樹林、校區草地）整批**轉 20°**（校區主軸垂直於大學路）並移到大學路北側，圓環中心 ≈ (14.5, 189.9)，偏在神農路中線東邊；伸進大學路的廣場南緣網格被裁掉（裁切後的網格存在 `Assets/CCU_Gate_Additions/Meshes/DaxueRoad_Clipped.asset`，原始網格未修改）。移動量（位置＋旋轉）記在校門區底下的 `_ShennongRoad_RoundaboutLift`，重新執行產生器不會重複移動
  - 原點 0 = 神農一街／二街：**分隔島接通**（`Road/Median/Median_Origin`），側街只能右進右出；跨神農路的南、北斑馬線、神農路的停止線、箭頭、紅綠燈與對應導盲磚都已停用（仍當範本），神農路車道虛線與白色邊線直接畫過路口；跨側街的東、西斑馬線與側街停止線保留
  - B 公園路北（蝦皮/DHL）-71（有紅綠燈）
  - T 公園旁的**路中斑馬線** -120（沒有支線；寬 4 m、橫越整條路，分隔島斷開，兩個方向在斑馬線前 2 m 有停止線，兩側人行道有導盲磚）
  - C 公園路南（韓食館）-189.5（有紅綠燈）、S 三興路（Hi-Life）-240.5（C–S 斑馬線到斑馬線 30 m）；主幹道南端 z = -269（三興路以南不做）；支線道路往兩側各延伸約 40 m
- 路口切到機車停車格時，整格移除並補成人行道與路緣石（腳本自動處理）
- z = -100 以南的主幹道、整條主幹道的車道虛線，以及上面所有新路口都在 `Assets/Prefabs/ShennongRoad.prefab`，由 `Assets/Editor/ShennongRoadBuilder.cs`（選單 Tools → 神農路）產生；重新執行會重建這個 Prefab，Prefab 裡的手動修改會被蓋掉。要改路口位置時，先把場景還原成還沒切過的版本再重新產生

## 路邊店家
- 依 `Reference/` 的街景截圖製作（照片的位置用截圖左下角小地圖的定位點換算成 z）。**全部用模型做，不要把照片貼成貼圖**：鐵皮屋頂波浪、鐵捲門橫紋、拱門、窗框、欄杆都是網格，材質只用純色（`Assets/Materials/Shops`）
- 店名、便利商店的名字與配色都是**虛構的**，不要用照片上的真實店名或連鎖品牌
- 由 `Assets/Editor/ShennongShopsBuilder.cs`（選單 Tools → 神農路 → 建立路邊店家）產生 `Assets/Prefabs/ShennongShops.prefab`（網格在 `Assets/Road/Meshes/ShennongShops_Meshes.asset`），場景裡只放一個實例；重新執行會重建 Prefab，Prefab 裡的手動修改會被蓋掉，要改就改腳本
- 位置（依街景：從圓環出來、過大學路是廣場，過校門路口的斑馬線才到豆漿店）：西側 校門十字路口→大學路（沒有店，依空拍圖做成廣場公園＋停車場，見下方）、原點→校門十字路口（一長排鐵皮屋頂小吃街，北端豆漿店旁小公園）、B→原點（轉角 5 樓超商大樓＋一層樓店面，照片寬度縮成 0.85 倍才放得下；原點西南角的 `StreetFurniture/PlazaTrees_SW` 因此停用，沒有刪除）；東側同理往南移一格：B→原點（轉角 4 樓超商大樓＋店面，同樣縮成 0.85 倍）、原點→校門十字路口（果汁、滷味、帳棚、雞排、鹽水雞、素食、條紋小亭，從原點這端排起，北端約 18 m 空著）、校門十字路口→大學路目前是空地；西側 C 往北 66 m 的 4 層紅磚拱廊大樓；東側公園旁兩層樓小吃店＋後方 6 樓大樓、鳳梨田；C–S 之間西側 6 樓公寓＋空地、東側轉角塔樓＋捲餅店＋草地；S 東南角 5 樓超商大樓。東側校門十字路口→大學路還沒有照片，還沒做
- 大學路口西南角（`ShennongShops` 的 `W4_校門路口到大學路_西側廣場`，依 Google 空拍圖量測）：東北角鋪面廣場（x -38～-16.5、z 120～大學路，圓形廣場中心 (-28.6, 129.8) 半徑 6.8 m）、北半部廣場公園（草地、樹、步道，南緣 z 130.4～131.3 有綠籬）、綠籬以南泥土路、西南停車場（x -104.7～-50.3、z 93.3～123.2，低矮圍牆、柏油車道、停車格、後方碎石）、東南樹林。實景停車場從西側車道接橫向道路，但校門區的橫向道路只到 x -65，所以改從東側車道進出（橫跨人行道的坡道）；x -110 以西（公園其餘部分、農地、裕農路）超出大學路的範圍，還沒做。只重建這一區：Tools → 神農路 → 重建大學路口西南角廣場與停車場（不動 Prefab 其他部分）；之後要重新產生小地圖
- 店面前到人行道外緣（|x| 16.5）之間鋪了與人行道同高（0.15 m）的前庭；建築有 BoxCollider，雨棚、招牌沒有
- 招牌文字用 TextMeshPro，字型是開源的 Noto Sans TC Bold（`Assets/Fonts`，SIL OFL 授權，檔案只保留招牌用到的字）。新增店名用到新的字時，要從完整的 Noto Sans TC 重新擷取字型子集（例如 `pyftsubset`），否則新字會顯示成方框
- 首頁與暫停選單用另一個子集 `Assets/Fonts/NotoSansTC-Bold-UI.otf`，收錄的字列在 `NotoSansTC-Bold-UI-chars.txt`。選單文字用到新字時：把字加進這個 txt → 用 `pyftsubset NotoSansTC-Bold.otf --text-file=NotoSansTC-Bold-UI-chars.txt --text="<ASCII 可見字元>" --output-file=Assets/Fonts/NotoSansTC-Bold-UI.otf --layout-features='*'` 重新擷取 → 再執行 Tools → 首頁 → 建立首頁與暫停選單（缺字會在 Console 出現警告）

## 場景與資料夾
- 主要場景（整張地圖只有這一個）：`Assets/Scenes/FirstPerson_CCU_Gate.unity`，包含十字路口與中正大學校門；`SampleScene` 是範本留下的，沒在用
- 首頁場景：`Assets/Scenes/MainMenu.unity`（建置清單第一個，遊戲從這裡開始）：開始遊戲 → 選關（第 1～3 關，選的關卡存在 `GameSettings.SelectedLevel`，關卡內容還沒做）→ 載入條 → 主要場景；另有操作說明、設定（主音量、滑鼠靈敏度、全螢幕，用 PlayerPrefs 儲存）
  - 由 `Assets/Editor/MainMenuBuilder.cs`（選單 Tools → 首頁 → 建立首頁與暫停選單）產生首頁場景和暫停選單 Prefab；重新執行會蓋掉手動修改，標題、關卡說明、操作說明等文字都改在腳本最上面
  - 背景是 `Reference/homePage.jpg`（複製到 `Assets/UI/MainMenu/`）：這是首頁背景，不受「店家不貼照片」規則限制。版面刻意避開照片裡的 CCU 字母：白色漸層只蓋右上角天空，按鈕在 U 右邊的草地上
  - 暫停選單 `Assets/Resources/PauseMenu.prefab`：**不用放進場景**，載入任何沒有 `MainMenu` 的場景時自動產生（`PauseMenu.cs`）。暫停時 `Time.timeScale = 0`、`AudioListener.pause = true`，`PauseMenu.IsPaused` 為 true 時機車／走路控制不讀輸入；新的操控腳本也要檢查 `PauseMenu.IsPaused`，滑鼠靈敏度要乘上 `GameSettings.MouseSensitivity`
  - 網頁版瀏覽器會自己吃掉 Esc 來放開滑鼠，所以騎車中「滑鼠鎖定被解除」或「視窗失去焦點」也會打開暫停選單
- 三個關卡共用同一張地圖，不要為了新區域或新關卡複製整個場景；新區域做成 Prefab 再放進主場景
- `Assets/Scripts/`
  - `MotorcycleController.cs`：機車操控（Rigidbody，前進、轉向、壓車、騎士視角）
  - `EngineAudio.cs`：程式合成的引擎聲。`AudioListener.pause`／`volume` 管不到 `OnAudioFilterRead` 產生的聲音，所以它自己讀暫停狀態和主音量（暫停時淡出、跟著設定的主音量）
  - `ThrottleSound.cs`：按下油門（騎士右手開始轉）的那一刻播一次音效（`Assets/Audio/ThrottleHuss.wav`），放開再按才會再播；掛在 `PlayerMotorcycle` 的子物件 `ThrottleSound`（不能和 `EngineAudio` 放同一個物件，否則會被引擎聲蓋掉）。換音效：Project 點 `Assets/Prefabs/PlayerMotorcycle` → 打開 Prefab → 點 `ThrottleSound` → Inspector 的 Clip 換成別的音檔，Volume 調大小聲
  - `MotorcycleHUD.cs`：畫面上的時速表
  - `Menu/`：首頁與暫停選單（`MainMenu`、`PauseMenu`、`SettingsPanel`、`GameSettings`、`MenuInput`、`MenuButtonFx`）
  - `RiderArms.cs`：騎士的手臂（雙骨 IK）：肩膀固定在車身（跟著壓車），手握在把手上（跟著轉向），手肘自動彎曲；轉向轉到底時騎士會往前傾，手不會離開把手；催油門時右手會轉
  - `Minimap.cs`：左上角的圓形小地圖（行進方向永遠朝上，外圈的 N 指向北方）。地圖是事先從正上方拍好的一張圖，遊戲中只移動、旋轉這張圖，幾乎不耗效能
  - `CursorLock.cs`：鎖定／放開滑鼠一律用 `CursorLock.Set(true/false)`，不要直接寫 `Cursor.lockState`：鎖定時游標會被移到畫面中央，它會在放開時把游標放回鎖定前的位置
  - `TrafficLightController.cs`：紅綠燈週期（綠 30 → 黃 3 → 全紅 2 → 橫向綠 15 → 黃 3 → 全紅 2 秒）
  - `FirstPersonController.cs`：走路用的玩家控制（Player 物件目前停用，之後做「下車送餐」）
- `PlayerMotorcycle.prefab` 裡由工具產生的部分（重新執行只會換掉這些物件，Prefab 其他地方不受影響）：
  - Tools → 機車 → 建立騎士手臂（`Assets/Editor/RiderArmsBuilder.cs`）：`Lean/RiderArms`、`Lean/Steering/HandL`、`HandR`；外套是橘色（配合保冰箱，虛構，不用真實外送平台的配色），材質在 `Assets/Materials/Rider*.mat`
  - Tools → 小地圖 → 重新產生小地圖（`Assets/Editor/MinimapBuilder.cs`）：重新畫地圖圖片 `Assets/UI/Minimap/MinimapMap.png`，並換掉 `MinimapHUD`。**地圖（道路、建築）有改動後要重新執行**，否則小地圖還是舊的
    - 畫法是導航地圖風格（扁平色塊）：依**材質名稱**分類（Asphalt／Line → 道路、Sidewalk／Curb／Slab → 人行道、Grass／Lawn／Hedge → 綠地、Water → 水），其他材質中高於 2.5 m 的算建築（會加外框），矮而寬的算鋪面，細小的（路燈、招牌、機車）和樹冠不畫。新做的東西若顏色分錯，改腳本最上面的 `MaterialKinds`
    - 名稱是 `Ground` 或 `Ground_…` 的大地面墊在最底層；範圍是 x -210～290、z -290～710，新區域超出範圍要改 `WorldRect`
- `Assets/Prefabs/`：PlayerMotorcycle、Scooter（路邊停的機車）、Tree、StreetLight、PlanterLamp、MedianLight、StoneBench、ShennongRoad、ShennongShops
- `Assets/Audio/`：音效（Unity 不能直接匯入 .m4a，要先轉成 .wav，例如 `afconvert -f WAVE -d LEI16 in.m4a out.wav`）
- `Assets/Materials/`：所有材質（店家的在 `Shops/`）；`Assets/Fonts/`：招牌字型與選單字型；`Assets/UI/MainMenu/`：首頁背景與漸層；`Assets/Road/Textures/`：人行道地磚貼圖；`Assets/UI/HUD/`：HUD 圖示
- `Assets/CCU_Gate_Additions/`：中正大學校門的材質、網格、貼圖與產生用的編輯器腳本

## 操作方式
- W/S：油門／煞車（停住後按住 S 會倒退）　A/D：轉向
- 滑鼠：轉頭看　C：視角回正　Esc：暫停選單（選單裡 Esc 返回上一頁）
- 手把：RT 油門、LT 煞車、左搖桿轉向、右搖桿轉頭、Start 暫停、B 返回

## 團隊合作規則（GitHub）
- **兩個人不要同時修改同一個場景檔**；要改 `FirstPerson_CCU_Gate.unity` 前先在群組說一聲
- 新內容盡量做成 Prefab，各自負責不同的 Prefab 或腳本
- 開始工作前先 Pull；完成一小段就 Commit + Push
- 不要上傳 `Library/`、`Temp/`、`Logs/`、`UserSettings/`（.gitignore 已設定）
- 新增大型素材（3D 模型、音效）之前要先設定好 Git LFS

## 待辦
- 路人隨機行為（NavMesh、等紅燈過馬路）
- 路邊店家：東側校門十字路口→大學路（缺照片）、建築後方的背景建築
- 送餐玩法、上下車
- 行人號誌、倒數計時器
- 網頁版引擎聲修正、觸控操作
