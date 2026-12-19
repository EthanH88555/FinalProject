# 校園鋪面、標線與圍牆

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 校園大道標線

- **圓環與自行車道路幅**由 **Tools → 校園 → 更新圓環與自行車道路幅** 維護（會儲存主場景）。以 CampusAvenueBuilder.Roundabout.cs 的 GateKerb 同步廣場、紅線與拓寬柏油，保留原始網格及中央花圃碰撞開口。橋上及南北引道每側外擴 1.2 m，連動步道內緣、支撐、碰撞、活動中心南側轉角及分隔島植栽。路幅調整後重建路網、街道物件碰撞、小地圖並檢查邊界。
- **寧靜湖橋與北橋頭**依 2026/12/14 提供的空拍圖、校門夜景及補充截圖配置。尺寸按既有模型估算。橋上每向一條汽車道，中央雙黃線。兩側自行車道沿 |b| 7.5～12.7 筆直通過，不加凸出的紅磚鋪面。每側各兩組「自行車專用道」與自行車圖案，依騎乘方向排列。北坡東側維持 4 m 線、6 m 間隔的白虛線。橋頭保留三組減速標線及路口四側斑馬線。
- **公車站前分流**依 2026/12/16 街景估算。西側自行車道內側白線在 a 235～249 從 |b| 7.5 平滑外移到 9.24，接島頭前約 6.8 m 的三角形白色斜紋，紅色路緣線延伸至島尾。西側 a 240 補自行車圖案，公車格內側以斜向白虛線（4 m 線、6 m 間隔）接回南下車道。東側維持 a 232～256 長導流線與人字紋。兩側沿分隔島的自行車道淨寬約 3.58 m（|b| 9.12～12.7）。
- **公車站**位於西側南下外車道 a 265～307，雙白線內分兩格，各寫「公車專用」。分隔島位於 a 256～324.6、|b| 7.16～9.12，圓頭距斑馬線 1.6 m。西側島上沿用原有候車亭形式，立柱 a 268～304，分九跨。自行車道從亭後通過，和活動中心人行道分開。東側島為樹木與綠籬。
- **Tools → 校園 → 只重建寧靜湖橋與候車亭** 執行 `CampusAvenueBuilder.UpdateBridge()`，更新大道標線共用網格、橋面圖文、分隔島、植栽與候車亭，保留工學院區、廣場及支線獨立物件。舊場景物件要用下面的完整選單停用。變更車道時同步核對 [交通](traffic.md)。
- 由 `Assets/Editor/CampusAvenueBuilder.cs`（Tools → 校園 → 重畫校園大道標線）產生 `Assets/Prefabs/CampusAvenueMarkings.prefab`（網格 `Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset`），場景裡一個實例 `CampusAvenueMarkings`；標線跟著橋的坡度（a 70～104 上坡、200～232 下坡，高 1 m）
- 校園區原本的標線是 `CCU_Gate_Additions`／`CCU_CampusBridge_Additions` 裡好幾層產生器做的；這個工具**只把大道上舊的白線、黃線、斑馬線、停止線、怪箭頭停用**（SetActive false，名稱列在腳本的 `OldMarkings`，沒有刪除）；校內十字路口南側、公車站旁那道橫跨大道的舊黑黃減速丘（`Low_Black_Yellow_Speed_Hump` 22 塊與畫黑色部分的 `Campus_Avenue_Baked_4`）也依要求列入停用（2026/12/18）——它的外觀早已關掉，卻仍有 6 cm 高的碰撞會讓機車扣速，只剩深色方塊留在路面上；警衛亭前的 `Entrance_Yellow_Black_Hump` 和校內支線的「減速丘」沒有動，舊的自行車圖示也停用（`SwitchOffLegacyShelterAndBikeSymbols`）；橋段舊箭頭與坡道重疊標線由 `SwitchOffBridgePaint` 停用，保留減速丘和校門停止線。之後若重新執行那些校園產生器讓舊標線又出現，再執行一次這個選單就會再停用
- 座標：大道自己的座標系，原點在圓環中心 (14.5, 189.9)，a 沿大道（往北偏東 20°）、b 橫越（+ 為東）；車道 ±7.5 m、自行車道 7.5～12.7 m；十字路口在 a 332～350
- 原橋頭斑馬線（a 73.5～76.5，2026/12/18 已南移，見下方「橋南斑馬線與自行車穿越道」）旁的限速 25 牌子（`Speed_Sign_Post`、`Speed_Limit_Red_Rim`、`Campus_Speed_25`）與斑馬線上的自行車圖示（a ≈ 74 的 `Cycle_Symbol_Wheel`／`Cycle_Wheel_Inset`／`Cycle_Frame`）已移除（2026/12/7；場景裡是停用，`CCUBridgeAndLakeBuilder` 不再產生）
- **校門大道**進出各一條汽車道，北上直行兼左轉、南下直行兼右轉，接橋面單車道。入口停車桿依街景移至植栽分隔島旁 a 36，出口桿維持 a 23.5。兩桿皆維持抬起。
- **大門口自行車道**由 a 18 起以短白虛線（1 m 線、0.5 m 間隔）和紅色路緣線分隔。門塔間每側寬 4.6 m，a 24～33 漸寬到 5.2 m。東側入口與西側支線穿越處各寫「自行車專用」，舊箭頭停用。西側支線中心 a 44，開口 a 38.5～49.5，支線口畫兩排白方塊（原本銜接的黃色網狀線，2026/12/18 依要求移除），警衛亭後方 a 31.95～41.55 增設植栽島與反光標記。白虛線由北端（自行車穿越道）往南排，最後一段接上穿越道南排方塊；紅色路緣線延伸到橋南斑馬線。
- **校門西側路口**依 2026/12/18 提供的 2025/8 街景，以警衛亭分隔島及行人位置估算。Tools → 校園 → 更新校門西側路口（會儲存主場景）更新標線、支路柏油、連續路面碰撞、兩側步道與綠籬。支路與橋南穿越道不設號誌。重建後更新路網、街道物件碰撞、小地圖並檢查邊界。
- **橋南斑馬線與自行車穿越道**由北往南依序為南下停止線 a 61.5～61.9、斑馬線 a 56.5～59.5（`BridgeCw0`／`BridgeCw1`）、黃色斜紋 a 54.65～56.21、自行車穿越道 a 51～54.3（`BikeXingA0`／`BikeXingA1`）、北上停止線 a 50～50.4（`NorthStopA`）。穿越道是兩排 0.44 m 白方塊，間隔同寬，讓兩側自行車道互相迴轉。兩條縱向自行車道直接開口接進穿越道，呈 ∩ 形（2026/12/18 依要求）：北排靠斜紋，從路緣畫到路緣（|b| ≤ 12.13）；南排只畫在兩條自行車道分隔線之間（|b| ≤ 7.72）。方塊中心距 7.5 ÷ 8.5 ≈ 0.88 m，讓 b ±7.5 的縱向虛線正好接到南排兩端的轉角方塊。從警衛亭分隔島島頭到穿越道不畫雙黃線，保留島頭黃框、支路分向線及 a 61.9 以北的橋面雙黃線。兩側自行車道內各有一個自行車圖示，朝向從該側出發的騎士，前方箭頭指向對側。橋面白線從南下停止線起畫，紅色路緣線則延伸到斑馬線。南下車道箭頭與兩側自行車圖示已配合退到穿越道南側。這道斑馬線與穿越道沒有登錄在交通路網，NPC 不會在此停讓。
- **活動中心前十字路口**南側圓角半徑 3.8 m、北側 5 m。工具 **Tools → 校園 → 更新活動中心路口圓角** 會儲存主場景。先重建橋段共用標線和四角柏油，再從 `Assets/CCU_Gate_Additions/CampusAvenue/Meshes/` 的原始步道產生圓角網格複本，替換表面、碰撞與垂直路緣。保留東西支線原有直線步道及北側紅磚緩坡。
- `CampusRoadEnds` 將西側柏油與兩側人行道接到校園地面邊緣，北側紅磚大道及人行道延伸至 a 567.04。東側原柏油面比工學院高 2 cm，接縫以 35 cm 長的柏油緩坡封住，避免從工學院方向看到草地。
- **校內十字路口東西支線（2026/12/13，依 `Reference/` 2010 年共同教室大樓、全家、寧靜湖一帶的 Google 街景截圖）**：支線（中心 a 341、半寬 9 m、西至 b −154.97，東至 b 120 接工學院；c = a − 341）改成中間每向一條 3.7 m 汽車道（|c| 0～3.7）、兩側植栽分隔島（|c| 3.7～4.9，從 |b| 23.5 至西側 149.97、東側 110，中段斑馬線處 |b| 58.6～69.4 斷開）、外側慢車道（|c| 4.9～9）。分隔島：0.2 m 高的路緣石、尖端 2 m 黃黑相間、離尖端 0.55 m 立警示牌（黑白相間的桿子、黑色菱形板上九顆黃色反光圓點，16 支，各有 BoxCollider）、島外 0.3 m 一圈 0.12 m 寬的黃線、島上是開滿小黃花的花叢（見下方「分隔島植栽」，沒有碰撞）。標線：路口斑馬線（|b| 16～19）、中段斑馬線（|b| 64 ± 1.5）、雙黃線（路口到 |b| 38.5、中段斑馬線前後 14 m）其餘黃色分向虛線（4/6 m）、慢車道外緣黃色路緣線（|c| 8.6～8.75）、汽車道與慢車道箭頭（|b| 35.4）、慢車道自行車圖示、中段斑馬線兩側汽車道的停止線（|b| 61.7～62.1、65.9～66.3）（停止線前原本畫的白色 X 已依要求拿掉，2026/12/14）；黃黑斜紋減速丘三處（|b| 20.9～22.1、60.2～61.4、66.6～67.8，只有外觀、高 4 cm、沒有碰撞）、減速丘前汽車道寫「慢」（6 個）。程式在 `Assets/Editor/CampusAvenueBuilder.CampusArms.cs`（`ArmIslands`、`ArmHumps`、`ArmSlowText`，常數在檔案開頭），同一個選單一起重建。原本支線的 4.5 m 車道虛線與白色邊線拿掉。NPC 車道與自行車的位置見 [交通](traffic.md)
- **工學院道路的分隔島（2026/12/13，依 2025/8 工學院一館與二館之間的 Google 街景截圖）**：組員的工學院模型 `Assets/EngineeringBuilding/engBuilding.fbx` 東側道路與南側彎道上，原本有 16 條只有路緣和泥土的 `圓柱體` 分隔島。每條寬 2 m、長 42 或 62 m，兩端是圓的，成對夾著中間 9 m 的道路，外側各有 2.5 m 柏油。保留內側路緣，分隔島縮至寬 1.3 m，外側慢車道加寬至 3.2 m。植栽帶配置：灰色低路緣石（0.2 m，兩端 2 m 黃黑相間，離尖端 0.55 m 各一支和支線相同的警示牌，共 32 支，在下面說的碰撞裡面，沒有自己的碰撞）、裡面是約 0.7 m 高的綠色灌木叢（見下方「分隔島植栽」）、中線每隔約 8.5 m 一棵 `Tree.prefab`（共 92 棵，樹幹有碰撞）。每條植栽帶上方另有一塊看不見的 1 m 碰撞（方塊加兩端直立膠囊，形狀和分隔島相同），機車不會衝過路緣、騎進灌木（原本 0.2 m 的路緣用約 12 m/s 就能衝上去）。程式在 `Assets/Editor/CampusAvenueBuilder.EngineeringIslands.cs`，用同一個選單 Tools → 校園 → 重畫校園大道標線 重建，放在 `CampusAvenueMarkings` 的「工學院分隔島」底下。每次重建都從場景裡 `engBuilding` 的 `圓柱體` 量位置，所以組員移動模型後重新執行就會跟著走。模型原本的 33 個 `圓柱體`（路緣和泥土面）在主場景停用，沒有刪除，FBX 也沒改。路燈沒有做；標線見下一項
- **工學院道路標線（2026/12/13，依同一批 2010 年街景截圖）**：`CampusAvenueMarkings` 的「工學院道路標線」（`Assets/Editor/CampusAvenueBuilder.EngineeringMarkings.cs`）。所有路緣內 0.25 m 一條 0.12 m 黃線（轉進側路的圓角也畫，停車場入口斷開）、每條植栽帶外 0.3 m 一圈黃線；東側道路與南側彎道的中線在植栽帶之間是黃色分向虛線（4/6 m），彎道、和西側道路的 T 字路口一帶是雙黃線；西、中、北三條沒有植栽帶的路是黃色虛線，路口前 12 m 改雙黃線。植栽帶的缺口：中途的缺口畫一道 3 m 斑馬線，路口兩邊的缺口各一道；側路進路口處也有斑馬線。每道斑馬線前在來車那半邊畫停止線；有植栽帶的路在停止線前 10 m 的汽車道寫「慢」（停止線前原本畫的白色 X 已依要求拿掉，2026/12/14）。**資工館北端與工學院二館之間的缺口**（模型座標 z 368～386，常數 `EngParkingGaps`，2026/12/14，依 2026/12/13 23:51～23:54 的街景截圖，截圖沒有放進 `Reference/`）改成兩端各一道斑馬線（貼著植栽帶尖端，像路口），中間兩側路緣各 2 格沿路緣的汽車停車格（平分兩道斑馬線之間，每格約 5.2 m 長、2.5 m 寬，白線；2026/12/14 依要求取代原本每側 4 格的垂直停車格，格數與寬度在常數 `EngGapBays`、`EngGapBayWidth`；這段不畫路緣黃線與中線）。全部在 `engBuilding` 自己的座標系畫，跟著模型移動；路緣從柏油網格 `平面.002`、植栽帶從 `圓柱體` 每次重新量，但各條路的中線與側路斑馬線位置是 2026/12/13 模型量的常數，組員換了道路不同的模型要改這些常數。照片裡的「大客車」停車框位置不確定，沒有做
- **工學院停車場與大樹（2026/12/13，依 `Reference/` 空拍截圖）**：`CampusAvenueMarkings` 的「工學院停車場與樹林」（`Assets/Editor/CampusAvenueBuilder.EngineeringParking.cs`）。L 形工學院一館（資工館）長翼北側、轉角內的停車場：0.18 m 高的柏油平台（模型的柏油材質，邊緣用路緣石材質，有 MeshCollider），模型座標 x -4～80、z 341～359，中間 7 m 車道（z 346.5～353.5），兩側 2.5×5.5 m 白框停車格（南排 26 格、北排 32 格），從西側道路北端（轉進北側道路處）經過人行道的車道（x -4～3）進出，路面上有 1.4 m 的緩坡（機車能騎上去，已用射線確認高度連續）。停 32 台車（複製車流的轎車／休旅車網格，沒有車流腳本，各有 BoxCollider，車色 `Assets/Materials/Campus/ParkedCar_Paint_*.mat`）。大樹用 `Tree.prefab`（名稱 `Tree_停車場_…`／`Tree_樹林_…`，小地圖不畫）：停車場和建築之間一排 8 棵、停車場北側一排 8 棵、入口附近 4 棵，短翼北側靠東側道路一片樹林 38 棵，樹林地面是深色落葉（`CampusGrove_LeafLitter.mat`，沒有碰撞）
- **資工館人行道（2026/12/14，依同一批 23:51～23:54 的街景截圖）**：`CampusAvenueMarkings` 的「資工館人行道」（`CampusAvenueBuilder.EngineeringParking.cs` 的 `CsieSidewalks`，路段在常數 `CsieWalks`）。工學院一館（資工館）臨路的兩側人行道（東側道路西側 x 108.5～112、z 308～378；北側道路北側 z 302～305.5、x 8～104）：離路緣 1 m 每 8 m 一棵 `Tree.prefab`（`Tree_人行道_…`，縮放 0.85～1.1，21 棵，樹幹有碰撞），種在 1.2 m 方形樹穴（深色土＋路緣石框，材質 `Assets/Materials/Campus/CampusTreePit_Soil.mat`）。路邊汽車格長 6 m，共 8 格。東側正門前整段慢車道淨空，z 355～367 不畫停車格。北側寬 2.5 m，分布於 x 11～23（2 格）、47～65（3 格）、83～101（3 格）。卸貨黃網線維持 x 71～77，兩端各留 6 m 淨空。車格和卸貨區前中斷路緣黃線。停車格由 `EngineeringMarkings` 依 `CsieCarBayRows()` 畫。格子裡沒有停車。模型的人行道（0.17 m）沒改
- **電機系入口與卸貨區**（`engBuilding` 座標）在北路 `EngNorth` 的 x 31.5～34.5 新增斑馬線（`EngMidCrossings`），兩個方向各有停止線。側門前的卸貨區由 `CsieWalk.loading` 指定，長 6 m、寬 2.5 m，畫黃色外框和雙向 45° 交叉線。入口與側門階梯前的兩段舊步道已整合到整片臨路鋪面。
- **建築與人行道銜接**：開啟主場景、退出播放模式後，執行 **Tools → 校園 → 只重建建築銜接步道**（`CampusAvenueBuilder.BuildingWalks.cs`）。只更新 `CampusAvenueMarkings` 內的「資工館人行道／入口步道」、「建築銜接步道」與對應網格，不儲存場景。重畫校園大道標線也會重建這些鋪面。更新後重新產生小地圖。
  - 資工館南、東側鋪到牆腳，後門接停車場。工學院二館西、南側延伸到外牆與兩處階梯側邊。大道東側後棟以 4 m 步道穿過樹列，接到臨大道側與正面（西側舊後棟已由文學院取代，移除該側舊步道）。新增鋪面有 MeshCollider，步行面高 0.17 m。
  - 社科院（`CCU_SocSci_Building`）與文學院（`CCU_Liberal_Building`）四面補鋪人行道，分別銜接校園大道人行道、東西支線北側人行道及 `平面.009`（含東南圓角），並於 `WalkPlanters` 補齊樹穴與綠籬框；兩棟 FBX 開啟 `Generate Colliders`（非凸 `MeshCollider`）防止穿模。
  - **文社院中央分隔島**（`CampusAvenueBuilder.NorthMedians.cs`）：依 2026/12/20 提供的空拍與街景照，於紅磚大道兩側（`|b| = 4.0～6.4`、寬 2.4 m，中央留 8 m 紅磚步行主道、外側各留約 5.1 m 通道）配置三段植栽分隔島（`a` 365.5～394.5、404.5～443.5、453.5～484.5，對齊兩院主入口與文學院中庭拱門留 10 m 橫向通道）。含 0.22 m 灰色路緣（MeshCollider）、`PlantBed` 低面數灌木叢（約 2.5 萬三角形、關陰影）、26 棵 `Tree.prefab` 行道樹與 1 m 隱形防穿模碰撞體，隨「只重建建築銜接步道」一併更新。
  - 管理學院及大禮堂沿建築外側補鋪，管理學院南門另以步道接到斜向人行道，保留前庭草坪。沿用 `平面.007`、`平面.008` 原有的 0.17 m 碰撞面，石板視覺層提高 6 mm 以免跟草皮閃爍。
  - **活動中心廣場與步道**（`CampusAvenueBuilder.ActivityCourt.cs`）：依 2026/12/14 提供的兩張空拍圖和場景俯視圖配置，尺寸依場景估算。入口以紅磚弧面、石材鑲邊接到路口，保留公告牌及機車列。西側斑馬線經樹穴兩側通往側門、後棟。湖側步道在既有護欄內，從 0.17 m 緩升到 0.24 m 的中庭。鋪面使用 MeshCollider，樹木沿用樹幹碰撞。62 棵樹、樹穴和綠籬隨建築步道重建，存於「建築銜接步道／活動中心廣場與步道」，獨立於橋頭植栽 Prefab。
  - 外緣轉角、磚縫 UV 依 `engBuilding` 現有網格量測。更換模型需核對邊線及階梯。若變更 `RouteGarden.BendEdge`、`CsieAndEng2` 的植栽位置，需一併調整 `WalkPlanters`。植栽重建時略過新增的步道碰撞，維持原本的樹列與灌木。
