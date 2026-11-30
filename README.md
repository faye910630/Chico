# Chico 點陣桌寵

以「朵莉姆桌寵」（`dream-god-desktop-pet/l2d_pet.pyw`）為底改編，角色換成 Chico：薄荷綠頭髮、開朗愛笑，她的元素是甜點，住在夢幻甜點屋，最好的朋友是小狸貓。

`preview/` 裡的 PSD（洋裝、水手服各 8 視角，小狸貓 8 視角）自動點陣化成 75×75 點陣，顯示為 **130×130 px**。畫風、服裝照原圖，只做點陣化；每個視角內部的縫隙都會補滿，轉身時不會出現破洞。

> **框架已改成 Unity + C#。** 桌寵和小遊戲是同一個 Unity 程式（`unity/ChicoGames`），PSD 點陣化也是 C#。
> 舊的 Python 版 `chico_pet.pyw` 暫時保留，確認 Unity 版沒問題後可以刪掉。

## 啟動

雙擊 `啟動桌寵.bat`：有建置好的 `unity\Build\Chico.exe` 就開 Unity 版，沒有就開 Python 版。

## Unity 版（桌寵＋小遊戲同一個 exe）

專案在 `unity/ChicoGames`（Unity 6000.5.7f1）。直接執行 `Chico.exe` 是桌寵；加上 `-game bubble|stars` 是小遊戲視窗（桌寵開小遊戲時就是這樣呼叫自己）。

```powershell
.\build_chico_exe.bat
```

會依序「匯入 PSD 素材」再「建置」，輸出 `unity\Build\Chico.exe`。也可以在 Unity 編輯器選單 **Chico → 匯入 PSD 素材**、**Chico → Build Windows**。

- **素材流程（C#）**：`Assets/Editor/Import/` 直接讀 `preview/*_psd/*.psd`（沒有 PSD 時改讀 `assets/layers/` 的圖層 PNG），去白邊、點陣化、調色盤、補洞、眼睛位移／閉眼，輸出到 `Assets/Resources/Pixel/`。縮放、合成、調色盤都照 Pillow 的整數算法寫，輸出跟 Python 版逐像素相同。
- **桌寵（C#）**：`Assets/Scripts/Pet/`
  - `PetApp.cs`：蓋住主螢幕工作區的透明置頂視窗；游標在 Chico 身上才接收點擊，其他地方點得穿；右鍵原生選單；說話泡泡；開小遊戲
  - `PetBrain.cs`：物理與動作（Python 的 Pet）
  - `ChicoRig.cs`：視角組裝、走路換腳、眼睛、最近鄰旋轉縮放（Python 的 Rig）
- **小遊戲**：泡泡射擊（`BubbleShooter.cs`）、接點心（`StarCatch.cs`）
- 在 Unity 編輯器按 Play 是桌寵（在 Game 視窗裡跑，不改編輯器視窗）；要測小遊戲，把場景裡 Boot 的 `Editor Game` 填 `bubble` 或 `stars`

啟動參數：`-game bubble|stars`、`-outfit N`、`-result 成績.json`、`--do 動作`（桌寵啟動後直接做某個動作，例如 `--do frontflip`）；測試用 `-autoplay`（自動射泡泡）、`-shot 截圖.png -shotdelay 秒`。

### 移植進度

Python 版的功能都已經改成 C#：

- 素材：PSD 拆圖層、點陣化、調色盤、補洞、眼睛、小狸貓、零食點陣圖（輸出跟 Python 版逐像素相同）
- 桌面：透明置頂視窗、站在工作列上、點穿；多螢幕（被拖到別的螢幕時視窗跟著搬過去）
- 動作：走路、彈跳、轉圈、前空翻、側翻、倒吊、跌倒、跟著滑鼠走、拖曳甩動、爬視窗／跳下來
- 照顧：飽食／清潔／心情／體力（`state.json`）、餵食、洗澡、睡覺（小狸貓床＋被子）、叫醒、許願
- 零食（邊走邊扔、點一下收掉、`snacks.json`）、小狸貓（抱抱、拋高高、用滑鼠抓起來丟）
- 跳舞＋程式合成的「草莓糖霜波卡」、聲音開關
- 夢幻甜點屋（雙擊她）、跟她說話（可以打中文）、右鍵選單、換裝、開機自動啟動、小遊戲

