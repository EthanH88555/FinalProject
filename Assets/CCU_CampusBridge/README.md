# 校內中央警衛室、橋與寧靜湖

依使用者 2026-11-27 提供的四張照片，以現有低多邊形風格新增。

## 開啟

目前整合場景：`Assets/Scenes/FirstPerson_CCU_Gate.unity`。

新增根物件：`CCU_CampusBridge_Additions`。

新內容亦保存為 `Prefabs/CCU_CampusBridge_Additions.prefab`，可供隊友放入相同座標系的場景。

## 內容

- 入口中央玻璃警衛室、校名牌、中央安全島、黃色柵欄機與升起的柵欄。
- 從既有校內道路末端連接的緩坡、雙向橋面、右側自行車道及雙側人行道。
- 三跨混凝土拱橋、橋墩、橋拱上方直立支柱、石欄杆與雙排旗幟路燈。
- 低於路面的寧靜湖、湖底、斜坡湖岸、擋土結構、低處步道與階梯。
- 湖岸植栽、橋北側可繼續延伸的校內道路。

## 比例與限制

照片用於外觀及結構參考，不是測量資料。橋長暫估 96 m、每跨 32 m；橋上道路 y=1.02，湖面 y=-7.3，高差 8.32 m。橋位會依目前道路末端與地面範圍計算。

保留既有場景物件與元件，沒有改動既有 Ground、道路、玩家、Camera、燈光、Input、套件或原始 FirstPerson 場景。新湖盆位於現有平地之後，以免原地面遮住橋下空間。

這次只建置環境，未增加行人、車流 AI 或湖水動畫。湖面使用靜態低成本材質，不採用額外反射攝影機。

## 一次性建置工具

`Editor/CCUBridgeAndLakeBuilder.cs` 僅在 Editor、非 Play 模式及校門場景開啟時建置一次；已有 `BridgeBuildReport.txt` 時不會再次執行。

建置前的場景備份位於 `Backups/Before_Campus_Bridge.unity`。檢查摘要位於 `BridgeBuildReport.txt`。

## 提交至 GitHub

目前製作位置是原本的下載副本，不是 GitHub Clone 工作目錄。整合確認後需將本資料夾與其 `.meta`，以及更新後場景和場景 `.meta`，複製到正確 Git 分支；請同時保留原有 `CCU_Gate_Additions` 內容。這個建置工具不會自動執行 Git、上傳或推送。