- **分隔島植栽（2026/12/13）**：支線與工學院分隔島的花叢／灌木都由 `Assets/Editor/CampusAvenueBuilder.Planting.cs` 的 `PlantBed` 產生：照分隔島形狀堆一個中間高、邊緣貼齊路緣、兩端收尖、有起伏的土堆，表面插滿方向不一的葉片卡（程式畫的半透明葉叢貼圖 `Assets/Materials/Campus/Textures/PlantLeaves.png`，Alpha Clip、雙面），支線的花叢另外撒小黃花卡（`PlantFlower.png`）。樣式 `FlowerBed`（支線：高 0.4 m、每平方公尺 60 張葉片、170 朵花）、`ShrubBed`（工學院：0.72 m、30 張、沒有花）。材質 `Assets/Materials/Campus/CampusPlant_Inner.mat`、`CampusPlant_Leaves.mat`、`CampusPlant_LeavesLight.mat`、`CampusPlant_Flower.mat`；貼圖和材質只在不存在時建立，要改顏色或圖案先刪掉再重建。三角形數：支線兩側約 12.7 萬、工學院約 11.4 萬，WebGL 太重時先降低 `FlowerBed`／`ShrubBed` 的 cards、flowers。原本的 `CampusHedge_IsleGreen`、`CampusHedge_YellowFlower`、`CampusHedge_FreshGreen`、`CampusHedge_DarkGreen` 材質已不再使用（保留，沒有刪除）
- 「公車專用」「自行車專用」「自行車專用道」「慢」用 TextMeshPro，字型是另一個子集 `Assets/Fonts/NotoSansTC-Bold-Road.otf`（「公車專用慢停自行道」），新增路面字要重新擷取這個子集（`pyftsubset NotoSansTC-Bold.otf --text="<全部的字>" --layout-features='*'`），工具發現圖集缺字時會重填圖集並保留原有的字

