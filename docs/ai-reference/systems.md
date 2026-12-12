# 場景、程式與操作手冊

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 場景與資料夾

- 主要場景（整張地圖只有這一個）：`Assets/Scenes/FirstPerson_CCU_Gate.unity`，包含十字路口與中正大學校門；`SampleScene` 是範本留下的，沒在用
- 首頁場景：`Assets/Scenes/MainMenu.unity`（建置清單第一個，遊戲從這裡開始）：開始遊戲 → 載入條 → 主要場景。**沒有選關**（小組決定：一次要連續過三關，從第 1 關開始，關卡內容還沒做）；另有操作說明、設定（主音量、滑鼠靈敏度、全螢幕，用 PlayerPrefs 儲存）
  - 由 `Assets/Editor/MainMenuBuilder.cs`（選單 Tools → 首頁 → 建立首頁與暫停選單）產生首頁場景和暫停選單 Prefab；重新執行會蓋掉手動修改，標題、載入畫面文字、操作說明等都改在腳本最上面
  - 背景是 `Reference/homePage.jpg`（複製到 `Assets/UI/MainMenu/`）：這是首頁背景，不受「店家不貼照片」規則限制。版面刻意避開照片裡的 CCU 字母：白色漸層只蓋右上角天空，按鈕在 U 右邊的草地上
  - 暫停選單 `Assets/Resources/PauseMenu.prefab`：**不用放進場景**，載入任何沒有 `MainMenu` 的場景時自動產生（`PauseMenu.cs`）。暫停時 `Time.timeScale = 0`、`AudioListener.pause = true`，`PauseMenu.IsPaused` 為 true 時機車／走路控制不讀輸入；新的操控腳本也要檢查 `PauseMenu.IsPaused`，滑鼠靈敏度要乘上 `GameSettings.MouseSensitivity`
  - 網頁版瀏覽器會自己吃掉 Esc 來放開滑鼠，所以騎車中「滑鼠鎖定被解除」或「視窗失去焦點」也會打開暫停選單
