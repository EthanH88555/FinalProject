# 場景、程式與操作手冊

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 場景與資料夾

- 主要場景（整張地圖只有這一個）：`Assets/Scenes/FirstPerson_CCU_Gate.unity`，包含十字路口與中正大學校門
- 首頁場景：`Assets/Scenes/MainMenu.unity`（建置清單第一個，遊戲從這裡開始）：開始遊戲先進「選擇模式」頁（2026/12/13 小組決定分成兩種模式）：**闖關模式**連續進行三關外送、沒有選關；**自由模式**沒有任務和時間限制，自由騎遍整張地圖（細節見[關卡與寶物](gameplay.md#遊戲模式)）。選好後呼叫 `GameProgress.NewGame()`（清空寶物、重設 10 份餐點）、記下模式（`GameMode`），再載入主場景；載入畫面標題依模式顯示「出發送餐！／第 1 關」或「自由騎乘／自由模式」。騎乘途中可從暫停選單「回遊戲大廳」重新選擇模式。闖關成功或失敗後也能直接選「隨便逛逛」。首頁只留標題、英文副標與按鈕，選擇模式頁的兩個按鈕不加說明文字（2026/12/13 依使用者要求刪除）。另有操作說明、設定（主音量、滑鼠靈敏度、全螢幕，用 PlayerPrefs 儲存）
  - 由 `Assets/Editor/MainMenuBuilder.cs`（選單 Tools → 首頁 → 建立首頁與暫停選單）產生首頁場景和暫停選單 Prefab；重新執行會蓋掉手動修改，標題、載入畫面文字、操作說明等都改在腳本最上面
  - 背景是 `Reference/homePage.jpg`（複製到 `Assets/UI/MainMenu/`）：這是首頁背景，不受「店家不貼照片」規則限制。2026/12/22 起標題與按鈕印在右側一張外送單據上（見[介面設計](ui-design.md)）。首頁單據在 16:9 與 19.5:9 不遮住 CCU 字母；4:3 畫面較窄，會蓋到 U 的一部分
  - 照片以 `AspectRatioFitter`（Envelope Parent）填滿畫面；`MainMenu.FitPhoto` 依實際畫面比例調整 Photo 的 pivot.y（上限 0.6），使下方最多裁掉照片高度 6%，避免手機橫向瀏覽器（約 2.8:1）切掉 CCU 字母底部。
  - 暫停選單 `Assets/Resources/PauseMenu.prefab`：**不用放進場景**，載入任何沒有 `MainMenu` 的場景時自動產生（`PauseMenu.cs`）。暫停時 `Time.timeScale = 0`、`AudioListener.pause = true`，`PauseMenu.IsPaused` 為 true 時機車／走路控制不讀輸入；新的操控腳本也要檢查 `PauseMenu.IsPaused`，滑鼠靈敏度要乘上 `GameSettings.MouseSensitivity`
  - 網頁版瀏覽器會自己吃掉 Esc 來放開滑鼠，所以騎車中「滑鼠鎖定被解除」或「視窗失去焦點」也會打開暫停選單
  - 首頁與暫停選單的「道具一覽」由 `Assets/Scripts/Menu/TreasureCatalogue.cs` 在執行期建立。`MainMenu.Start` 與 `PauseMenu.Awake` 共用同一個介面，重跑 `MainMenuBuilder` 後仍會自動出現，不需改寫場景或 Prefab。每頁 4 筆，直接讀取 `TreasureDatabase.treasures` 的名稱、說明及關卡，不揭露稀有度、不授予道具、不影響物品欄。Esc／手把 B 返回上一層，從暫停開啟時維持時間與聲音暫停。中文字沿用 DeliveryTC 子集並保留原有字元，表情沿用 DeliveryEmoji。WebGL 成品與手機版面尚待驗證。
- 玩家出生點（小組決定）：三興路口東北角**萊爾富門口**，停在三興路北側路緣（西行車道）(20.4, 0.02, -236.4)，車頭朝西、對著神農路口（停止線前約 4 m）；就是場景裡 `PlayerMotorcycle` 的位置，移動它就是改出生點
- 三個關卡共用同一張地圖，不要為了新區域或新關卡複製整個場景；新區域做成 Prefab 再放進主場景
- `Assets/Scripts/`
  - `MotorcycleController.cs`：機車操控（Rigidbody，前進、轉向、壓車、騎士視角）
    - **路面接縫不會再讓車突然減速**（2026/12/9 修正）：路面是很多塊碰撞體拼起來的（各產生器的路面網格邊緣有 2 cm 高的側面、2 cm 厚的柏油 BoxCollider、`ShennongContinuousRoadSurface`），車子經過交界會被擋一下，有時還被彈起 8 cm；原本程式只要物理速度少 0.5 m/s 就把車速鎖成撞完的速度，所以在路口、路段交界會突然掉速甚至停住。現在用 Contact Modification（`ModifyContacts`）把車底 5 cm 以內（`stepHeight`）的接觸都改成往正上方推，車子直接滑過去；只有撞到更高的東西（路緣石 15 cm、牆、車、行人、減速丘）才會扣速度（`CheckHit`）。所以**新做的路面接縫不用特別對齊碰撞體**，但要擋住機車的東西要高於 5 cm
  - `EngineAudio.cs`：程式合成的引擎聲。啟動時把單缸爆發聲預先算成 4 段轉速（怠速到最高轉速，等比間隔）可無縫循環的 1 秒音效和一段皮帶聲，用一般 AudioSource 播放，依轉速在相鄰兩段之間交叉淡化並調音高，皮帶聲跟車速（2026/12/18 改寫：原本在 `OnAudioFilterRead` 即時合成，WebGL 不支援，網頁版沒有引擎聲）。`AudioListener.pause`／`volume`（設定的主音量）直接作用；暫停選單時淡出。闖關模式顯示卡片（訂單、教學、過關、失敗、全部完成；`DeliveryRun.ShowingCard`）時也靜音，3-2-1 倒數時照常發聲（2026/12/13 使用者回報過關卡片時還聽得到引擎聲）。`LateUpdate` 依過場狀態把所有引擎聲道 mute，校門遊戲與研究生對話不會漏出引擎聲。音效在 `OnEnable` 初始化並重用 AudioSource，Play 模式重新編譯後來源不會遺失
  - `ThrottleSound.cs`：按下油門（騎士右手開始轉）的那一刻播一次音效（`Assets/Audio/ThrottleHuss.wav`），放開再按且距上次播放至少 30 秒，才會再播（冷卻用未縮放時間；一直按住油門不會在冷卻結束時自動重播）。和引擎一樣，闖關模式的卡片與 NPC 對話（`DeliveryRun.ShowingCard`）出現時會立刻淡出，對話中按油門也不會播（2026/12/18：這段 1.8 秒的音效原本會延續到抵達後的對話裡）。掛在 `PlayerMotorcycle` 的子物件 `ThrottleSound`（獨立物件，方便換音效）。換音效：Project 點 `Assets/Prefabs/PlayerMotorcycle` → 打開 Prefab → 點 `ThrottleSound` → Inspector 的 Clip 換成別的音檔，Volume 調大小聲
  - `MotorcycleHUD.cs`：兩種模式都隱藏舊錶盤，共用 `DeliveryHUD.BuildSpeedometer()` 的右下角時速表（0～80 km/h）
  - `Menu/GameMode.cs`／`FreeRide.cs`（在 `Assets/Scripts/` 根目錄）：結算時選「隨便逛逛」會呼叫 `FreeRide.ContinueFrom`，記住機車位置與朝向、重設闖關進度並以自由模式重新載入主場景。機車從原地靜止起步，人車重新生成。位置只套用一次，從大廳進入仍使用原本的出生點。直接在 Editor 開主場景按 Play 一律是闖關模式（和分模式前一樣）；自由模式時 `FreeRide` 掛到玩家機車（建立只含時速表的 HUD、加喇叭），`DeliveryRun`、`TreasureSystem`（含送餐 HUD）、`DeliveryTrafficEvents` 都不產生。
  - `DeliveryRun.cs`／`DeliveryRoute.cs`：闖關模式進入有機車的遊戲場景時，`DeliveryRun` 自動掛到玩家機車，管理訂單、首次教學、倒數、三段路線、過關、失敗與完成；路線及到站半徑集中在 `DeliveryRoute`。a咖 取餐與資工館交餐需要下車步行，由 `DeliveryStory`（`DeliveryStory.Parking.cs` 的 `Walk()`／`WalkToCsieDoor()`）以獨立的步行相機處理，見 [外送劇情](delivery-story.md)。
  - `DeliveryHUD.cs`／`DeliveryNavigation.cs`：送餐 HUD 在執行期建立，顯示目的地、計時、餐點、作用中的寶物、碰撞提示與過場按鈕，並隱藏舊時速表；小地圖只在騎乘中顯示路線與終點標記，偏離時會依車流路網重新導航。
  - `Menu/`：首頁與暫停選單（`MainMenu`、`PauseMenu`、`SettingsPanel`、`GameSettings`、`MenuInput`、`MenuButtonFx`）
  - `RiderArms.cs`：騎士的手臂（雙骨 IK）：肩膀跟著上身移動（壓車、加減速），手握在把手上（跟著轉向），手肘自動彎曲；轉向轉到底時騎士會往前傾，手不會離開把手；催油門時右手會轉
  - `Minimap.cs`：右上角的圓形小地圖（行進方向永遠朝上，外圈的 N 指向北方）。地圖是事先從正上方拍好的一張圖，遊戲中只移動、旋轉這張圖，幾乎不耗效能
  - `CursorLock.cs`：鎖定／放開滑鼠一律用 `CursorLock.Set(true/false)`，不要直接寫 `Cursor.lockState`：鎖定時游標會被移到畫面中央，它會在放開時把游標放回鎖定前的位置
    WebGL 由瀏覽器在解除鎖定時還原游標，只有 Editor 和非 WebGL 版本會註冊 `InputSystem.onAfterUpdate` 回呼。
  - `TrafficLightController.cs`：紅綠燈週期（綠 30 → 黃 3 → 全紅 2 → 橫向綠 15 → 黃 3 → 全紅 2 秒；大學路口 綠 25、橫向綠 22）；行人號誌 `pedWithMain`／`pedWithCross`（綠燈最後 6 秒閃爍）
  - `Treasure/`：寶物（`TreasureData`、`TreasureDatabase`、`TreasureInventory`、`PlayerStats`、`GameProgress`、`TreasureDrops`、`TreasurePickup`、`TreasureHUD`），見 [關卡與寶物](gameplay.md)
  - `Traffic/`：NPC 車流與行人（`TrafficSystem`、`TrafficNetwork`、`TrafficVehicle`、`Pedestrian`），見 [車流與行人 NPC](traffic.md)。`DeliveryTrafficEvents` 在各關路線的固定位置抽選臨時遭遇，依玩家速度和事件類型動態決定出現距離，事件間至少冷卻 1.8 秒（`DeliveryRules.EncounterCooldownSeconds`）；`DeliveryEventActor` 負責移動、碰撞與清除。
  - `FirstPersonController.cs`：舊版走路用的玩家控制；場景的 Player 物件停用。送餐流程的步行改由 `DeliveryStory` 處理，不使用這個腳本。
- `PlayerMotorcycle.prefab` 裡由工具產生的部分（重新執行只會換掉這些物件，Prefab 其他地方不受影響）：
  - 玩家和路邊速克達由 `Tools/Blender/tm_courier.py` 產生。從專案根目錄執行 `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python-exit-code 1 --python Tools/Blender/traffic_models.py -- --only Courier,ParkedScooter`，Unity 匯入後依修改範圍使用以下選單。
  - Tools → 機車 → 重建玩家車身與騎士（`PlayerScooterBuilder`）把 `Courier.fbx` 的車身、輪組、拉桿、外送箱、騎士和手套接到原有樞紐，保留儀表、燈號與碰撞設定。`ScooterInstruments` 控制指針、煞車拉桿、上身與肩膀。第一人稱遊戲中安全帽與外套軀幹只投影，避免遮住鏡頭。
  - Tools → 機車 → 建立騎士手臂（`RiderArmsBuilder`）僅更新既有骨架的袖子、手套。袖子沿局部 +Y，握把旋轉軸為局部 X。`RiderArms` 在油門手腕旋轉後才解雙骨 IK。
  - Tools → 機車 → 更新路邊速克達模型將 `ParkedScooter.fbx` 套到 `Scooter.prefab` 的 `Body`，保留原本第 0 格的車漆覆寫和碰撞體。
  - Tools → 地圖 → 更新街道物件碰撞（`Assets/Editor/StreetCollidersBuilder.cs`，2026/12/12 小組回報「騎機車會直接穿過物件」）：找出場景裡站在地上、高度會撞到機車、卻沒有碰撞體的物件（停放的腳踏車、路障、立牌、燈柱、旗桿、候車亭座椅支架…），每個算一個碰撞方塊寫進 `Assets/Resources/StreetColliders.asset`；遊戲載入場景時由 `StreetColliders.cs` 在根物件「街道物件碰撞（自動）」底下建立，**不修改主場景或任何 Prefab**。只算離地 1.8 m 以下的部分（路燈只擋桿子、不擋燈臂），離地超過 0.6 m 才開始的東西（懸掛招牌、雨棚）可以從底下騎過，又寬又高、靠柱子撐著的東西（雨棚、門、候車亭）不做（一整塊會把柱子之間擋住），比 8 m 大的東西（建築、空地）不做（長條細的路障、圍籬到 30 m），已經有碰撞體的不重複做，屋頂上的不做。組員把整排腳踏車合併成一個網格、原本的腳踏車停用或關掉 renderer 的（校門口右側停車區、活動中心旁），依被隱藏的腳踏車每台做一個方塊，但只做合併網格上真的看得到的（頂點重合六成以上），舊版本被隱藏的東西不做。**街上新增或移動會擋路的小物件後要重新執行**（不必進 Play 模式；只寫入那個資料檔，場景不會變 dirty；同一個場景重跑結果相同）。要在 Editor 裡做，因為進 Play 模式後靜態物件會被合併（static batching），讀不到原本的形狀。2026/12/12 共 98 個方塊
  - Tools → 小地圖 → 重新產生小地圖（`Assets/Editor/MinimapBuilder.cs`）：重新畫地圖圖片 `Assets/UI/Minimap/MinimapMap.png`，並換掉 `MinimapHUD`。**地圖（道路、建築）有改動後要重新執行**，否則小地圖還是舊的
    - 畫法是導航地圖風格（扁平色塊）：依**材質名稱**分類（Asphalt／Line → 道路、Sidewalk／Curb／Slab → 人行道、Grass／Lawn／Hedge → 綠地、Water → 水），其他材質中高於 2.5 m 的算建築（會加外框），矮而寬的算鋪面，細小的（路燈、招牌、機車）和樹冠不畫。新做的東西若顏色分錯，改腳本最上面的 `MaterialKinds`
    - 名稱是 `Ground` 或 `Ground_…` 的大地面墊在最底層；範圍是 x -335～614、z -290～910（2026/12/13 擴大到含工學院一帶；圖片 1620×2048，寬高比要和 `WorldRect` 一致），新區域超出範圍要改 `WorldRect`
- `Assets/Prefabs/`：PlayerMotorcycle、Scooter（路邊停的機車）、Tree、StreetLight、PlanterLamp、MedianLight、StoneBench、ShennongRoad、ShennongShops、DistrictRoads、CampusAvenueMarkings、CampusFrontage、Traffic/（NPC 車輛與行人）
- `Assets/Audio/`：音效（Unity 不能直接匯入 .m4a，要先轉成 .wav，例如 `afconvert -f WAVE -d LEI16 in.m4a out.wav`）
- `Assets/Materials/`：所有材質（店家的在 `Shops/`）；`Assets/Fonts/`：招牌字型與選單字型；`Assets/UI/MainMenu/`：首頁背景與漸層；`Assets/Road/Textures/`：人行道地磚貼圖；`Assets/UI/HUD/`：HUD 圖示
- `Assets/CCU_Gate_Additions/`：中正大學校門的材質、網格、貼圖與產生用的編輯器腳本

- **撞擊效果**（`MotorcycleController`，2026/12/12）：一次撞擊損失 6 km/h 以上算撞到：播放撞擊聲（`Assets/Resources/MotorcycleCrash.wav`，事先產生的音檔，音量與音高依撞擊強度）、畫面往前頓一下並晃動約半秒、撞擊超過 15 km/h 會被彈回一點；並發出靜態事件 `MotorcycleController.Crashed(損失的 km/h)`，固定物件不扣餐。NPC 接觸另由 `DeliveryRun` 處理扣餐與減速，未免傷時播放撞擊音效並晃動約 0.3 秒。門檻在 Inspector 的 Crash 區（`crashSpeedLossKmh`、`knockBackKmh`）

## 操作方式

- W/S：油門／煞車（停住後按住 S 會倒退）　A/D：轉向　空白鍵（或 H）：喇叭（2026/12/13 起；空白鍵原本也是煞車）
- 滑鼠：轉頭看　C：視角回正　Esc：暫停選單（選單裡 Esc 返回上一頁）
- 手把：RT 油門、LT 煞車、左搖桿轉向、右搖桿轉頭、X（西側鍵）喇叭、Start 暫停、B 返回
- 首頁與暫停選單的「操作說明」表由 `MainMenuBuilder.Controls` 產生，改按鍵時一起改再執行「Tools → 首頁 → 建立首頁與暫停選單」

## 手機瀏覽器與觸控

手機開啟 WebGL 後請橫向遊玩。左拇指推搖桿轉向，右拇指按住油門或煞車，停住後繼續按煞車可倒退。空白處滑動轉頭，點「回正」恢復正前方。兩個踏板同時按住時優先煞車。右上角可暫停，轉直向或切到背景時會放開所有操作，在可暫停階段回來後需點選繼續。

- 到 a咖 門前停穩，點「下車」。步行用搖桿移動，靠近櫃檯點「互動」取餐。上下推動搖桿通過取餐挑戰，領取後回機車旁點「上車」。互動鍵文字由 `MobileInput.InteractLabel` 決定：騎車可停車時為「下車」，a咖 步行且已取餐時為「上車」，其餘為「互動」。
- 校門過場按住大煞車鍵，接著左右推動搖桿平衡餐點。到資工館停車點煞停後點「下車」，步行到正門再點「互動」交餐。結局透過對話按鈕繼續。
- `MobilePlatform` 判斷 Android、iOS 和 iPadOS，沿用 uGUI 與新 Input System。`MobileInput` 依關卡及校門階段切換介面，每個控制項由 `MobilePointer` 綁定一根手指。轉頭區位於其他 UI 後方。`MobileControlHints` 在執行期套用手機提示，重建既有選單不需要額外的手機場景。
- 手機版沿用靈敏度滑桿。僅 WebGL 手機在執行期複製 URP 設定（`GameSettings.ApplyMobileQuality`）：關閉 MSAA 與 HDR，主光陰影圖 1024、距離上限 45 m、單層陰影，渲染縮放使長邊約 1280 px；每次載入場景再把相機遠裁切限制在 450 m，並把指數平方霧密度提高到至少 0.0035 來遮住裁切邊緣（桌機維持 1000 m 與原霧）。網頁畫布像素比上限 1.5，依載入時的長邊限制解析度。保留桌機原畫質。
- Editor 在非 Play 模式勾選「Tools → 手機 → 模擬觸控介面」，再按 Play。單一滑鼠可檢查按鈕與搖桿。測完取消勾選。完整劇情自動測試使用既有 `Library/DeliveryStoryQA/request.txt`，內容為 `full-touch`，需先移走舊的 `result.txt`。保持 Game 視窗有焦點。測試會自動定位並輔助小遊戲，實際觸控需另測。
- 建置使用 WebGL 的 `PROJECT:Delivery` 樣板，保留 Gzip、Decompression Fallback 及單執行緒。WebGL 和 Standalone 都定義 `APP_UI_EDITOR_ONLY`，避免遊戲未使用的 App UI 套件在執行期搶先啟動 Enhanced Touch。以 Unity 6000.6.8f1 在獨立工作區執行 `-batchmode -projectPath <專案絕對路徑> -buildTarget WebGL -executeMethod MobileWebBuild.Build -quit`。建置完成後執行 `Tools/deploy-pages.sh`（預設 `Builds/MobileWeb`），把 `index.html`、`Build/` 推到另一個公開 repo `EthanH88555/CCU-Delivery-Hell` 的 `main`（Pages Source 為 `main` / root），只放建置輸出，不放原始碼；本 repo 已不使用 `gh-pages`。Pages 不送壓縮標頭，靠 Decompression Fallback 載入；網址是 `https://ethanh88555.github.io/CCU-Delivery-Hell/`。另可用 `Tools/deploy-vercel.sh [建置資料夾] [--preview]` 部署到 Vercel（固定專案名 `ccu-delivery-hell`，可用 `VERCEL_PROJECT` 改；第一次先 `npx vercel login`）：樣板內的 `vercel.json` 會隨建置輸出，替 `Build/*.unityweb` 補 `Content-Encoding: gzip` 與對應 Content-Type，讓瀏覽器直接解壓；舊建置缺這個檔時，腳本會從樣板補上。Pages 部署不帶 `vercel.json`。上線後另驗手機瀏覽器的瀏海安全區、焦點與音訊。

## 場景渲染最佳化（效能）

- 「Tools → 效能 → 套用場景最佳化」（`ScenePerformancePass`）作用於目前開啟的場景，只處理啟用中的 MeshRenderer，不碰停用的範本，也略過 `Player`、`PlayerMotorcycle`：① 高度小於 0.15 m 且最低點低於 0.5 m 的扁平物（標線、鋪面）不投射陰影，離地的薄板（橋面、雨棚、椅面）保留陰影；② 場景沒有 LightProbeGroup 與 ReflectionProbe 時，把兩種探針使用都設為 Off。可重複執行，第二次不會有變更。
- 地圖 Builder（校園大道、神農店家、樹木、交通模型、寶物、資工館外牆與各道路 Builder）會重建 Renderer，把這些屬性還原。重建後再執行一次本工具。工具會寫入主場景，遵守場景協調規則。
- 2026/12/19 主場景實測：啟用中 MeshRenderer 17,877 個；關閉陰影 1,667 個、關閉 Light Probe 17,877 個、關閉 Reflection Probe 12,872 個。前後渲染比對，路面與車頭像素相同，樹葉差異來自隨時間擺動。
- 2026/12/20 A 線擴充：只掃描指定環境根節點下啟用的 Renderer，排除玩家、動態物件與咖啡店。樹木 LOD1/2 及最長邊小於 0.6 m 的非樹木細節不投影。部分欄杆、燈柱零件使用單層 LODGroup 剔除。道路、標線等指定零件僅在網格不超過 100 頂點時加 Batching Static，樹木不加入。沒有保留遮蔽烘焙。
- `StreetDetailMeshes` 共用 224 面球體及停放機車遠景網格。更新停放車用「Tools → 機車 → 更新路邊速克達模型」，再跑場景最佳化同步實例車色。機車切換／剔除比例 0.04／0.009。一般樹木三級門檻 0.16／0.05／0.0095，校園群植 0.272／0.085／0.025。量測總面數時先讓 TMP 生成文字網格，所有 LOD 加總不等於單幀繪製面數。

## 手機 WebGL 建置的資產精簡（批次工作區專用）

- 在獨立工作區的 WebGL 批次建置加上 `-slimMeshes`（`MobileWebBuild.Build()` 讀這個旗標），會先執行 `MeshSlimPass.StripInactive`、再執行 `MeshSlimPass.Apply`。兩者在專案本體都會丟例外，只允許 `Application.isBatchMode` 且有該旗標時改動，所以**絕不會**改到專案資產與場景（專案規則：已停用的範本與原始網格保留）。
- `StripInactive`：移除場景裡「最上層已停用」的物件（主場景約 833 個，保留 36 個：被其他元件參照、名稱受保護、含相機／光源／音源／交通元件者）。它們是舊版範本，不會顯示，但網格仍被打包並在載入時佔記憶體。
- `Apply`：只處理場景 MeshFilter 用到的 `.asset` 網格；沒有材質使用法線貼圖（`_BumpMap`）就清除 Tangent、清除 UV2，並標成不可讀以免 WebGL 多留一份 CPU 副本。排除：被 MeshCollider 使用的網格（碰撞需要可讀）、咖啡店 `a咖美食_阿梅簡餐`（執行期會切割）、TrafficSystem 的車輛與騎士 prefab（執行期讀頂點）。
- 指令：`Unity -batchmode -projectPath <工作區絕對路徑> -buildTarget WebGL -executeMethod MobileWebBuild.Build -slimMeshes -quit`。工作區可重用上次建置的 `Library/`（只同步 `Assets`、`ProjectSettings`、`Packages`），第二次建置約 10 分鐘。
- 花圃 `Flower_Bed_0..3`：改用 66 頂點的低面數球體（原為 515 頂點的內建球體），每個花圃 177,675 → 22,080 頂點，資產 26 MB → 1.7 MB，位置不變（同一個亂數序列）。重建工具：「Tools → 效能 → 重建花圃網格（低面數）」，只重寫這 4 個網格。花圃群組目前在場景中是停用的。
- 2026/12/19 實測（headless Edge + CDP，WebGL Gzip）：未精簡 data 58.9 MB、建置 66.4 MB、網格 187.9 MB（未壓縮）；精簡後 data 46.9 MB、建置 55.0 MB、網格 97.8 MB。啟動、自由模式、闖關模式前段都無主控台錯誤，靜態景物與未精簡版逐一比對一致。**執行期記憶體未量到可信數字**（整個瀏覽器程序的 RSS 變動 ±100 MB，無法分辨），需手機 Safari／Chrome 實機驗證。
- 尚未處理：Unity AI 推論套件（`com.unity.ai.inference`）有 482 個檔案、約 9.5 MB 被打進建置，WebGL 不支援 Compute Shader，但可能是 Editor 的 AI 助理相依套件，移除前需確認；`bakeCollisionMeshes` 目前為 0，547 個 MeshCollider 在載入時才烘焙，值得實驗改成 1；貼圖與音訊（`Resources/Music` 為 Decompress On Load）尚未調整。
- 貼圖格式：WebGL 預設只出貨 DXT（`PlayerSettings` 內部 API 查得 `Formats=[DXTC]`）。iOS Safari 與許多 Android 瀏覽器不支援 DXT，Unity 會在載入時把貼圖展開成未壓縮格式，記憶體與載入時間變大（此行為依 Unity 文件，未在手機實測）。批次建置加 `-astc`（`MobileWebBuild.UseAstcTextures`，用反射呼叫內部 `SetDefaultTextureCompressionFormat`／`SetTextureCompressionFormatsImpl`）可改出 ASTC。**WebGL 只接受單一格式**：要求「ASTC＋DXT」，日誌顯示實際只剩 ASTC。取捨：手機走原生 ASTC；沒有 ASTC 的桌機瀏覽器（多數 Windows NVIDIA／AMD 的 Chrome）會在載入時展開貼圖。2026/12/19 實測（Gzip，已精簡）：DXT 版 data 46.9 MB／建置 55.0 MB，ASTC 版 data 43.5 MB／建置 51.8 MB，貼圖 37.1 → 31.2 MB；headless Edge（Apple 晶片，原生支援 ASTC）開機與自由模式 0 錯誤，畫面與 DXT 版一致。是否採用 ASTC 需手機實測決定。
- 貼圖與音訊現況：貼圖共約 43 MB（42 張，無可讀貼圖），音訊 17 個約 10 MB（`Resources/Music` 為 22 kHz 單聲道，Decompress On Load）。單看大小改善空間小，未調整。
- 手機車流降級：`TrafficSystem.Scaled`（`MobileDensity = .5`）在 `MobilePlatform.Active` 時把一般車、校園腳踏車（`StudentCount`）、校內加車、大吃加車、午餐步行者與行人的配置數量減半（桌機不變）。Editor Play＋模擬觸控實測：車輛 265 → 132、午餐步行者 10 → 5，`TrafficSystem.Update` 每次 0.70 → 0.31 ms（Editor Mono，非 WebGL）。行人配置 70 → 35，但場上同時出現的行人兩邊都約 32 個（受生成條件限制），所以畫面上的行人數不變。手機上大吃路上的腳踏車約為桌機的一半（小組 2026/12/11 定的「約 100 台」只適用桌機）。數值集中在 `MobileDensity`，要調整只改這一處。
- `bakeCollisionMeshes` 實驗（批次旗標 `-bakeCollision`，2026/12/19，`-slimMeshes -astc`）：data 43.5 → 45.7 MB（+2.1 MB），從點擊開始到 HUD 出現桌機 headless Edge 兩版都約 6 秒（各 2 次，無差異），自由模式騎乘正常、0 錯誤。桌機量不出好處；手機上是否縮短載入未量測，因此**不改 ProjectSettings**，預設建置維持不烘焙。要試可在手機上比較兩個 ZIP。