## 橋頭至資工館植栽

- 依 `Reference/` 2026/12/14 01:25～01:34 的街景、空拍和 Unity 範圍截圖配置。從寧靜湖北橋頭東側林地，經校內東支線、管理學院南彎、工學院東側道路，到資工館與工二館。保留原本的道路、分隔島、停車格及樹林。植栽帶的位置依現有模型估算，林緣以高低灌木表現，沒有改變地形。
- 場景沿用 `CampusAvenueMarkings`，其下的 `Assets/Prefabs/CampusRoutePlanting.prefab` 為獨立巢狀 Prefab。打開主場景、退出播放模式，執行 **Tools → 校園 → 只重建橋頭至資工館植栽**。這會更新該植栽 Prefab 和其樹穴、灌木與花叢網格，保留其他道路內容，不儲存主場景。移動工學院模型後，先重建道路，然後再重建植栽、更新街道物件碰撞及檢查邊界。
- `Assets/Editor/CampusAvenueBuilder.RoutePlanting.cs` 在 `engBuilding` 座標系按地面碰撞體、樹距和開口配置，從既有分隔島葉面取樣附加小黃花。修改配置請改此檔，重建時會替換植栽 Prefab 內的物件。`Assets/Editor/TreeBuilder.Route.cs` 產生開展樹冠、花樹、幼樹、林下灌木四款模型，共用樹幹和葉片著色器，各有三級 LOD 及樹幹碰撞。花樹的粉紅花簇使用程式繪製的 `Assets/Trees/Textures/CampusBloom.png`。模型已存在時沿用，更新樹形可在 Editor 呼叫 `TreeBuilder.RouteTree(form, rebuild: true)`。
- `RouteGarden.Grow` 將植栽分為 11 區，林下植被再按 11 條植栽帶分開取亂數。`Area` 的兩個起始值分別是原版亂數抽取次數和先前樹木總數，用來重現既有位置、樹種與編號。修改單一區域時保留其他區的起始值。相鄰區域仍共用樹距檢查，避免樹幹重疊。
- 校內十字路口東西兩側分隔島共用 `IslandRows` 與 `Tree_CampusSapling.prefab`。樹列距島頭約 3.8 m，株距約 10 m。從路口往西每排先種 4 棵，跨過斑馬線後再種 8 棵，西側合計 24 棵。