- 玩家出生點（小組決定）：三興路口東北角**萊爾富門口**，停在三興路北側路緣（西行車道）(20.4, 0.02, -236.4)，車頭朝西、對著神農路口（停止線前約 4 m）；就是場景裡 `PlayerMotorcycle` 的位置，移動它就是改出生點
- 三個關卡共用同一張地圖，不要為了新區域或新關卡複製整個場景；新區域做成 Prefab 再放進主場景
- `Assets/Scripts/`
  - `MotorcycleController.cs`：機車操控（Rigidbody，前進、轉向、壓車、騎士視角）
    - **路面接縫不會再讓車突然減速**（2026/12/9 修正）：路面是很多塊碰撞體拼起來的（各產生器的路面網格邊緣有 2 cm 高的側面、2 cm 厚的柏油 BoxCollider、`ShennongContinuousRoadSurface`），車子經過交界會被擋一下，有時還被彈起 8 cm；原本程式只要物理速度少 0.5 m/s 就把車速鎖成撞完的速度，所以在路口、路段交界會突然掉速甚至停住。現在用 Contact Modification（`ModifyContacts`）把車底 5 cm 以內（`stepHeight`）的接觸都改成往正上方推，車子直接滑過去；只有撞到更高的東西（路緣石 15 cm、牆、車、行人、減速丘）才會扣速度（`CheckHit`）。所以**新做的路面接縫不用特別對齊碰撞體**，但要擋住機車的東西要高於 5 cm
  - `EngineAudio.cs`：程式合成的引擎聲。`AudioListener.pause`／`volume` 管不到 `OnAudioFilterRead` 產生的聲音，所以它自己讀暫停狀態和主音量（暫停時淡出、跟著設定的主音量）
  - `ThrottleSound.cs`：按下油門（騎士右手開始轉）的那一刻播一次音效（`Assets/Audio/ThrottleHuss.wav`），放開再按才會再播；掛在 `PlayerMotorcycle` 的子物件 `ThrottleSound`（不能和 `EngineAudio` 放同一個物件，否則會被引擎聲蓋掉）。換音效：Project 點 `Assets/Prefabs/PlayerMotorcycle` → 打開 Prefab → 點 `ThrottleSound` → Inspector 的 Clip 換成別的音檔，Volume 調大小聲
  - `MotorcycleHUD.cs`：畫面上的時速表
  - `Menu/`：首頁與暫停選單（`MainMenu`、`PauseMenu`、`SettingsPanel`、`GameSettings`、`MenuInput`、`MenuButtonFx`）
  - `RiderArms.cs`：騎士的手臂（雙骨 IK）：肩膀固定在車身（跟著壓車），手握在把手上（跟著轉向），手肘自動彎曲；轉向轉到底時騎士會往前傾，手不會離開把手；催油門時右手會轉
  - `Minimap.cs`：左上角的圓形小地圖（行進方向永遠朝上，外圈的 N 指向北方）。地圖是事先從正上方拍好的一張圖，遊戲中只移動、旋轉這張圖，幾乎不耗效能
  - `CursorLock.cs`：鎖定／放開滑鼠一律用 `CursorLock.Set(true/false)`，不要直接寫 `Cursor.lockState`：鎖定時游標會被移到畫面中央，它會在放開時把游標放回鎖定前的位置
  - `TrafficLightController.cs`：紅綠燈週期（綠 30 → 黃 3 → 全紅 2 → 橫向綠 15 → 黃 3 → 全紅 2 秒；大學路口 綠 25、橫向綠 22）；行人號誌 `pedWithMain`／`pedWithCross`（綠燈最後 6 秒閃爍）
  - `Treasure/`：寶物（`TreasureData`、`TreasureDatabase`、`TreasureInventory`、`PlayerStats`、`GameProgress`、`TreasureDrops`、`TreasurePickup`、`TreasureHUD`），見 [關卡與寶物](gameplay.md)
  - `Traffic/`：NPC 車流與行人（`TrafficSystem`、`TrafficNetwork`、`TrafficVehicle`、`Pedestrian`），見 [車流與行人 NPC](traffic.md)
  - `FirstPersonController.cs`：走路用的玩家控制（Player 物件目前停用，之後做「下車送餐」）
