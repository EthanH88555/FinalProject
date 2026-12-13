# 校園鋪面、標線與圍牆

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 校園大道標線

- 從校門（圓環北邊）經寧靜湖橋到校內十字路口、一直到大道盡頭的標線，依 2025/8 的 Google 街景照片重畫：雙黃中線、每向兩車道（4/6 m 白虛線）、車道與自行車道之間白實線（大門口那段例外，見下面「大門口自行車道」）；公車站（西側候車亭旁，南下外側車道 a 218～248）是公車專用道：雙白實線、車道內寫「公車專用」（照台灣標字，由遠到近讀，「用」最靠近駕駛）、站前有橫向減速標線；十字路口有斑馬線、停止線、自行車穿越道（兩排白色方塊）、箭頭；校門旁往西的支線有停止線、箭頭與雙黃線；橋頭斑馬線重畫
- 由 `Assets/Editor/CampusAvenueBuilder.cs`（Tools → 校園 → 重畫校園大道標線）產生 `Assets/Prefabs/CampusAvenueMarkings.prefab`（網格 `Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset`），場景裡一個實例 `CampusAvenueMarkings`；標線跟著橋的坡度（a 70～104 上坡、200～232 下坡，高 1 m）
- 校園區原本的標線是 `CCU_Gate_Additions`／`CCU_CampusBridge_Additions` 裡好幾層產生器做的；這個工具**只把大道上舊的白線、黃線、斑馬線、停止線、怪箭頭停用**（SetActive false，名稱列在腳本的 `OldMarkings`，沒有刪除），舊的自行車圖示也停用（`SwitchOffLegacyShelterAndBikeSymbols`）；舊的自行車方向箭頭、減速丘、校門停止線保留。之後若重新執行那些校園產生器讓舊標線又出現，再執行一次這個選單就會再停用
- 座標：大道自己的座標系，原點在圓環中心 (14.5, 189.9)，a 沿大道（往北偏東 20°）、b 橫越（+ 為東）；車道 ±7.5 m、自行車道 7.5～11.5 m；十字路口在 a 332～350
- 橋頭斑馬線（a 73.5～76.5）旁的限速 25 牌子（`Speed_Sign_Post`、`Speed_Limit_Red_Rim`、`Campus_Speed_25`）與斑馬線上的自行車圖示（a ≈ 74 的 `Cycle_Symbol_Wheel`／`Cycle_Wheel_Inset`／`Cycle_Frame`）已移除（2026/12/7；場景裡是停用，`CCUBridgeAndLakeBuilder` 不再產生）
- **大門口自行車道（2026/12/12，依 `Reference/BD1CE0B1-FCBA-48B4-A267-1E48C59D87DE_1_105_c.jpeg` 夜間實拍）**：圓環到橋頭斑馬線前停止線（a 15～71.1）兩側自行車道改成：車道與自行車道之間白色短虛線（1 m 線、0.5 m 間隔，照照片的比例，不套 4/6 m 車道虛線）、外側沿路緣紅線（材質 `Assets/Materials/LineRed.mat`，沒有時由工具從 `LineWhite` 複製建立）、「箭頭＋自行車圖示」（腳踏車側面圖平放，車頭朝行進方向、車頂朝騎士左手邊；東側北上在 a 15、44，西側南下在 a 68.6、32、21 起算，常數 `GateBikeSymbolsNorth`／`South`）、東側往校內的自行車道在柵欄後寫「自行車專用」（a 21～36.8，照台灣標字由遠到近讀，「用」最靠近騎士）。西側支線路口照舊是兩排白方塊的自行車穿越道。舊產生器留下的方向箭頭（西側 a 37、62，東側 a 63）還在。照片裡警衛室在路邊、自行車道從它旁邊經過，和遊戲裡在路中間的警衛亭不同；三角錐、桿柱沒有做
- **校內十字路口東西支線（2026/12/13，依 `Reference/` 2010 年共同教室大樓、全家、寧靜湖一帶的 Google 街景截圖）**：支線（中心 a 341、半寬 9 m、到 |b| 120；c = a − 341）改成中間每向一條 4 m 汽車道（|c| 0～4）、兩側植栽分隔島（|c| 4～5.5，從 |b| 23.5 到 110，中段斑馬線處 |b| 58.6～69.4 斷開）、外側慢車道（|c| 5.5～9）。分隔島：0.2 m 高的路緣石、尖端 2 m 黃黑相間、離尖端 0.55 m 立黃黑菱形警示牌（16 支，各有 BoxCollider）、上面是金葉灌木與開小黃花的綠籬（純色網格，沒有碰撞）。標線：路口斑馬線（|b| 16～19）、中段斑馬線（|b| 64 ± 1.5）、雙黃線（路口到 |b| 38.5、中段斑馬線前後 14 m）其餘黃色分向虛線（4/6 m）、慢車道外緣黃色路緣線（|c| 8.6～8.75）、汽車道與慢車道箭頭、慢車道自行車圖示；黃黑斜紋減速丘三處（|b| 20.9～22.1、60.2～61.4、66.6～67.8，只有外觀、高 4 cm、沒有碰撞）、減速丘前汽車道寫「慢」（6 個）。程式在 `Assets/Editor/CampusAvenueBuilder.CampusArms.cs`（`ArmIslands`、`ArmHumps`、`ArmSlowText`，常數在檔案開頭），同一個選單一起重建；新材質 `Assets/Materials/Campus/CampusHedge_IsleGreen.mat`、`CampusHedge_YellowFlower.mat`。原本支線的 4.5 m 車道虛線與白色邊線拿掉。NPC 車道與自行車的位置見 [交通](traffic.md)
- **工學院道路的分隔島（2026/12/13，依 2025/8 工學院一館與二館之間的 Google 街景截圖）**：組員的工學院模型 `Assets/EngineeringBuilding/engBuilding.fbx` 東側道路與南側彎道上，原本有 16 條只有路緣和泥土的 `圓柱體` 分隔島。每條寬 2 m、長 42 或 62 m，兩端是圓的，成對夾著中間 9 m 的道路，外側各有 2.5 m 柏油。現在改成照片的植栽帶：灰色低路緣石（0.2 m）、裡面種滿深淺不同的綠色灌木（0.5～1.1 m）、中線每隔約 8.5 m 一棵 `Tree.prefab`（共 92 棵，樹幹有碰撞）。每條植栽帶上方另有一塊看不見的 1 m 碰撞（方塊加兩端直立膠囊，形狀和分隔島相同），機車不會衝過路緣、騎進灌木（原本 0.2 m 的路緣用約 12 m/s 就能衝上去）。程式在 `Assets/Editor/CampusAvenueBuilder.EngineeringIslands.cs`，用同一個選單 Tools → 校園 → 重畫校園大道標線 重建，放在 `CampusAvenueMarkings` 的「工學院分隔島」底下。每次重建都從場景裡 `engBuilding` 的 `圓柱體` 量位置，所以組員移動模型後重新執行就會跟著走。模型原本的 33 個 `圓柱體`（路緣和泥土面）在主場景停用，沒有刪除，FBX 也沒改。新材質 `Assets/Materials/Campus/CampusHedge_FreshGreen.mat`、`CampusHedge_DarkGreen.mat`。灌木約 9.8 萬個三角形，WebGL 太重時先調大灌木間距。照片中的黃色分向虛線、路面「慢」字和路燈沒有做
- 「公車專用」「自行車專用」「慢」用 TextMeshPro，字型是另一個子集 `Assets/Fonts/NotoSansTC-Bold-Road.otf`（「公車專用慢停自行」），新增路面字要重新擷取這個子集（`pyftsubset NotoSansTC-Bold.otf --text="<全部的字>" --layout-features='*'`），工具發現圖集缺字時會重填圖集並保留原有的字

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