## 資工館外牆（2026/12/14）

- 依 `Reference/` 2026/12/14 16:25～16:27 的 Google 街景截圖（植栽帶道路旁的資工館長翼與短翼）重做組員的工學院一館模型 `engBuilding/CCU_Engneering_Building1`（`Assets/EngineeringBuilding/CCU_Engneering_Building1.fbx`）外牆；FBX 沒改。
- 程式 `Assets/Editor/CsieFacadeBuilder.cs`。從模型的磚牆、玻璃、冷氣子網格自動找出臨外的外牆與窗洞（5 cm 柵格；玻璃要在磚面後 0.2～0.6 m，且至少一半窗洞中心後方有玻璃才算外牆，排除內側牆面），後面沒有模型玻璃的開口不算窗：那是模型的穿堂（長翼兩處、短翼東側入口兩處，有側牆與天花板，可以騎過去），蓋上玻璃會變成「騎穿玻璃」。2026/12/14 的模型找到 8 面外牆、310 扇加裝窗框的窗（排除側門塔樓遮住的 5 扇與正門走廊的 2 扇，略過 3 個穿堂開口）。產生一個網格 `Assets/Road/Meshes/CsieFacade_Meshes.asset`（65,962 個頂點、14 個子網格）和 Prefab `Assets/Prefabs/CsieFacade.prefab`：
  - 每扇窗：灰色水泥雨遮、窗台與窗下飾帶，深灰鋁窗框（直櫺、橫櫺），模型玻璃前 3 cm 一片深色玻璃，約三成換成米色窗簾。兩種玻璃都關閉環境反射，否則天空盒會把每片玻璃照成淺藍
  - 模型外露的 214 台冷氣補上風扇格柵，另加分離式冷氣 71 台、窗型冷氣 49 台；每 3 個窗間牆一支白色落水管與管箍（16 支）。位置用固定雜湊，重建結果不變
  - 材質在 `Assets/Materials/Campus/`：`CsieBrick`（程式畫的暗紅褐二丁掛貼圖 `Textures/CsieBrick.png`，依模型磚牆 UV（每公尺 0.25）設定縮放）、`CsieGlass`、`CsieGlass_Curtain`、`CsieTrim`、`CsieFrame`、`CsieAcCasing`、`CsieAcFront`（`Textures/CsieAcFront.png`）、`CsiePipe`