`Assets/Scripts/Pet/` 的檔案：`PetApp.cs`（視窗、滑鼠、選單）、`PetUi.cs`（甜點屋與說話面板）、`PetBrain*.cs`（物理與動作）、`ChicoRig.cs`（視角組裝）、`World.cs`（零食、玩具）、`Care.cs`、`Music.cs`、`Art.cs`／`Draw.cs`（程式畫的床、甜點屋）、`Talk.cs`（對話規則）。

水手服的「右側」PSD 臉朝左（跟「左側」同方向），匯入時改用「左側」鏡像，往右走才不會像倒退（`ChicoImporter.MirrorFrom`）。

存檔與錯誤記錄在 `%APPDATA%\ChicoPet\`（Python 版和 Unity 版共用）。

## Python 版（舊版，移植完成後移除）

```powershell
pythonw chico_pet.pyw
```

需要 `pip install numpy pillow scipy`；第一次執行會用 `psd-tools` 把 PSD 拆成 `assets/layers/` 的 PNG。PSD 改過後執行 `python chico_pet.pyw --export` 重新拆圖層。測試：`python chico_pet.pyw --demo out.gif` 不開視窗輸出示範動畫；`--do 動作` 啟動後直接做某個動作。Python 版開小遊戲時會呼叫 `unity\Build\Chico.exe -game …`。

## 功能

- **桌面上的 Chico**：走路、彈跳、轉圈、前空翻、側翻、倒吊、爬視窗、跌倒、跟著滑鼠走、拖曳甩動
- **視線**：眼睛（只有虹膜）跟著滑鼠上下左右看、會眨眼、睡覺閉眼；滑鼠很遠時整個人轉向斜側
- **不抖動**：不做分區塊的像素變形（呼吸、頭擺、頭髮物理），整個人一起動，不會破圖
- **扔零食**：邊走邊往身後扔棒棒糖、餅乾、蛋糕、甜甜圈；點一下收掉，10 分鐘後消失
- **小狸貓**：抱抱（兩隻袖子圈住、瞇眼左右搖、冒愛心）、拋高高（拋三次接住，最後丟到旁邊，會邊飛邊轉）、用滑鼠抓起來甩
- **照顧**：飽食／清潔／心情／體力；餵食（隨機：糖果、餅乾、蛋糕、馬卡龍，一口一口吃掉）、泡泡澡、睡覺（湖水綠的小狸貓床）
- **對話**：開朗、三句不離甜點
- **跳舞**：配原創舞曲「草莓糖霜波卡」（132 BPM，程式合成）
- **換裝**：洋裝／水手服
- **夢幻甜點屋**（雙擊她）：藍綠天空、檸檬黃雲與糖粒；檸檬起司小屋（藍綠糖霜屋頂、檸檬頂飾、藍黃拐杖糖煙囪、發光圓窗、藍綠門、藍黃馬卡龍台階）、棒棒糖樹、軟糖；狀態條、按鈕、RPG 對話（洋裝正面的點陣半身立繪）。按鈕、輸入框、對話框、說話泡泡全部是 Cubic 11 點陣字（原生 11px × 2）＋點陣框；視窗／捷徑圖示是小狸貓
- **小遊戲**：
  - 泡泡射擊：藍綠＋檸檬黃甜點世界裡射泡泡（馬卡龍發射台）；虛線顯示牆面反彈彈道，← →／A D 可調路徑，三顆同色破掉、懸空的會掉下來，天花板每幾發往下壓一排，清空過關
  - 接點心：藍綠檸檬天空，接棒棒糖、糖果、餅乾、蛋糕、甜甜圈、馬卡龍（無生命、無星星，漏接不算輸，Esc 離開）
- 開機自動啟動、聲音開關

## 檔案

```
unity/ChicoGames/    Unity 專案（桌寵＋小遊戲）
  Assets/Editor/Import/   PSD 讀取與點陣化（C#）
  Assets/Scripts/Pet/     桌寵（C#）
  Assets/Scripts/         小遊戲（BubbleShooter.cs、StarCatch.cs…）
  Assets/Resources/Pixel/ 點陣素材（由匯入產生）
unity/Build/         建置好的 Chico.exe
preview/             原始 PSD
assets/layers/       從 PSD 拆出的圖層（PSD 不在時的備援）
chico_pet.pyw        舊版 Python 桌寵（改編自 l2d_pet.pyw）
sprites.py           舊版 Python 點陣化
fonts/               點陣字型 Cubic 11（OFL）
```
