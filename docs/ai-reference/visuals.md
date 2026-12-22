# 樹木、光影與畫面維護

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 樹木與畫面（寫實化，2026/12/8）

- **樹木**：`Assets/Prefabs/Tree.prefab` 的內容換成程式產生的寫實樹（樹幹有根部、分枝、細枝，樹冠是一叢叢葉片卡；3 個 LOD 淡入淡出），由 `Assets/Editor/TreeBuilder.cs`（Tools → 樹木 → 重新產生樹木模型）產生：網格 `Assets/Trees/TreeMeshes.asset`、貼圖 `Assets/Trees/Textures/`（葉片圖集、樹皮、樹皮法線，全部程式畫的，不是照片）、材質 `Assets/Materials/Trees/Tree_Leaves.mat`／`Tree_Bark.mat`（重新執行會保留材質上的手動調整）、Shader `Assets/Trees/Shaders/`（`FinalProject/Foliage`、`FinalProject/Bark`，共用 `TreeCommon.hlsl`）
  - Prefab 根物件沒變，所以場景與各產生器（ShennongRoad、DistrictRoads、店家…）裡的 Tree 實例會**自動**換成新樹，不用重新執行那些產生器；樹幹底部有 CapsuleCollider（`Trunk_Collider`）
  - 每棵樹的顏色、樹冠形狀（高矮胖瘦、歪斜、凹凸）、搖動的時間差是 Shader 依樹的位置算的，所以同一個 Prefab 種出來每棵都不一樣；**移動樹就會變樣子**是正常的
  - 調整（不用重新產生）：Project 點 `Assets/Materials/Trees/Tree_Leaves.mat` → Inspector：`Tint A`／`Tint B`（樹葉顏色範圍）、`Color Variation`、`Wind Strength`／`Wind Speed`（風）、`Shape Variation`（每棵樹形狀差多少）、`Translucency`（逆光透亮）；樹幹顏色在 `Tree_Bark.mat`（兩個材質的風要設一樣，樹幹和樹葉才會一起動）
  - 改樹的大小、枝數、葉量：改 `TreeBuilder.cs` 的 `Street`（樹種設定）再執行選單
- **校園的舊樹**（校門區、寧靜湖一帶用圓柱＋球做的樹）由 Tools → 樹木 → 換掉校園的舊樹（`Assets/Editor/TreeBuilder.Campus.cs`）換成 Tree.prefab：新樹放在場景根物件 `CampusTrees`，舊樹只是把 MeshRenderer 關掉（沒有刪除，碰撞體不變）；合併過的 `_Baked_` 網格也一樣關掉，裡面不是樹的東西（綠籬等）會重新打開。**重新執行校園產生器（`CCU_Gate_Additions`、`CCU_CampusBridge_Additions`）讓舊樹又出現時，再執行一次這個選單**（會整組換掉 `CampusTrees`）
- **光影與後處理**：Tools → 畫面 → 套用寫實光影設定（`Assets/Editor/LookBuilder.cs`）：
  - URP 設定檔 `Assets/Settings/UniversalRP.asset`（桌機 Editor／Standalone）：陰影距離 120 m、2 層 cascade、柔和陰影、4× MSAA；WebGL 品質等級改用 `Assets/Settings/UniversalRP_Web.asset`（MSAA 2×、HDR 關、1 層 60 m 陰影，見 [WebGL 優化紀錄](webgl-optimization.md)）。後處理設定 `Assets/Settings/WorldVolumeProfile.asset`（掛在 URP 設定檔上當全域預設，**場景裡不用放 Volume**）：ACES 色調、曝光／對比／飽和度微調、Bloom（強度 0，等於關閉）、暗角
  - `Assets/Settings/UniversalRenderer.asset` 原本 `Post Process Data` 是空的（2D 範本留下的），所以之前後處理完全沒作用；工具會補上 URP 內建的
  - 場景：遠景薄霧（Lighting 視窗 → Environment → Fog，ExponentialSquared 0.0021）；`RiderCamera`（PlayerMotorcycle Prefab）與場景攝影機開啟 Post Processing
  - 調整：Project 點 `Assets/Settings/WorldVolumeProfile.asset` → Inspector 直接改（例如 Color Adjustments 的 Post Exposure 調亮暗）；工具會覆寫這些值，要固定下來就改 `LookBuilder.cs` 最上面的常數
- **天空**（2026/12/22）：Tools → 畫面 → 重新產生天空（`Assets/Editor/SkyBuilder.cs`）。積雲與卷雲由 `Assets/Editor/SkyCloudBake.shader` 在 GPU 離線算一次，存成圓頂貼圖 `Assets/Sky/SkyClouds.png`（2048，WebGL 覆寫為 1024），遊戲中由 `Assets/Sky/Sky.shader` 每像素取樣一次，網頁與手機負擔很小
  - 主場景只改 Lighting → Environment → Skybox Material。環境光沿用 Unity 內建預設光照資料，換天空前後數值相同；不要按 Generate Lighting，否則整體亮度會變
  - 地平線顏色 `Horizon` 要和遠景霧同色（`LookBuilder.FogColour`），遠處建築才會自然融進天空
  - 調整：Project 點 `Assets/Sky/Sky.mat` → Inspector 改顏色、`Cumulus`／`Cirrus` 雲量濃淡、`Drift` 飄動速度（重新產生會保留）。雲的多寡與排列改 `SkyBuilder.cs` 的 `Coverage`、`Seed` 再執行選單；太陽方向改變時也要重新執行
- 網頁版注意：這些都是一般的 URP 功能，WebGL 可以用（Bloom 從 2026/12/09 起強度為 0，見 [WebGL 優化紀錄](webgl-optimization.md#早期網頁版問題)）。網頁版畫質要改 `UniversalRP_Web.asset`，不要改桌機用的 `UniversalRP.asset`；手機另由 `GameSettings.ApplyMobileQuality` 在執行期降級。樹的數量：2026/12/8 Play 模式全地圖 572 棵、編輯器裡約 3 ms／幀；2026/12/20 盤點時 `Tree.prefab` 948 棵、校園植樹 699 棵