- **長翼電機系入口**的模型座標為 `engBuilding` 座標減去 (12.1, 0, 312)，臨路外牆 z = 0。`MoveEntrance` 每次從原 FBX 複製，將 x 22.5～49.5 的門廊、穿堂、階梯、柱子、紅格柵與塔頂西移 9 m，原 x 13.5～22.5 的窗格移至 x 40.5～49.5，保留太陽能板、支架和屋頂樓梯間。副本寫入 `Assets/Road/Meshes/CsieBuilding.asset`，主場景的 MeshFilter 和非凸 MeshCollider 共用它。
- **資工館正門**在短翼東面（模型 x 約 90、中心 z 28.5）。`CsieFacadeBuilder.Front.cs` 依正面照片加上淺粉褐直貼磚（`CsieFrontTile`）、白色圓柱、灰色柱腳、二樓米色走廊和欄杆、深色窗帶、金色楷書館名。館名沿用 `kaiu SDF`。建築網格複本去除舊紅格柵與菱形山牆，門廳玻璃連同碰撞後退 2.5 m。外側兩根新圓柱使用膠囊碰撞，內側兩根保留模型碰撞。
- **兩面山牆**由 `CsieFacadeBuilder.Crowns.cs` 共用同一個菱形山牆，紅色鋼架連接前後緣（進深 2.46 m），內含 3×3 紅色對角鋼架、整面天藍反光玻璃（`CsieCrownGlass`）及中央外凸 40 cm 的紅框玻璃窗盒（2026/12/19 依資工館照片補上）。電機系側在入口上方的窗帶間設「電通館」深藍圓端金字牌，館名使用 `kaiu-CampusSigns SDF`，保留下方系名與公告欄。
- **電機工程學系招牌**位於模型 x 23.63～30.38 的兩柱間。下層格柵前有米色橫帶、深棕牌、金字及紅框公告欄。獨立的 `Assets/Fonts/kaiu-CampusSigns SDF.asset` 使用 `kaiu.ttf`，取樣字級 64、padding 6、512×512，加入字元後設為 Static。保留原「資工館」圖集。
- **側門**中心在模型 x 60.75，磚塔寬 4.1 m、外凸 0.6 m、高 19.6 m。門寬 1.8 m、內凹 0.5 m，上方有雨遮，樓梯平台窄窗中心高度為 5.4、9、12.6、16.2 m。門前四階各深 0.3 m、寬 2.4 m。`SideDoor` 上的 10 個 BoxCollider 分別對應塔樓、門洞內壁與階梯。
- **Tools → 校園 → 只重建資工館外牆 Prefab**：只更新上述網格、材質與 Prefab，不動場景。網格資產原地更新（刪掉重建會讓 Prefab 參照失效）。
- **Tools → 校園 → 重建資工館外牆（含場景材質）**：**會修改並儲存主場景**，執行前先通知組員。把 `CCU_Engneering_Building1` 的磚牆材質槽（原本 `Entrance_Warm_Pink_Brick 1`、`North_Connection_Brick`，與活動中心、大禮堂等共用）換成 `CsieBrick`、冷氣槽（`Mat_White`）換成 `CsieAcCasing`，都是場景覆寫。玻璃槽不換：模型的玻璃子網格也畫屋頂，換掉屋頂會變暗。並在建築底下放 `CsieFacade` 實例（本地座標歸零，Static 旗標同建築），沒有碰撞時加上 MeshCollider（見下方）。
- 2026/12/14 已用含場景材質的選單套用到主場景（Hierarchy：`engBuilding` → `CCU_Engneering_Building1` → `CsieFacade`），並重新產生小地圖。
- 組員更換 FBX 後先核對入口切線、屋頂保留範圍、側門及步道座標，再執行產生器。報告的外牆、窗戶數明顯變少時，檢查模型材質名稱是否還在 `BrickSlots`／`GlassSlots`／`AcSlots`。
- **校園柱子碰撞**由 `StreetCollidersBuilder.BuildData` 比對原柱模型和可見合併網格，將東、西側校園大樓的 12 根白色立柱及活動中心廣場 4 根燈柱寫入 `Assets/Resources/StreetColliders.asset`，由遊戲載入時建立碰撞體。既有門廊石柱保留原碰撞體。柱位改變後執行 **Tools → 地圖 → 更新街道物件碰撞**。
- 尚未重現照片中的第 6 層、基座金屬圍欄與轉角低矮灰色附屬建築。

