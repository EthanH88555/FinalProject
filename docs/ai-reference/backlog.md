# 待辦與已知缺口

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 待辦

- 車流／行人擴充：校園內、窄巷的車流，換車道
- 周邊道路旁的建築（目前留草地）、其他新路口的紅綠燈（裕農路、升學路接大學路的路口已完成）
- 路邊店家：東側校門十字路口→大學路（缺照片）、神農一街東段北側富成屋拉麵一帶（缺照片）、神農一街原點以西與其他支線兩側、建築後方的背景建築；裕農路以西的店面（2026/12/12 已依 Google 空拍圖改好店名、位置與屋頂；仍缺街景照片，立面、招牌配色與地圖沒標的兩間之後再照照片改）
- 其他路口的行人號誌（C 與大學路的神農、裕農、升學路口已完成）、倒數計時器
- [手機觸控](systems.md#手機瀏覽器與觸控) 已接入。待 iPhone Safari、Android Chrome 真機和 GitHub Pages 上線後驗收，量測連續 20 分鐘的記憶體與幀率。
- WebGL 效能優化盤點與 2026/12/20 結果見 [webgl-optimization.md](webgl-optimization.md)。
- 闖關全程自動測試（`full-keyboard`，2026/12/20）：合併 WebGL 優化與社科院／文學院後通過 406 項、0 失敗（取餐到奶蛙結局）。修正兩個測試腳本既有問題（遊戲本身沒問題）：① 呼叫不存在的 `DeliveryHUD.Update`，改為 `LateUpdate`；② 資工館停車後步行到正門的測試每段固定最多 240 步（36 m），`571a805` 改的路線有一段 36.9 m，測試走不完而誤報「被擋住」，改成依每段距離計算步數；卡住時也會列出撞到的碰撞體。長路段仍以測試定位加速，手動全程騎乘與 WebGL 成品尚待驗證。
- 網頁版（2026/12/13 WebGL 建置實測，headless Edge／Apple M3 Pro，兩種模式都能玩、60 FPS；2026/12/18 重新建置複測）：① 已修：瀏覽器拒絕滑鼠鎖定（例如按 Esc 後 1 秒內又點畫面）時，`requestPointerLock()` 的 Promise 沒處理，會跳出「An error occurred running the Unity content」對話框；現在 `Assets/Plugins/WebGL/PointerLockGuard.jslib`（由 `CursorLock` 在啟動時安裝）吃掉拒絕，游標維持放開，下次點畫面再鎖。② 不是錯誤：Bloom 從 2026/12/09 起強度就是 0（`LookBuilder.BloomIntensity`，避免頭燈把路面洗白），Editor 與建置版都沒有 Bloom；12/13 記成被 shader stripping 剝掉是誤判。之後若要開 Bloom，需確認建置版有包含 Bloom 變體（URP 的 Strip Unused Post Processing Variants 可能不會計入掛在 URP 設定檔上的 Profile）。③ 12/18 未重現：從首頁按開始到主場景出現約 1.7 秒、最長停頓 0.37 秒（GPU）；改用軟體繪圖（SwiftShader）最長停頓 2.5 秒。12/13 記錄的停在 100% 約 8～14 秒，需在較慢的電腦或 GitHub Pages 上實測再確認。④ 已改：壓縮改 Gzip 並開 Decompression Fallback，伺服器沒設定壓縮標頭（例如 GitHub Pages）也能載入；代價是瀏覽器要自己解壓，本機測試開頁到可用從 0.7 秒變 2.0 秒。
