# 系統架構與核心流程圖

本文件整理 **智慧會議室／戰情室環控系統（Smart Meeting Room Control System）** 的系統架構、通訊流程與設備狀態機，對應 [GLOSSARY.md](../GLOSSARY.md) 與 [ADR 目錄](./adr/) 中的設計決策。

---

## 1. 系統總體架構圖

```mermaid
flowchart LR
    subgraph WPF["ControlPanel.Wpf (.NET 8 WPF)"]
        UI["Dark Touch Panel UI\n(Scenarios / Displays / Matrix / Audio / Log)"]
        VM["ViewModels\n(CommunityToolkit.Mvvm)"]
        ApiClient["RoomApiClient\n(HTTP / JSON)"]
        ConnMgr["DeviceConnectionManager\n(4x TcpDeviceClient + SemaphoreSlim)"]
        UI <--> VM
        VM --> ApiClient
        VM <--> ConnMgr
    end

    subgraph API["Api (ASP.NET Core Web API)"]
        Endpoints["REST Endpoints + Swagger\nGET /api/rooms/default\nPOST/DELETE scenarios"]
        EF["EF Core"]
        DB[("SQLite\nRoom / Device / Scenario")]
        Endpoints --> EF --> DB
    end

    subgraph SIM["DeviceSimulator (Console App)"]
        CLI["Interactive Fault Injector CLI\n(delay / drop / up / overheat / err)"]
        P5001["Projector Listener\n127.0.0.1:5001"]
        P5002["VideoWall Listener\n127.0.0.1:5002"]
        P5003["MatrixSwitcher Listener\n127.0.0.1:5003"]
        P5004["AudioDsp Listener\n127.0.0.1:5004"]
        CLI -. "Fault Controls" .-> P5001
        CLI -. "Fault Controls" .-> P5002
        CLI -. "Fault Controls" .-> P5003
        CLI -. "Fault Controls" .-> P5004
    end

    ApiClient -- "HTTP REST" --> Endpoints
    ConnMgr <-- "TCP ASCII (LF)" --> P5001
    ConnMgr <-- "TCP ASCII (LF)" --> P5002
    ConnMgr <-- "TCP ASCII (LF)" --> P5003
    ConnMgr <-- "TCP ASCII (LF)" --> P5004
```

> 共用類別庫 `Shared` 提供領域模型、API DTO 與 TCP ASCII 協定解析器，由 `Api`、`DeviceSimulator`、`ControlPanel.Wpf` 與 `Tests` 共同參考。

---

## 2. 啟動同步（Hydration）與斷線自動重連流程

```mermaid
sequenceDiagram
    participant User as 使用者
    participant WPF as ControlPanel.Wpf
    participant API as Web API (SQLite)
    participant Dev as DeviceSimulator (TCP :5001-5004)

    User->>WPF: 啟動中控台
    WPF->>API: GET /api/rooms/default
    alt Web API 無法連線
        API--xWPF: 連線失敗
        WPF-->>User: 顯示離線提示與「重試連線」按鈕
    else 成功取得設定檔
        API-->>WPF: 200 OK (Devices IP/Port + Scenarios)
        par 並行連線 4 台設備
            WPF->>Dev: TCP Connect
            Dev-->>WPF: Connected
            WPF->>Dev: STATUS?
            Dev-->>WPF: OK PWR=OFF TEMP=42C
            WPF-->>User: 更新為設備實際狀態 (Synced)
        end
    end

    Note over WPF,Dev: 執行期間若模擬器輸入 drop proj
    Dev--xWPF: TCP 斷線
    WPF-->>User: 標示 Projector Offline 並鎖定控制
    loop 每 3 秒背景重連
        WPF->>Dev: TCP Connect
    end
    Dev-->>WPF: Connected (up proj)
    WPF->>Dev: STATUS?
    Dev-->>WPF: OK PWR=OFF TEMP=42C
    WPF-->>User: 恢復連線並重新同步狀態
```

---

## 3. 悲觀 ACK 同步與主動推播（EVT）隔離時序

```mermaid
sequenceDiagram
    participant User as 使用者
    participant UI as WPF ViewModel
    participant Client as TcpDeviceClient (SemaphoreSlim)
    participant Dev as Simulated Device

    User->>UI: 點擊 Projector Power ON
    UI-->>User: 按鈕進入 Pending 狀態 (Amber)
    UI->>Client: SendCommandAsync("PWR ON", timeout=2000ms)
    Client->>Dev: TX: PWR ON

    Note over Client,Dev: 等待 ACK 期間收到背景主動推播
    Dev-->>Client: RX: EVT TEMP=46C
    Client-->>UI: 觸發 TelemetryReceived 事件 (不解除 ACK 等待)
    UI-->>User: 更新頂部溫度讀數 46C

    alt 2000ms 內收到成功回應
        Dev-->>Client: RX: OK PWR=ON
        Client-->>UI: 回傳 Success + RTT ms
        UI-->>User: 更新為 Confirmed ON (Green) + 寫入 Protocol Log
    else 收到 ERR 或超過 2000ms Timeout
        Dev-->>Client: RX: ERR BUSY (或 Timeout)
        Client-->>UI: 回傳 Failure
        UI-->>User: 維持原本狀態並顯示警示 (音量滑桿自動彈回)
    end
```

---

## 4. 情境執行（Scenario Macro）與快照儲存流程

```mermaid
flowchart TD
    A["使用者點擊一鍵情境 (如：視訊會議)"] --> B["依序/分派發送 Macro Steps 至各目標設備"]
    B --> C{"單一設備 ACK 結果"}
    C -- "OK" --> D["更新該設備 UI 為 Confirmed"]
    C -- "ERR / Timeout / Offline" --> E["記錄該設備失敗原因 (不中斷其餘步驟)"]
    D --> F["等待所有步驟完成"]
    E --> F
    F --> G{"全部成功?"}
    G -- "是" --> H["標記情境為 Active"]
    G -- "否" --> I["顯示部分失敗摘要 (列出失敗設備)"]

    S1["使用者點擊「+ 儲存目前狀態」"] --> S2{"所有設備皆 Online 且非 Pending?"}
    S2 -- "否" --> S3["阻擋儲存並提示等待同步完成"]
    S2 -- "是" --> S4["將當前房間狀態轉為 Macro Steps\nPOST /api/rooms/default/scenarios"]
    S4 --> S5{"API 回應"}
    S5 -- "201 Created" --> S6["新增情境卡片至左側欄"]
    S5 -- "409 Conflict" --> S7["提示情境名稱重複"]
```

---

## 5. 單一設備狀態機

```mermaid
stateDiagram-v2
    [*] --> Offline
    Offline --> Hydrating : TCP Connected
    Hydrating --> Synced : STATUS? -> OK
    Hydrating --> Offline : Timeout / Socket Drop

    Synced --> Pending : 發送控制指令
    Pending --> Synced : 收到 OK ACK (更新確認狀態)
    Pending --> Error : 收到 ERR 或 2000ms Timeout
    Error --> Synced : 顯示警示並維持原確認狀態

    Synced --> Offline : Socket Drop
    Pending --> Offline : Socket Drop
```