## 建築館名（2026/12/18）

- 依要求在組員 `engBuilding.fbx` 的建築上寫館名，樣式同資工館正門館名（金色楷書加深色陰影，字距 45）。模型沒改。位置用各建築的模型座標，兩棟的正面都朝模型 −x；組員換模型後要重新量常數（`CampusHallNamesBuilder.Signs`）。
  - **工學院二館** `engBuilding/CCU_Engineering_Bldg2`：臨路（西面，對著資工館）兩個中庭門廊的橫樑，南門廊「化工館」、北門廊「機械館」（俯視圖北朝上時，下面那棟寫化工館、上面那棟寫機械館）。橫樑正面 x 9.30、高 8.3～10.15 m，南段 z −135～−105、北段 z −60～−30；字級 11.5，中心在 z −120／−45、高 9.22 m，離橫樑 7 cm。Prefab `Assets/Prefabs/Eng2HallNames.prefab`。
  - **大禮堂** `engBuilding/CCU_Auditorium`：正門四根柱子上的橫樑（x 4.73、高 10.85～12.15 m）有模型預留的兩塊招牌（材質 `Mat_Aud_Sign_Gold`，匯入後是淺灰色），x 4.62、高 11.12～11.98 m、z 1.30～2.23 與 −2.22～−1.29，從正面看左塊寫「禮」、右塊寫「堂」。字級 8，依圖集裡的筆畫範圍置中在招牌上（kaiu 的字形框比筆畫寬，`textBounds` 也會算進字距，不能直接用）。Prefab `Assets/Prefabs/AuditoriumName.prefab`。
