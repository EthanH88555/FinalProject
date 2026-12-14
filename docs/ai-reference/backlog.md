# 待辦與已知缺口

> 來源：原 AGENTS.md，2026/12/10 整理。保留詳細規格、工具用法與歷史背景；依任務需要查閱。
> 工作與授權規則統一見 [AGENTS.md](../../AGENTS.md)。文中的「目前」、待辦與測試結果是截至紀錄日期的狀態，修改前需核對現有程式、Prefab 與場景；歷史敘述不代表新的操作授權。

## 待辦

- 車流／行人擴充：校園內、窄巷的車流，換車道
- 周邊道路旁的建築（目前留草地）、其他新路口的紅綠燈（裕農路、升學路接大學路的路口已完成）
- 路邊店家：東側校門十字路口→大學路（缺照片）、神農一街東段北側富成屋拉麵一帶（缺照片）、神農一街原點以西與其他支線兩側、建築後方的背景建築；裕農路以西的店面（2026/12/12 已依 Google 空拍圖改好店名、位置與屋頂；仍缺街景照片，立面、招牌配色與地圖沒標的兩間之後再照照片改）
- 下車步行取餐與上下車交接（目前送餐已是純騎乘的三關流程，見 [關卡與寶物](gameplay.md)）
- 其他路口的行人號誌（C 與大學路的神農、裕農、升學路口已完成）、倒數計時器
- 網頁版引擎聲修正（`EngineAudio` 用 `OnAudioFilterRead`，WebGL 不支援）、觸控操作
- 網頁版（2026/12/13 WebGL 建置實測，headless Edge／Apple M3 Pro，兩種模式都能玩、60 FPS）待修：① 瀏覽器拒絕滑鼠鎖定時（例如按 Esc 後 1 秒內又點畫面），Unity 的 `requestPointerLock()` Promise 沒處理，會跳出「An error occurred running the Unity content」對話框；② 建置版沒有 Bloom：URP 的 Strip Unused Post Processing Variants 把 Bloom 全部剝掉（`WorldVolumeProfile` 掛在 URP 設定檔上，沒被算進去；色調、暗角正常），Editor 裡看得到、建置版看不到；③ 載入主場景時畫面停在 100% 約 8～14 秒不會動；④ 目前是 Brotli 壓縮且沒開 Decompression Fallback，上傳 itch.io 前要確認
