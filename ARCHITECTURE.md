# 派對大象 Party Elephant — 系統架構

**繁體中文** · [English](ARCHITECTURE.en.md)

這份文件寫給想讀懂、執行或修改程式碼的開發者，說明派對大象是怎麼組起來的；給玩家和主持人看的說明在
[README](README.md)。模組之間必須遵守的介面約定（公開 API、檔案歸屬、命名慣例）寫在**工程合約**
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)；訊息格式見 [docs/PROTOCOL.md](docs/PROTOCOL.md)，Windows 網路細節見
[docs/NETWORK.md](docs/NETWORK.md)，功能設計（遊戲行為以它為準）見 [docs/PLAN.md](docs/PLAN.md)。以上文件目前只有英文版。

目錄：[1. 整體概念](#1-整體概念) · [2. 程序與部署](#2-程序與部署) · [3. 手機加入的過程](#3-手機加入的過程) ·
[4. 遊戲流程](#4-遊戲流程狀態機) · [5. 小遊戲管線](#5-小遊戲管線) · [6. 交換禮物](#6-交換禮物的回合流程) ·
[7. 禮物照片](#7-禮物照片管線) · [8. 模組](#8-模組與歸屬) · [9. 資料儲存](#9-資料儲存與檔案配置) ·
[10. 網路模組](#10-網路模組) · [11. 安全與隱私](#11-安全與隱私) · [12. 測試與開發工具](#12-測試與開發工具)

## 1. 整體概念

- **只有一個權威。** 筆電上的 `PartyElephant.Server`（ASP.NET Core、.NET 10）掌管整場遊戲：場次狀態、規則、計分、
  每秒 60 步的小遊戲模擬、機器人、存檔、禮物照片，以及所有手機連線。勝負只由它決定。
- **電視只負責顯示。** Godot 4.7.2 .NET 遊戲（`game/`）把伺服器當成子程序啟動，透過本機 WebSocket 接收伺服器送來的畫面
  資料並畫出來，再把主持人的操作送回去。它從不自己算結果。
- **手機就是瀏覽器。** 手把頁面（`web/play`，原生 ES 模組，不需要建置）放在一個小小的 Azure 應用程式上，以 HTTPS
  提供，因為動作感測器和相機只開放給受信任的 HTTPS 網頁使用。遊戲資料則走筆電 Wi-Fi 熱點上的 WebRTC 資料通道，
  從手機**直接**送到筆電；Azure 只負責牽線，直連打不通時才幫忙轉送。
- **規則是純 C#。** `PartyElephant.Core` 不依賴任何遊戲引擎或網頁框架，所以整場遊戲（36 個機器人、四款小遊戲、交換禮物）
  都能在 xUnit 測試裡無畫面地跑完。

## 2. 程序與部署

```mermaid
flowchart LR
    subgraph Laptop["主持人筆電（Windows 11）"]
        direction TB
        Godot["Godot 遊戲<br/>PartyElephant.exe<br/>（電視畫面＋主持人操作）"]
        Server["PartyElephant.Server<br/>權威遊戲伺服器，60 Hz 迴圈"]
        Portal["登入頁面導向（captive portal）<br/>0.0.0.0:80，只回應熱點"]
        Net["PartyElephant.Net<br/>熱點、上游網路、一次性設定"]
        Model["IS-Net 模型<br/>ONNX Runtime，DirectML／CPU"]
        Data[("%LOCALAPPDATA%/PartyElephant<br/>設定、存檔、歷史紀錄、照片")]
        Godot -- "子程序（Job Object）<br/>ws://127.0.0.1:47800/display" --> Server
        Server --- Portal
        Server --- Net
        Server --- Model
        Server --- Data
    end
    TV["電視<br/>（HDMI，全螢幕）"]
    Godot ==> TV
    Hotspot(("Windows 行動熱點<br/>192.168.137.0/24<br/>ICS＋hosts.ics"))
    Net -. 控制 .-> Hotspot
    Phones["手機（最多 36 支）<br/>瀏覽器或登入彈出視窗"]
    Phones -- "Wi-Fi" --> Hotspot
    Hotspot -- "連線偵測（HTTP）" --> Portal
    Phones == "WebRTC 資料通道<br/>UDP 47810-47909（直連）" ==> Server
    subgraph Azure["Azure App Service /PartyElephant"]
        Cloud["PartyElephant.Cloud<br/>頁面＋信令＋轉送<br/>（無狀態，只存在記憶體）"]
    end
    Upstream["網路來源<br/>A：筆電的 Wi-Fi／有線網路<br/>B：某位玩家的手機（熱點／USB）"]
    Hotspot -- "ICS 分享" --> Upstream
    Provider["提供網路的手機（B）<br/>用行動數據上網，筆電是<br/>它熱點／網路共用的用戶端"]
    Provider -. "WebRTC 直連，走它自己的<br/>熱點／USB 連線（轉送備援）" .-> Server
    Provider --- Upstream
    Upstream --- Internet((網際網路))
    Internet --- Cloud
    Phones -- "HTTPS 頁面、wss /api/play<br/>（信令、備援轉送）" --> Cloud
    Server -- "wss /api/host?room=房間代碼" --> Cloud
```

| 程序 | 程式碼 | 角色 |
|---|---|---|
| Godot 遊戲 | `game/`（C#，`PartyElephant.Game`） | 電視畫面、主持人選單（滑鼠／鍵盤）、音效音樂（失焦時暫停音樂）、PrtSc／複製畫面（只拍遊戲本身，不含選單和訊息）、視窗失焦暫停、各尺寸精確的視窗圖示；負責啟動和關閉伺服器 |
| 伺服器 | `src/PartyElephant.Server`（＋`Core`、`Net`） | 遊戲本體；顯示端連線在 `127.0.0.1:47800`；登入頁面導向在 `:80`（只回應熱點網段）；WebRTC 走 UDP 47810–47909 |
| Azure 應用程式 | `src/PartyElephant.Cloud` | 在 `https://test-officialwebsite.azurewebsites.net/PartyElephant/` 提供 `web/play`、WebRTC 信令、轉送；什麼都不儲存 |
| 手機頁面 | `web/play` | 加入、挑選角色、四種操作介面、交換禮物、相機上傳；`js/net/connection.js` 把連線細節包起來 |

**啟動與關閉。** 遊戲會依序尋找伺服器（`--server=`／`PE_SERVER_EXE`，否則用 `<遊戲資料夾>\server\`，在原始碼目錄裡則用
`dotnet run`），把它放進設了 `KILL_ON_JOB_CLOSE` 的 Windows Job Object 裡啟動（遊戲結束或當掉時伺服器也會一起結束）；
如果 `/health` 已經有回應，就直接接上現有的伺服器。結束時遊戲先關掉自己的連線，對伺服器的主控台送出 Ctrl+C（ASP.NET Core
會正常關機，網路模組也會把使用者原本的熱點設定還原），最多等 12 秒，還沒結束才強制終止。

**一台電腦只跑一個遊戲、一個伺服器。** 兩份同時執行會搶熱點、80 埠和顯示端連接埠。遊戲在 `Global\` 命名空間持有一個具名
mutex（`SingleInstance`），所以連其他 Windows 工作階段（例如遠端桌面登入）也算在內：在同一個工作階段再次啟動時，會把正在執行的
遊戲視窗帶到最前面後結束；在其他工作階段則提示遊戲已在執行中。正式（非 `--dev`）的伺服器持有 `Global\PartyElephant.Server`，
第二個伺服器會以結束代碼 4 退出，遊戲會說明原因。開發／測試用的伺服器（`--dev`）不受限制：它們用自己的資料夾和連接埠，也不碰熱點。

**為什麼需要 Azure？** 筆電自己提供的網頁無法拿到受信任憑證的 HTTPS，而手機瀏覽器只讓安全來源使用動作感測器和相機；
反過來，HTTPS 網頁又不能對區域網路位址開一般的 `ws://` 連線。所以頁面放在 Azure，再用 HTTPS 網頁可以使用的 WebRTC
連回筆電，Azure 轉送當備援。也因此**遊戲進行中筆電必須連得上網路**（見第 10 節）。

## 3. 手機加入的過程

```mermaid
sequenceDiagram
    autonumber
    participant P as 手機（系統＋瀏覽器）
    participant H as 熱點／ICS DNS<br/>（hosts.ics）
    participant C as 登入頁面導向 :80<br/>（筆電）
    participant A as Azure 應用程式<br/>/PartyElephant
    participant S as 筆電伺服器<br/>（GameHost）
    Note over S,A: 伺服器啟動時開啟 wss /api/host?room=房間代碼<br/>（帶 X-PE-Room-Secret 標頭），Azure 回覆 ready
    P->>H: 連上 Wi-Fi「PartyElephant」（WPA2）
    P->>H: DNS 查詢 captive.apple.com／connectivitycheck.gstatic.com／…
    H-->>P: 192.168.137.1（hosts.ics 把偵測網址指向筆電）
    P->>C: GET 連線偵測網址
    C-->>P: 302 轉址到 https://…/PartyElephant/?room=房間代碼
    Note over P: 系統跳出登入視窗，直接打開遊戲頁面<br/>（或玩家自己輸入網址和房間代碼）
    P->>A: 下載頁面（HTTPS，經由 ICS 上網）
    P->>A: wss /api/play?room=房間代碼
    A-->>P: ready（peer 編號、STUN 清單）
    A->>S: open（peer、IP、瀏覽器資訊）
    par 轉送路徑（立刻建立）
        P->>A: link on＋msg（hello：playerKey、名字、角色、語言、client）
        A->>S: msg（peer、hello）
        S-->>A: msg welcome＋state
        A-->>P: welcome＋state
    and 直連路徑（優先使用）
        P->>A: 信令 offer（兩條資料通道：msg 可靠、in 不重送）
        A->>S: 信令 offer
        S-->>A: 信令 answer＋ICE 候選（熱點優先，其次上游連線，再其他）
        A-->>P: 信令 answer＋候選
        P->>S: 透過熱點建立 DTLS／SCTP 資料通道（UDP 47810-47909）
        P->>S: 在資料通道上送 hello
        S-->>P: 對轉送路徑送 bye（replaced），在直連路徑送 welcome＋state
        P->>A: link off（Azure 連線保留，之後還能交換信令）
    end
    S->>C: 來自 192.168.137.0/24 的直連 → MarkJoined（手機 IP）
    P->>C: 下一次連線偵測
    C-->>P: 回覆正確的「已連網」內容（204／Success）<br/>登入視窗顯示「完成」，不再提示沒有網路
```

- **身分。** 手機會自己產生一把私密的 128 位元 `playerKey`（base64url），和名字、角色、語言、音量與震動設定一起存在
  `localStorage`。每次 `hello` 都會帶著它，所以手機重新連線、在轉送與直連之間切換，甚至下次聚會再來，伺服器都認得。
  這把鑰匙不會出現在任何畫面資料、歷史紀錄或其他手機上。公開的身分只有每場遊戲的小編號 `playerId`，以及決定顏色、
  標記和分割畫面格子的固定座位 `slot`（0–35）。
- **登入彈出視窗。** 連線偵測跳出的登入視窗是功能受限的小瀏覽器，有自己獨立的儲存空間；在 iPhone 上可能無法要求動作感測
  權限或使用相機。頁面會偵測到這種情況（`client: "portal"`），提供「開啟手把」步驟把玩家帶到真正的瀏覽器，並把鑰匙放在
  網址的片段（`#k=…`，瀏覽器不會把它送到伺服器）。如果瀏覽器那邊沒有鑰匙，就用「這是我」（`claim`）依名字和角色比對。
- **切換路徑。** `connection.js` 在每條新路徑上都會先送 `hello`；伺服器讓最新的路徑接手這位玩家，並忽略舊路徑之後的斷線，
  所以從轉送換成直連時遊戲不會暫停。沒有 `RTCPeerConnection` 的環境（某些登入視窗）會一直走轉送。直連每 3 秒互相確認一次，
  8 秒沒回應就退回轉送。直連會**一直**重試（3、6、12、24 秒，之後每 30 秒），網路一有變化（`online`、Android 的 Network
  Information `change`，或新的 Azure 連線）就立刻再試；沒有「不在遊戲 Wi-Fi 上就只走轉送」這種規則，提供網路的手機正是靠這一點（第 10 節）。
- **筆電的候選位址**（`CandidatePolicy`，`Transport/LocalInterfaces.cs`）：每一張啟用中的網卡都提供 host 候選，順序是遊戲熱點
  （`192.168.137.0/24`）、上游連線（有預設閘道的網卡，或提供網路的手機那個網路）、其他，再加上 STUN 候選。迴路、link-local、
  `198.18.0.0/15` 和通道／虛擬網卡（Hyper-V、WSL、Docker、VPN…）會被排除；判斷依據是網卡名稱和類型而不是網段，因為 iPhone
  熱點的網段和 Hyper-V 重疊。SIPSorcery 會在整個程序裡快取本機位址，伺服器在每次位址變更時清掉這份快取，所以加入手機熱點後
  才拿到的位址也會被提供。
- **名字長度。** 名字必須放得進 8.0 個單位的寬度（`NameRules.Width`：中文／全形／表情符號 2.5，窄字母 0.5–0.7，大部分字母 0.95，
  大寫 1.15，`m w M W` 1.4），也就是 3 個中文字或大約 8 個英文字母（「Samantha」可以，「Alexander」不行）。太寬的名字會以
  `nameTooLong` 拒絕；`welcome` 會把寬度表一起送給手機，讓手機在輸入時顯示還剩多少空間。電視和手機上的名字也會自動縮小以放進框裡。
- **轉送的代價。** 走轉送時，手機的操作每秒最多送 30 次，而且要繞一趟網際網路（在這台筆電上量到約 150 毫秒，直連約 15 毫秒）。

## 4. 遊戲流程（狀態機）

所有階段都在 `Session`（`src/PartyElephant.Core/Session/*.cs`）裡，只會在固定每秒 60 次的 `Tick()` 中前進。

```mermaid
stateDiagram-v2
    direction LR
    state "大廳" as Lobby
    state "練習" as Practice
    state "倒數" as Countdown
    state "遊戲中" as Playing
    state "回合結果" as RoundResults
    state "頒獎台" as Podium
    state "交換禮物" as WhiteElephant
    state "遊戲結束" as Finished
    [*] --> Lobby
    Lobby --> Practice: 開始（至少 1 位玩家）<br/>小遊戲順序洗牌
    Practice --> Countdown: 全員準備<br/>或主持人直接開始
    Countdown --> Playing: 3 秒
    Playing --> RoundResults: 模擬結束<br/>（得分＝贏過的人數）
    RoundResults --> Practice: 下一回合<br/>（4 秒勝利時刻＋10 秒排名，或主持人按繼續）
    RoundResults --> Podium: 最後一回合<br/>或時間限制到了
    Practice --> Podium: 時間到，中止模式
    Countdown --> Podium: 時間到，中止模式
    Playing --> Podium: 時間到，中止模式<br/>（這回合不計分）
    Podium --> WhiteElephant: 主持人按繼續<br/>交換禮物開啟且至少 2 位真人
    Podium --> Finished: 主持人按繼續<br/>其他情況
    WhiteElephant --> Finished: 每位參加者都拿到禮物
    Finished --> Lobby: 新遊戲（保留玩家）
    Finished --> [*]
    note right of Practice
        每一回合先建立不計分的練習沙盒，
        正式的模擬在倒數時重新開始。
        展示模式（全部都是機器人）跳過練習，
        頒獎台 8 秒後自動開新的一局。
    end note
```

程式裡對應的階段名稱是 `lobby`、`practice`、`countdown`、`playing`、`roundResults`、`podium`、`whiteElephant`、`finished`。

**暫停和階段互相獨立。** `Session.PauseReasons()` 每一步都會重新計算暫停原因：主持人手動暫停、遊戲視窗失去焦點
（`hostUnfocused`，例如 Alt-Tab），以及正在參加這個小遊戲（或在頒獎台、交換禮物階段）的玩家手機斷線
（`phoneDisconnected`）或離開頁面（`phoneHidden`，來自手機送的 `vis`）。只要還有任何原因，整場遊戲就凍結；最後一個原因
解除後，如果小遊戲正在正式進行，先跑 **3 秒的繼續倒數**才恢復；在練習、開場倒數、回合結果、頒獎台和交換禮物階段則立即繼續。主持人按「繼續遊戲」會先放過還沒回來的手機，直到它下次斷線。只有暫停時才能踢人；
玩家自己退出不會讓遊戲暫停。遊戲視窗失去焦點時，電視也會暫停音樂、讓音效靜音（`AudioService`），回到前景時恢復。

```mermaid
stateDiagram-v2
    direction LR
    state "進行中" as Running
    state "暫停" as Paused
    state "準備繼續" as Resuming
    Running --> Paused: 手動暫停／視窗失焦／<br/>參賽手機斷線或離開頁面
    Paused --> Resuming: 小遊戲正式進行中，沒有暫停原因了<br/>（或主持人按繼續）
    Paused --> Running: 其他階段：立即繼續
    Resuming --> Running: 倒數 3 秒
    Resuming --> Paused: 又出現新的原因
```

**其他值得知道的規則**（都在 Core 裡，也都有測試）：
- 每回合的得分＝名次嚴格比你差的參加人數（同名次的人得分相同）。排名依序比總分 ▸ 各回合得分平方和 ▸ 較早加入（`Scoring`）。
- 小遊戲順序：把選到的小遊戲一輪一輪洗牌，不會連續兩回合玩同一款；順序會寫進存檔（`MinigameOrder`）。遊戲中修改設定遵守
  PLAN §3 的規則（回合數不能少於進行中的回合等）。
- 中途加入的玩家等下一個小遊戲才上場。機器人在大廳時會即時補滿 `totalPlayers`，開始後就留到最後，而且不參加交換禮物。
- 在小遊戲中途讀檔或從自動存檔還原時，那一回合會從練習重新開始（模擬本身的狀態不存檔）。

## 5. 小遊戲管線

每款小遊戲都由同一份合約串起三個部分：Core 裡的確定性模擬（`IMinigame`）、Godot 的畫面（`IMinigameView`），以及手機上的
操作介面（四種操作方式之一）。

```mermaid
flowchart LR
    subgraph Phone["手機（web/play）"]
        Ctl["操作介面<br/>搖桿 · 搖桿＋衝刺 · 傾斜（傾斜／搖桿）· 甩鍋<br/>sensors.js：校正後的傾斜、甩動偵測"]
        Fb["提示＋震動<br/>（iPhone 改用螢幕閃光）"]
    end
    subgraph Srv["筆電伺服器（game-loop 執行緒，60 Hz）"]
        Inp["每位玩家最新的 PlayerInput<br/>（較舊的 seq 會被忽略）"]
        Bots["BotInput（編號、亂數、強度）"]
        Sim["IMinigame.Tick（輸入）<br/>確定性、固定亂數種子"]
        Snap["Snapshot() → 畫面資料<br/>精簡的玩家陣列＋事件"]
        PF["PhoneFeedback（編號）<br/>狀態、進度、生命、提示、震動、<br/>level＋detail（滋滋骰子牛：每一面的熟度）"]
    end
    subgraph TV["Godot 遊戲"]
        GC["GameClient<br/>FrameReceived（每格只取最新）"]
        MH["MinigameHost<br/>每次模擬一個畫面實例"]
        View["小遊戲畫面<br/>MgClock 內插，<br/>每個事件只播一次"]
    end
    Ctl -- "in（sx, sy, b, tx, ty, f, seq）<br/>每秒 ≤ 60 次，不重送通道" --> Inp
    Inp --> Sim
    Bots --> Sim
    Sim --> Snap
    Sim --> PF
    PF -- "fb 有變化才送，每秒 ≤ 20 次；<br/>震動是一次性事件，間隔 ≥ 66 毫秒" --> Fb
    Snap -- "畫面資料約 60 Hz<br/>ws://127.0.0.1:47800/display" --> GC
    GC --> MH --> View
```

- **模擬**（`src/PartyElephant.Core/Minigames`）：`Start(players, seed, practice)`、固定每 1/60 秒一次的 `Tick(inputs)`、
  `IsFinished`、`Results`（含同名次的名次表）、`Snapshot()`、`PhoneFeedback(id)`、`BotInput(id, rng, skill)`，以及處理退出
  玩家的 `Eliminate(id)`。共用的部分在 `Common/SimBase.cs`（固定種子亂數、同一刻淘汰算同名次、事件紀錄、空間雜湊）。
  練習模式永遠不會結束，掉下去的玩家會重生。
- **伺服器迴圈**（`GameHost.RunLoop`）：專用的 `game-loop` 執行緒先處理排隊的動作（手機和主持人的訊息都會丟進這個佇列，
  所以 `Session` 只在單一執行緒上執行），再依時間補跑固定步數（每次醒來最多 6 步，卡住後不會越追越慢），然後發布：
  給顯示端的場次資料（合併成每 50 毫秒最多一次）、給手機的狀態（每秒 ≤ 10 次）、自動存檔（每秒最多一次，換階段時一定存，
  在背景執行緒寫入）、畫面資料（間隔 ≥ 15 毫秒）和手機提示。一回合結束時，最後一格畫面（含 `end` 和最後的淘汰事件）
  會在回合結果之前送出。
- **繪製**（`game/src/Spine/MinigameHost.cs`、`game/src/Minigames/**`）：只有小遊戲編號和練習旗標都相符的畫面資料才會交給
  畫面實例。`MgClock` 把模擬的步數對應到本機時間，大約落後最新一格一個間隔來畫，在最新的兩格之間內插（瞬間移動則直接跳過去）。
  畫面事件只會被處理一次（`FrameEventTracker`），用來觸發粒子、音效和角色反應。滋滋骰子牛的分割畫面是每位玩家一個
  `SubViewport`（1×1 到 6×6），全部共用同一個 `World3D`。

| 編號 | 名稱 | 畫面 | 操作方式 | 名次 |
|---|---|---|---|---|
| `sizzle` | 滋滋骰子牛 Sizzle Cube | 分割畫面，每人一格第一人稱視角 | `PanFlick`（動作感測；可改用往上滑） | 依完成先後（回合一直進行到每個人都煎好六面，上限 180 秒）；時間到還沒完成的，比煎好的面數，再比鍋上那一面的熟度 |
| `glide` | 滑翔學園 Glide Academy | 共用隧道 | `Tilt`：每支手機自選傾斜或搖桿（見下方） | 比存活時間；同一刻被淘汰算同名次 |
| `trapdoor` | 陷阱轉轉樂 Trapdoor Twirl | 共用場地，有鉸鏈的雙開陷阱門 | `StickDash`（搖桿＋單純的**推**，冷卻 2 秒） | 看在第幾回掉下去（同一回同名次）；撐過第 6 回的人並列第一 |
| `bumper` | 碰碰大亂鬥 Bumper Bash | 共用、會縮小的冰場（110 秒時消失） | `StickDash`（搖桿＋**蓄力衝刺**：按住 A、放開） | 依淘汰順序倒過來排 |

滑翔學園的操作方式由每支手機自己選（`prefs.glideCtl`，在玩法說明裡選，練習時也能用切換鈕改）：**傾斜**（傾斜手機轉向）或**搖桿**（螢幕搖桿；沒有或不允許動作感測時會自動改用）。兩種都在手機上換算成同樣的 `tx`/`ty` 輸入，所以伺服器和模擬完全不需要知道玩家用的是哪一種。

在開發用筆電（Radeon 8060S，全部機器人）上量測：四款小遊戲在 4、12、36 人時都能以垂直同步維持 60 fps；36 人時最大的一格
畫面資料是 2.4–6.6 KB。

畫面資料裡近期新增的模擬功能（細節見 [PROTOCOL](docs/PROTOCOL.md)「Minigame frames」）：
- **滋滋骰子牛**：骰子牛是剛體物理（`SizzlePhysics`：有深度的平底鍋、油的低摩擦、彈跳、旋轉），畫面資料帶骰子牛的姿態 `q`／`p`、
  鍋子的姿態 `pa`（都是 ×1000 的整數）、油的翻動 `oi` 和鍋子尺寸 `geo`，以及 `hit`／`land` 撞擊事件。`fp`／`ft`（完成名次和時間；
  電視每一格會顯示 DONE 和名次）。手機會收到 `fb.level`（鍋上那一面的熟度，用來播
  手機的滋滋聲和燒焦的劈啪聲；電視不播滋滋聲）和 `fb.detail`（六面的熟度，給手機的 CSS 3D 骰子牛）。
- **碰碰大亂鬥**：每顆球的角速度 `wx wy wz`，狀態 4＝飛在空中。空心球的物理和碰撞摩擦決定一次碰撞會不會把球撞飛，再用有上限的
  街機式升力曲線決定飛多高（一般約 0.5 公尺，蓄滿力撞到迎面滾來的對手約 2–3 公尺）。按住 A 時有蓄力值 `c`，另有 `pop`／`land`
  事件和手機的 `airborne` 狀態。電視另外加上一根根倒下的邊柱、水花和漣漪、漂浮的落水球，以及雪地落地，全都只在畫面端處理。
- **陷阱轉轉樂**：雙開門的門板角度 `fa`（停下時 0.25 秒內打開，關門花 0.7 秒）。站在傾斜門板上的人會往接縫滑（狀態 4），門板快速
  關上時會把人彈起來（狀態 5）。推人的事件是 `shove`／`shoved`。
- **滑翔學園**：花樣標語會排隊顯示，障礙物通過後淡出（只在電視上）。被撞出局是畫面端的剛體飄落，靠近鏡頭時變成半透明。
- **重新連線**：回合中重新連上的手機會立刻收到目前的 `fb`，不必等下一次變化。

## 6. 交換禮物的回合流程

規則在 `Session.WhiteElephant.cs`。參加者是沒有退出的真人玩家（機器人從不參加），依排名由後往前；每位參加者帶一份禮物，
真人少於兩位時跳過交換禮物。

```mermaid
flowchart TD
    Start([交換禮物開始<br/>佇列＝真人玩家，排名最後的先]) --> Next
    Next{"佇列空了？"} -- 是 --> Done([結束：誰拿到什麼 → 歷史紀錄])
    Next -- 否 --> Elig{"插隊倒數有開（預設 5 秒），<br/>而且有排名比下一位高、<br/>還沒輪到的人？"}
    Elig -- 否 --> Turn
    Elig -- 是 --> Window["插隊倒數<br/>電視顯示倒數圈 · 手機出現「我先來！」"]
    Window -- "最先按的人搶到<br/>（他之後的回合就用掉了；<br/>被插隊的人仍是下一位）" --> TurnJ["插隊者的回合"]
    Window -- "倒數結束<br/>（或主持人略過）" --> Turn["下一位玩家的回合"]
    TurnJ --> Choose
    Turn --> Choose{"拆禮物還是偷？"}
    Choose -- 拆禮物 --> Photo["等待照片：<br/>任何一支手機都可以拍"]
    Photo -- "收到照片 →<br/>新禮物，主人＝目前玩家" --> Next
    Choose -- "偷一個可以偷的禮物" --> Steal["禮物換到小偷手上<br/>被偷次數 +1，苦主被搶次數 +1"]
    Steal -- "苦主接著輪（沒有插隊倒數，<br/>也不能馬上偷回剛被拿走的那份）" --> Choose
```

- **可以偷的禮物**＝在別人手上、不是這一串連鎖裡剛從目前玩家手上被拿走的那份，而且沒有被鎖住。**搶奪上限**（預設 2）：
  「每位玩家」模式（`perOwner`）下，被搶滿這麼多次的玩家，手上的禮物就鎖住（「現在拿著什麼就留著什麼」）；「每份禮物」模式
  （`perGift`）下，被偷滿這麼多次的禮物就鎖住。上限可以在交換中途修改；改得比某份禮物已被偷的次數還低時，那份禮物就直接鎖住。
- **插隊**：還在等、手上沒有禮物、沒有退出、而且排名比下一位高的人都可以插隊。伺服器以最先收到的 `we{act:"jump"}` 為準，
  其他人會收到 `weJump{ok:false, reason:"taken"}`。暫停的時間不算；在倒數途中讀檔會重新倒數。
- **主持人工具**：略過倒數、取消目前回合（等照片時回到選擇；其他情況把該玩家移到佇列最後）、要求重拍任何一份禮物的照片
  （任何手機拍的下一張會取代它），以及逐份切換自動裁切。退出的玩家會離開佇列；如果剛好輪到他，就換下一位。

## 7. 禮物照片管線

```mermaid
flowchart LR
    Cam["手機相機畫面<br/>getUserMedia 或 &lt;input capture&gt;"] --> Down["縮到 ≤ 1600 像素<br/>JPEG 品質 0.8"]
    Down -- "照片分段 ≤ 48 KB base64<br/>（任何手機，≤ 12 MB）" --> Asm["GameHost：組合、<br/>檢查、回覆 photoAck"]
    Asm --> Acc{"Session.AcceptPhoto"}
    Acc -- "有待重拍的禮物" --> Ver["同一份禮物，<br/>photoVersion +1"]
    Acc -- "正在等拆禮物的照片" --> New["新禮物<br/>&lt;gameId&gt;-&lt;n&gt;"]
    Ver --> Store
    New --> Store["PhotoStore（SkiaSharp）<br/>photos/id.jpg ≤ 1600 像素<br/>photos/id.thumb.jpg ≤ 320 像素<br/>依 EXIF 轉正"]
    Store --> Q["GiftCropper 佇列<br/>（獨立執行緒，較低優先權）"]
    Q --> Model["IS-Net general-use<br/>1024×1024 顯著物件遮罩<br/>DirectML GPU，CPU 備援"]
    Model --> Math["CropMath：最大的一塊、信心 ≥ 0.75、<br/>留 7% 邊、對齊 1:1／4:3／3:2／16:9…；<br/>沒把握或超過畫面 85% 就不裁"]
    Math -- 裁切 --> CStore["photos/id.crop.jpg<br/>＋.crop.thumb.jpg"]
    Math -- 不裁 --> Keep["保留原圖"]
    CStore --> Set["Session.SetAutoCrop<br/>（照片在這期間換過就忽略）<br/>cropped = true，photoVersion +1"]
    Set --> Views["電視禮物牆／拆禮物卡片<br/>手機禮物牆＋縮放<br/>結束畫面、歷史紀錄"]
    Keep --> Views
    Host["主持人：顯示原圖／使用自動裁切"] -. giftCrop .-> Set
```

- 原圖永遠保留。畫面用 `?size=thumb|full` 取圖，可加 `&crop=1|0` 指定裁切版或原圖；重拍或切換裁切後，`&v=photoVersion`
  能避開快取。電視從 `http://127.0.0.1:47800/photos/…` 取圖；手機則透過自己的連線收到分段的 `photo` 訊息。
- 模型（`models/isnet-general-use.onnx`，179 MB，Apache-2.0，固定 SHA-256）不放在 git 裡；`tools\fetch-models.ps1` 會下載並
  驗證，安裝程式也會一起附上。沒有模型時，照片就維持原樣，電視只提示一次。實測每張 1600×1200 的照片在 DirectML 上約 0.19 秒、
  CPU 上約 0.42 秒。
- 遊戲結束後才完成的裁切，會寫進那一場的歷史紀錄。

## 8. 模組與歸屬

```mermaid
flowchart TB
    subgraph Core["src/PartyElephant.Core（net10.0，無外部相依）"]
        Contracts["Contracts<br/>IMinigame、PlayerInput、MinigameInfo、Placement"]
        Session["Session（partial）<br/>Flow · Players · Bots · Settings · WhiteElephant · Views"]
        Sims["Minigames<br/>SizzleCube · GlideAcademy（＋GlideMotion）· TrapdoorTwirl · BumperBash"]
        Model2["SessionState（存檔結構）、GameSettings、<br/>Scoring、MinigameOrder、NameRules、CoreJson、畫面 DTO"]
    end
    subgraph Server["src/PartyElephant.Server（net10.0-windows）"]
        GameHost["Game/GameHost<br/>迴圈、手機與顯示端協定、震動、照片"]
        Display["Display/<br/>/display ws、/photos、/health"]
        Transport["Transport/<br/>WebRTC（SIPSorcery）、轉送、CloudHostLink"]
        PortalM["Portal/<br/>登入頁面導向 :80、NetworkServerModule"]
        Persist["Persistence/<br/>DataStore、PhotoStore"]
        Photos["Photos/<br/>SaliencyModel、CropMath、GiftCropper"]
        DevLink["DevLink/<br/>開發用手機連線 :47801、web/play"]
    end
    subgraph NetP["src/PartyElephant.Net（net10.0-windows）"]
        Hot["Hotspot/（WinRT 網路共用）"]
        Up["Upstream/（Native Wifi、網路卡、連網檢查）"]
        Setup["Setup/（需系統管理員：hosts.ics、防火牆、WifiMaxPeers）"]
    end
    CloudP["src/PartyElephant.Cloud<br/>Azure 應用程式：房間、信令、轉送"]
    subgraph Game["game/（Godot 4.7.2 .NET）"]
        Spine["src/Spine＋src/Net<br/>App、ServerProcess、GameClient、ScreenRouter、<br/>MinigameHost、I18n、AudioService、Autoplay"]
        Screens["src/Screens＋src/Ui<br/>大廳、練習、結果、頒獎台、<br/>交換禮物、主持人選單、UI 元件"]
        Views["src/Minigames<br/>四款 3D 畫面＋共用 Mg 元件"]
        Chars["src/Characters<br/>AvatarActor、AvatarPortrait（72 個角色）"]
    end
    Web["web/play<br/>手機頁面；js/net/connection.js"]
    Tests["tests/PartyElephant.Tests<br/>xUnit"]
    Core --> Server
    Core --> Game
    NetP --> Server
    Server <-. "PROTOCOL §3" .-> Game
    Web <-. "PROTOCOL §2、§5" .-> Server
    Web <-. "§5" .-> CloudP
    Server <-. "§4" .-> CloudP
    Core --> Tests
    Server --> Tests
```

Godot 遊戲參考 `PartyElephant.Core` 只是為了共用 DTO（場次資料、畫面資料），從不執行規則。每個模組都有一位負責的工程師，
公開介面固定在[工程合約](docs/ARCHITECTURE.md) §2–§6；各模組的進度筆記在 [docs/progress/](docs/progress/)。

其他資料夾：`installer/`（Inno Setup 腳本、語言檔、安裝精靈圖片）、`tools/`（`build.ps1`、`fetch-models.ps1`、`godot/*.ps1`、
`audio/` 音樂與音效產生流程）、`assets-src/`（用 Blender 和 Pillow 產生角色、UI 道具和標誌的腳本）、`deploy/`（Azure 部署與
連線測試工具）、`data/avatars.json`（角色清單）。

## 9. 資料儲存與檔案配置

一場遊戲產生的所有資料都留在筆電上。寫檔一律先寫暫存檔再改名（不會寫到一半）。

```
%LOCALAPPDATA%\PartyElephant\
├─ settings.json            所有主持人設定（GameSettings），每次變更都寫入
├─ autosave.json            整個場次（SessionState），每秒最多一次，換階段時一定寫
├─ saves\<名稱>.json        具名存檔（在主持人選單存檔／讀檔／刪除）
├─ history\<gameId>.json    已結束的遊戲：排名、各回合得分、設定變更、禮物、交換紀錄
├─ photos\<giftId>.jpg      原圖（≤ 1600 像素）＋ .thumb.jpg（≤ 320 像素）
│        <giftId>.crop.jpg  自動裁切版         ＋ .crop.thumb.jpg
├─ transport.json           這台筆電專屬的房間密鑰（給 Azure 主機連線用）
├─ hotspot-restore.json     遊戲執行期間備份的使用者熱點設定（正常結束後刪除）
└─ logs\                    game_*.log（保留 20 個）、server-yyyyMMdd.log、network-setup.log
%APPDATA%\PartyElephant\logs\engine.log          Godot 引擎紀錄
%ProgramData%\PartyElephant\network-setup.json   一次性系統管理員設定改了哪些東西（解除安裝時精確還原）
手機：Azure 網域下的 localStorage — playerKey、名字、角色、語言、音量、震動
      （登入彈出視窗和瀏覽器各有各的儲存空間）
```

- `gameId` 長得像 `20261224-201500-ab12`；禮物編號是 `<gameId>-<n>`，同時也是照片檔名。
- 自動存檔只會還原已經開始、還沒結束的遊戲；停在大廳的自動存檔不還原（手機重新連上就好）。
- 展示模式的遊戲不會寫進歷史紀錄。
- 解除安裝時會詢問要不要刪除這個資料夾（預設保留）。

## 10. 網路模組

`PartyElephant.Net` 把一台 Windows 筆電變成派對的無線基地台。細節、各系統的連線偵測網址和實測紀錄見
[docs/NETWORK.md](docs/NETWORK.md)。

```mermaid
flowchart TB
    subgraph Once["只做一次，需系統管理員（安裝／修復時）"]
        S1["hosts.ics 區塊：<br/>手機的連線偵測網址 → 192.168.137.1<br/>（不含 Windows／Firefox 的網址）"]
        S2["防火牆，限伺服器程式：<br/>TCP 80 只收熱點網段<br/>UDP 47810-47909 收 LocalSubnet"]
        S3["WifiMaxPeers = 36<br/>（記下原本的值）"]
        S4["記錄設定版本 2<br/>（舊版 ⇒ setupOutdated，修復時升級）"]
    end
    subgraph Run["每次執行，不需系統管理員"]
        B["備份使用者的熱點設定"] --> St["啟動行動熱點<br/>（名稱、密碼取自設定）"]
        St --> Mon["每 3 秒監看：<br/>自己停掉就重啟（間隔最長 60 秒）"]
        St --> Chk["每 20 秒檢查一次網路<br/>綁定在上游網路卡"]
        Stop["停止／結束"] --> R["還原使用者的設定"]
    end
    subgraph Switch["切換網路來源（遊戲會暫停）"]
        Rec["記下目前的上游與 Wi-Fi 設定檔"] --> Try["A：改連另一個 Wi-Fi／網路卡<br/>B：連上提供網路的手機熱點<br/>（暫時設定檔）或 USB／藍牙"]
        Try --> Ok{"連上了、拿到 IP、<br/>能上網、熱點正常？"}
        Ok -- 是 --> Use["熱點改分享新的連線<br/>（換頻道時手機可能要重新連）"]
        Ok -- 否 --> Back["復原：刪掉我們的暫時設定檔、<br/>連回原本的網路、<br/>在那裡重啟熱點、回報問題代碼"]
    end
```

- **熱點**：使用 WinRT 的 `NetworkOperatorTetheringManager`（不需系統管理員權限），分享所選上游的連線設定檔。名稱 1–32 位元組，
  WPA2 密碼 8–63 個可列印 ASCII 字元；修改任何一項都會先請主持人確認，因為每支手機都得重新連線。
- **網路來源 A（預設）**：筆電本身的 Wi-Fi 或有線網路。同一張 Wi-Fi 網卡一邊保持連線、一邊開熱點，所以熱點會跟著那個網路的
  頻段和頻道走：上游是 5 GHz 時，只支援 2.4 GHz 的手機連不上；DFS 雷達頻道可能讓熱點開不起來（兩種情況都會偵測並在網路選單說明）。
- **網路來源 B**：某位玩家的手機。筆電用暫時的 `PartyElephant-Uplink-<雜湊>` 設定檔連上手機熱點（WPA2，失敗再試 WPA3），或改用
  USB／藍牙網路共用。提供網路的那支手機必須離開遊戲 Wi-Fi，否則它會把筆電的網路又繞回筆電。它的頁面和上網都走行動數據，
  但**操作仍然直接送到筆電**：筆電是這支手機熱點（或網路共用）的用戶端，WebRTC 通道就走這段本地連線（見下圖），失敗時才改用
  Azure 轉送。狀態裡的 `upstreamAddress` 是筆電在這段連線上的位址（例如 Android 熱點的 `192.168.43.7/24`、iPhone 的
  `172.20.10.2/28`），提供給連線模組使用。

```mermaid
sequenceDiagram
    participant PP as 提供網路的手機<br/>（行動數據＋自己的熱點）
    participant A as Azure 應用程式
    participant L as 筆電伺服器<br/>（該熱點的 Wi-Fi 用戶端）
    Note over PP,L: 筆電已加入手機熱點（或 USB 網路共用），拿到例如 192.168.43.7
    L->>L: 位址變更：清掉 SIPSorcery 的位址快取、<br/>重新讀取網卡、立刻重連 Azure 主機連線
    PP->>A: 透過行動數據傳送信令（offer）
    A->>L: offer
    L-->>A: answer＋host 候選：遊戲熱點、上游連線（192.168.43.7）、STUN
    A-->>PP: answer＋候選
    PP->>L: 透過手機自己的熱點連線做 ICE 檢查<br/>（防火牆：UDP 47810-47909 允許 LocalSubnet）
    alt 檢查成功
        PP->>L: 直連資料通道（本地、低延遲）
    else 瀏覽器沒在熱點介面上收集候選
        PP->>A: 繼續走轉送，每 30 秒以及網路變化時重試直連
    end
```

  **還沒用真的手機測試過。** 最大的風險是：手機瀏覽器在預設路由是行動數據時，會不會在自己的熱點／網路共用介面上收集候選位址。
  如果不會，提供網路的手機就會一直走轉送：仍然能玩，只是延遲多一趟網際網路。
- **安全措施**：只會寫入或刪除名稱以 `PartyElephant-Uplink-` 開頭的設定檔，使用者自己存的 Wi-Fi 設定檔從不更動。每次切換失敗都會
  復原。解除安裝只移除安裝時記錄下來的變更。啟動時會清掉上次當掉留下的暫時設定檔。
- **登入頁面導向**：只回應送往熱點位址或來自 `192.168.137.0/24` 的請求；還沒加入的手機會被導向遊戲頁面，已加入的手機則收到各系統
  期待的「已連網」回覆，登入視窗能順利關閉，手機也不會自動改用行動數據。筆電自己的 DNS 用戶端也會讀 `hosts.ics`，所以從設定
  第 2 版起，Windows（NCSI）和 Firefox 的偵測網址**不再**導向筆電，登入頁面導向對筆電本身也一律回覆「已連網」，否則筆電會失去自己的
  連網判斷。代價是：Windows 電腦或 Firefox 連上遊戲熱點時不會跳出登入視窗，要改用電視上的網址；手機不受影響。
- **設定版本與修復**：一次性設定會記錄版本（目前是 2）。舊版安裝會回報 `SetupDone = false` 和 `net.problem.setupOutdated`
  （ICS 把區塊弄掉時則是 `net.problem.probeEntriesLost`）；修復（重新執行設定）會依名稱替換區塊和防火牆規則。連網檢查使用永遠不會被
  導向的網址（先試 `www.gstatic.com/generate_204`），並略過任何解析到熱點網段的偵測網址。

## 11. 安全與隱私

- **Azure 上沒有遊戲資料。** Azure 應用程式只在筆電的主機連線開著時，把房間放在記憶體裡；從不記錄訊息內容（紀錄裡只有遮蔽過的房間代碼
  如 `AB****` 和連線／斷線事件），也不寫任何檔案。名字、分數、歷史紀錄和禮物照片只存在筆電上。要注意的是：走轉送路徑的手機，訊息（包括
  照片分段）會經過 Azure，以 TLS 加密傳送；Azure 只轉手，不保存。
- **房間代碼**（6 個字元，取自 32 個字母的字母表，顯示在電視上）用來把網路上的陌生人擋在外面。它是方便用的門檻，不是密碼：看得到電視的人
  都能加入，主持人可以暫停後踢人。Azure 會對連線做速率限制（每條連線與每個 IP），也會關閉過大的訊息。
- **房間擁有權**：筆電的主機連線帶著這台筆電專屬的隨機密鑰（`transport.json`）；同一個房間若已有主機在線，第二台主機必須出示相同密鑰，
  否則會被拒絕（HTTP 409）。另外還能設定主機金鑰，限制誰可以開房（目前沒有啟用）。
- **玩家鑰匙**：128 位元隨機值，在手機上產生，不會出現在其他手機、電視、畫面資料或歷史紀錄裡。登入視窗轉到瀏覽器時，鑰匙放在網址的
  *片段*，瀏覽器不會把片段送給伺服器。
- **本機開放的介面**：顯示端連線和照片端點只聽 `127.0.0.1`；開發用的手機連接埠（47801）只有加上 `--dev` 才存在，也只綁在本機。
  兩條輸入方向的防火牆規則都只允許伺服器程式；TCP 80（登入頁面導向）只接受熱點網段。
- **WebRTC 防火牆範圍（`LocalSubnet`）**：UDP 47810–47909 接受筆電所有網卡所在網段的流量，好讓提供網路的手機能直接連到筆電。
  這也包括筆電連著的其他網路（例如場地或家裡的 Wi-Fi）：那裡的裝置可以對這段連接埠送 UDP。保護遊戲的機制是：只有伺服器在這段
  連接埠上監聽；要建立連線得先透過 Azure 完成這個房間的信令（房間代碼），再用信令中交換的指紋完成 DTLS 握手，其他封包都會被
  ICE／DTLS 丟掉。沒有涵蓋的是：WebRTC 函式庫本身若有能被主動送來的封包觸發的漏洞。其他做法（每次切換時重設規則範圍，需要系統
  管理員權限；或讓提供網路的手機一直走轉送）見 [docs/NETWORK.md](docs/NETWORK.md) §5。
- **照片不會為了處理而離開筆電**：自動裁切在本機用 ONNX Runtime 執行，不用任何雲端影像服務。
- **系統變更可以還原**：遊戲修改熱點前，會先備份使用者自己的熱點名稱、密碼、頻段和閒置設定，結束時還原（就算當掉，下次執行或解除
  安裝時也會還原）。
- **熱點密碼**：預設是隨機 8 個字元（WPA2-PSK），以文字顯示在電視上 — 這個房間本來就是開放給派對上每個人的。

## 12. 測試與開發工具

- `dotnet test tests/PartyElephant.Tests` — xUnit：計分與同分處理、設定規則、名字／角色、機器人、交換禮物（兩種搶奪上限、不能馬上偷回、
  插隊、退出的玩家）、存檔／讀檔、36 個機器人跑完整場、四款模擬（確定性、陷阱轉轉樂煞車的公平性、滑翔學園一定留有可達的空隙）、
  以假連線測試伺服器、自動裁切的計算，以及（有模型時）真正的裁切。
- `dotnet run --project src/PartyElephant.Server -- --dev --bots 12 --no-network` 再開 `http://localhost:47801/?room=DEV` — 不經過
  Azure，用本機伺服器測試手機頁面（`Transport__EnableCloud=false`）。同一個瀏覽器扮演多位玩家：加上 `&profile=b`；模擬登入視窗：`&portal=ios`。
- `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=…"` — 私下建置伺服器和遊戲，用機器人和腳本控制的
  手機玩家（`--autoplay-humans=N`、`--autoplay-photos=資料夾`、`--autoplay-demo`）跑完整場並存下截圖。畫面相關的輔助參數有
  `--menu-tab=…`、`--we-hover=N`、`--ui-click=…`、`--net-wifi-demo`、`--dev-names`（顯示最長的玩家名字來檢查版面）；完整清單在工程合約 §5.1。
- `web/play/_tools/drive.cs` — 以無視窗的 Edge 自動操作手機頁面（腳本檔、觸控、截圖）。
- `deploy/harness` — 對本機或線上的 Azure 應用程式做連線自我測試（轉送、WebRTC、各種限制），另有 `candidates`（用假的網卡清單
  檢查候選位址規則），以及模擬提供網路手機的 selftest 變化（`--hide-host`、`--phone-bind`、`--nostun`）。

**尚未**驗證的部分（真的手機、超過 8 支手機連熱點、需要 UAC 的安裝、真實裝置上的登入視窗）列在 [README](README.md#系統需求與目前狀態)
和各模組的進度筆記中。