- 程式 `Assets/Editor/CampusHallNamesBuilder.cs`，每棟一個 Prefab（每個館名一組字＋陰影，TextMeshPro），放在該建築底下、本地座標歸零。字型用 `kaiu-CampusSigns SDF`（與資工館的 `kaiu SDF` 同為 `kaiu.ttf`，原「資工館」圖集不動）。工具會補上圖集缺的字（2026/12/18 加入「化」「械」「禮」「堂」，管理學院工具加入「管」「理」「院」）後設回 Static；這個字型資產若由資工館工具重新建立，要再執行本工具與管理學院工具補字。英文行（`Name` 的 `latin`）改用 TMP 內建的 `LiberationSans SDF` 粗體，kaiu 內建的英文字是等寬字，不好看。補字後若 Console 每次重繪都出現 TMP `MissingReferenceException`（字型更新佇列卡在已刪除的暫時文字物件），重新編譯腳本即可清掉。
- **Tools → 校園 → 只重建建築館名 Prefab**：只更新 Prefab 與字型圖集，不動場景。**Tools → 校園 → 放上建築館名（不存場景）**：另把缺少的 Prefab 放到各建築底下，只標記場景已修改，存檔前先通知組員。新增建築的館名時，在 `Signs` 加一筆再執行。

## 管理學院正背面（2026/12/18）

- 依使用者提供的正門照片（`~/Downloads/379706129.jpg`，沒有放進 `Reference/`）改組員模型 `engBuilding/CCU_Management_Bldg`（`engBuilding.fbx`）的兩個入口；模型沒改。照片是高大的開放門框：灰色方柱、灰邊紅磚大樑、柱頂階梯狀柱頭、大樑上每根柱子正上方一個深色小方塊、前後排柱之間的灰色細繫樑，中央開間大樑下的灰色橫帶寫金色「管理學院」與「College of Management」。
- 程式 `Assets/Editor/ManagementFacadeBuilder.cs`，網格 `Assets/Road/Meshes/ManagementFacade_Meshes.asset`（原地更新），Prefab `Assets/Prefabs/ManagementFacade.prefab`（放在建築底下、本地座標歸零）。材質沿用場景裡這棟的 `Assets/EngineeringBuilding/Mat_Mg_Concrete_Light`、`Mat_Concrete_Grey`、`Entrance_Warm_Pink_Brick 1`（紅磚 UV 每公尺水平 0.2632、垂直 0.25，與模型一致）；深色方塊用自己的霧面材質 `Assets/Materials/Campus/ManagementOrnament.mat`（模型的 `Mat_Metal_Gate` 是金屬，陽光下反白）。館名由 `CampusHallNamesBuilder` 的文字函式產生。新增的東西都在 6 m 以上，沒有碰撞。
- **正面**（模型 −x 側，朝路）：模型原有兩排各 6 根柱（1.08 m 見方，前排 x 5.44～6.52、後排 11.52～12.60）、2.6 m 高平台、紅磚大樑（底 11.2、頂 13.22 m）和每 4.37 m 一道的短樑。加上：12 個柱頭（9.75～11.2 m）、柱線上的繫樑（9.5～9.75 m）、中央開間的橫帶（x 5.5～6.3、9.0～11.2 m；「管理學院」字級 12、字距 70，英文 LiberationSans 粗體字級 5，乳白色），以及門框上層：柱子以壁柱延伸到 16.9 m，上面一對紅磚樑（16.9～18.4 m）加灰色壓頂（到 18.75 m，外挑 0.15 m），短樑位置同下層，與兩翼屋頂齊高，讓門框像照片一樣與建築同高。深色方塊在上下兩道大樑正面、每根柱子上方。
- **背面**（+x 側）：兩翼之間的橋接量體架在 6 根約 0.94 m 柱子的兩層柱廊上（柱 x 85.22～86.16，量體底 7.8 m）。照片只拍到正面，背面依要求沿用同一套樣式：柱頭（6.45～7.8 m）、量體底緣每根柱子上方的深色方塊、中央開間橫帶（x 85.5～86.2、6.0～7.8 m，「管理學院」字級 9.5、英文 3.8）。
- **Tools → 校園 → 只重建管理學院正背面 Prefab**：只更新網格、材質、字型與 Prefab。**Tools → 校園 → 放上管理學院正背面（不存場景）**：另把 Prefab 放到 `CCU_Management_Bldg` 底下，只標記場景已修改，存檔前先通知組員。量測值都在程式常數，組員換模型後要重新量。
- 上層樑正好疊在原有大樑與短樑上方，俯視輪廓幾乎不變，所以沒有重產小地圖；地面可通行範圍沒變，不需要更新街道碰撞或邊界牆。

## 校園物件貼地（2026/12/10）

- 校園產生器（`CCU_Gate_Additions`、`CCU_CampusBridge_Additions`）做的人行道、廣場是**沒有厚度的平面**，浮在草地上方 0.15–0.24 m，從車道或草地看得到底下的空隙；大道的樹座（`Closed_Tree_Pit`，由合併網格 `Campus_Landscape_Baked_3` 畫出來）、活動中心旁的樹座（`Stone_Tree_Pit`）、大道路邊綠籬（`Campus_Roadside_Hedge`）也懸空約 13 cm
- 修正工具 `Assets/Editor/CampusGroundingBuilder.cs`（Tools → 校園 → 修正校園物件貼地（鋪面側邊、樹座、綠籬），**會修改並儲存主場景**，執行前要先跟組員說）：
  - 沿每片鋪面平面（平的，或橋頭斜坡、橋上的人行道這種斜的）的外緣補直立的側面（路緣石材質 `Curb`，在鋪面邊緣外 1 cm，蓋住原本有些顯示成全黑的路緣石側面；放在同一個位置會閃爍），往下到旁邊地面（車道、草地、橋上的自行車道）以下 2 cm；旁邊是同高的鋪面就不補。**只有外觀、沒有碰撞體**（騎上騎下跟原本一樣）。放在場景根物件 `CampusPavingSkirts`（網格 `Assets/Road/Meshes/CampusPavingSkirts_Meshes.asset`），重新執行會整組換掉
  - 懸空的樹座與綠籬（名稱在腳本的 `Grounded`）往下移到貼地，由合併網格畫的會連合併網格一起移；已經貼地的不會再動