- `PlayerMotorcycle.prefab` 裡由工具產生的部分（重新執行只會換掉這些物件，Prefab 其他地方不受影響）：
  - Tools → 機車 → 建立騎士手臂（`Assets/Editor/RiderArmsBuilder.cs`）：`Lean/RiderArms`、`Lean/Steering/HandL`、`HandR`；外套是橘色（配合保冰箱，虛構，不用真實外送平台的配色），材質在 `Assets/Materials/Rider*.mat`。袖子與手套是平滑網格（2026/12/10 寫實化：袖子往手肘收窄、上臂有反光帶與深色滾邊、前臂有袖口；手套有手背、指節，四指包住握把、拇指在握把下方），網格存在 `Assets/Prefabs/RiderArmsMeshes.asset`（重新執行會整個重做）；骨頭仍是樞紐在關節、沿 +Y 延伸，`RiderArms` 的 IK 不用改
  - Tools → 地圖 → 更新街道物件碰撞（`Assets/Editor/StreetCollidersBuilder.cs`，2026/12/12 小組回報「騎機車會直接穿過物件」）：找出場景裡站在地上、高度會撞到機車、卻沒有碰撞體的物件（停放的腳踏車、路障、立牌、燈柱、旗桿、候車亭座椅支架…），每個算一個碰撞方塊寫進 `Assets/Resources/StreetColliders.asset`；遊戲載入場景時由 `StreetColliders.cs` 在根物件「街道物件碰撞（自動）」底下建立，**不修改主場景或任何 Prefab**。只算離地 1.8 m 以下的部分（路燈只擋桿子、不擋燈臂），離地超過 0.6 m 才開始的東西（懸掛招牌、雨棚）可以從底下騎過，又寬又高、靠柱子撐著的東西（雨棚、門、候車亭）不做（一整塊會把柱子之間擋住），比 8 m 大的東西（建築、空地）不做（長條細的路障、圍籬到 30 m），已經有碰撞體的不重複做，屋頂上的不做。組員把整排腳踏車合併成一個網格、原本的腳踏車停用或關掉 renderer 的（校門口右側停車區、活動中心旁），依被隱藏的腳踏車每台做一個方塊，但只做合併網格上真的看得到的（頂點重合六成以上），舊版本被隱藏的東西不做。**街上新增或移動會擋路的小物件後要重新執行**（不必進 Play 模式；只寫入那個資料檔，場景不會變 dirty；同一個場景重跑結果相同）。要在 Editor 裡做，因為進 Play 模式後靜態物件會被合併（static batching），讀不到原本的形狀。2026/12/12 共 98 個方塊
  - Tools → 小地圖 → 重新產生小地圖（`Assets/Editor/MinimapBuilder.cs`）：重新畫地圖圖片 `Assets/UI/Minimap/MinimapMap.png`，並換掉 `MinimapHUD`。**地圖（道路、建築）有改動後要重新執行**，否則小地圖還是舊的
    - 畫法是導航地圖風格（扁平色塊）：依**材質名稱**分類（Asphalt／Line → 道路、Sidewalk／Curb／Slab → 人行道、Grass／Lawn／Hedge → 綠地、Water → 水），其他材質中高於 2.5 m 的算建築（會加外框），矮而寬的算鋪面，細小的（路燈、招牌、機車）和樹冠不畫。新做的東西若顏色分錯，改腳本最上面的 `MaterialKinds`
    - 名稱是 `Ground` 或 `Ground_…` 的大地面墊在最底層；範圍是 x -335～290、z -290～710，新區域超出範圍要改 `WorldRect`
- `Assets/Prefabs/`：PlayerMotorcycle、Scooter（路邊停的機車）、Tree、StreetLight、PlanterLamp、MedianLight、StoneBench、ShennongRoad、ShennongShops、DistrictRoads、CampusAvenueMarkings、CampusFrontage、Traffic/（NPC 車輛與行人）
- `Assets/Audio/`：音效（Unity 不能直接匯入 .m4a，要先轉成 .wav，例如 `afconvert -f WAVE -d LEI16 in.m4a out.wav`）
- `Assets/Materials/`：所有材質（店家的在 `Shops/`）；`Assets/Fonts/`：招牌字型與選單字型；`Assets/UI/MainMenu/`：首頁背景與漸層；`Assets/Road/Textures/`：人行道地磚貼圖；`Assets/UI/HUD/`：HUD 圖示
- `Assets/CCU_Gate_Additions/`：中正大學校門的材質、網格、貼圖與產生用的編輯器腳本

- **撞擊效果**（`MotorcycleController`，2026/12/12）：一次撞擊損失 6 km/h 以上算撞到：播放撞擊聲（`Assets/Resources/MotorcycleCrash.wav`，事先產生的音檔，音量與音高依撞擊強度）、畫面往前頓一下並晃動約半秒、撞擊超過 15 km/h 會被彈回一點；並發出靜態事件 `MotorcycleController.Crashed(損失的 km/h)`，給之後的玩法接（碰撞扣餐份數尚未定案，目前沒有任何扣分）。門檻在 Inspector 的 Crash 區（`crashSpeedLossKmh`、`knockBackKmh`）

## 操作方式

- W/S：油門／煞車（停住後按住 S 會倒退）　A/D：轉向
- 滑鼠：轉頭看　C：視角回正　Esc：暫停選單（選單裡 Esc 返回上一頁）
- 手把：RT 油門、LT 煞車、左搖桿轉向、右搖桿轉頭、Start 暫停、B 返回