- **重新執行校園產生器後，再執行一次這個選單**（和「換掉校園的舊樹」一樣）

## 大學路校園側人行道與圍牆

- 大學路北側（校園那側）依 `Reference/` 的夜間實拍照片（`125EF1BA-…`、`5E583397-…`，2026/12/10）重做，從路緣往校園：4 m 深灰色人行道（地磚上刻圓圈，程式畫的貼圖 `Assets/Road/Textures/CampusWalk_Circles.png`）、細水泥邊、草地（黑色柱燈＋白色圓球燈罩，每 16 m 一支）、紅磚波浪邊的花台（金葉灌木與開紅花的仙丹，一段一段交替）、校園圍牆（紅磚柱＋白色階梯狀柱頭、正面方框，中間黑色鐵欄杆，上段一排小拱）、圍牆後面一排大樹。全部是網格＋純色／程式畫的貼圖，沒有貼照片
- 範圍（大學路座標 x'）：-330（地圖西邊路障）～校門廣場西側、校門廣場東側～202（地圖東邊路障）；靠廣場那端沿廣場斜的路緣石（`Outer_Continuous_Kerb`，|x'| ≈ 33.75 − 0.35 × (z' − 22.25)）收邊。z'：人行道 22.25～26.25（高 0.15）、柱燈 26.75、花台 27.75（波浪）～29.3、圍牆 29.6、樹 ≈ 32.6
- 由 `Assets/Editor/CampusFrontageBuilder.cs`（Tools → 校園 → 建立大學路校園側人行道與圍牆，**會重新放場景實例**，要存場景前先跟組員說）產生 `Assets/Prefabs/CampusFrontage.prefab`（網格 `Assets/Road/Meshes/CampusFrontage_Meshes.asset`、材質 `Assets/Materials/Campus/`），場景裡一個實例 `CampusFrontage`（放在大學路座標：位置 (0, 0, 150)、轉 20°）；重新執行會重建 Prefab 與場景實例，手動修改會被蓋掉，要改就改腳本最上面的常數（範圍 `Stretches`、各條帶的 z'、柱距 `PillarSpacing`、燈距 `LampEvery`）。這組用自己的亂數
- 碰撞：人行道、草地各一個 BoxCollider，花台＋圍牆合成一個 BoxCollider（騎不進花台），柱燈、樹各自有碰撞體
- 原本這一側的人行道、行道樹、樹穴、花台燈：`ShennongRoadBuilder`（`DaxueRoad_Sec1`）與 `DistrictRoadsBuilder`（`DaxueRoad_Ext`）不再產生（亂數照樣抽，南側的樹不會移動）；現有的 `ShennongRoad` Prefab 是用 `ShennongRoadBuilder.RemoveDaxueNorthSide()` 拿掉的（只拿掉北側那 48 個物件）
- 改完執行 Tools → 小地圖 → 重新產生小地圖；行人路線（大學路北側 z' 24.8）不用改
- **校門廣場兩側的低矮石牆**（校門區的場景物件 `Restored_Left_School_Stone_Wall`、`Right_Low_Stone_Boundary_Wall_Combination`，沿廣場斜邊）原本一直做到大學路路緣（第一支柱子在 z' 22.5），擋住這條人行道（2026/12/10）：最南邊兩段（柱子、牆、壓頂、菱形飾板，z' < 28）**停用**（沒有刪除），畫它們的合併網格 `Stone_Boundary_Combined_*` 換成裁掉這兩段的複本（`Assets/Road/Meshes/GateWallTrim_SceneMeshes.asset`，原本的網格沒改），石牆從第三支柱子 z' 29.3 開始，接到這裡圍牆的端柱（z' 29.6）。選單 Tools → 校園 → 校門廣場兩側石牆退到人行道後面（程式 `CampusFrontageBuilder.TrimGateWalls`，**會修改並儲存主場景**）；重新執行校門區產生器讓石牆又伸到路緣時，再執行一次

## 資工館門廊局部修補

左側小窗與門廊端面的原始面和覆面有深度重疊。`CsieFacadeBuilder.Front` 將陽台封口錯開 z 19／38 的舊牆面，兩側小窗的內外面增加乾淨玻璃與框條。中央舊玻璃再往內退 6 cm，與新玻璃分離。陽台混凝土唇邊改為 y 3.30～3.55、外緣 x 90.24，與米色橫帶相接，去掉互相穿插造成的斜向破圖。

`CsieFacadeBuilder.BuildGeometryOnly()` 只更新既有 CsieBuilding 與 CsieFacade_Meshes 網格資產，保留場景、Prefab 覆寫、材質與字型圖集。完整重建入口也沿用修正。`MinimapBuilder.BakeMapOnly()` 可單獨更新小地圖圖片。此次已重建上述網格與小地圖，並從正面、左前方及左側小窗近景檢查。