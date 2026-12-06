# 智慧會議室／戰情室「環控系統」（Smart Room AV Control System）

模擬企業高階會議室（貼合 **Extron 環控矩陣 + Biamp 音訊 DSP + 顯示設備**）的 `.NET 8` 系統展示專案，整合：

- **WPF 深色科技感觸控中控台** (`ControlPanel.Wpf`，`CommunityToolkit.Mvvm`)
- **全雙工 TCP Socket 設備通訊與模擬器** (`TcpDeviceClient` + `DeviceSimulator` Console)
- **ASP.NET Core Web API + SQLite (EF Core) + Swagger** (`Api`)

---

## 專案文件導覽

- 領域詞彙表：[GLOSSARY.md](./GLOSSARY.md)
- 系統架構與流程圖：[docs/architecture.md](./docs/architecture.md)
- 架構決策紀錄（ADR）：
  - [0001 — 每設備獨立 TCP Port 監聽](./docs/adr/0001-per-device-tcp-listeners.md)
  - [0002 — 悲觀 ACK UI 狀態同步](./docs/adr/0002-pessimistic-ack-ui-sync.md)
  - [0003 — `\n` 分隔 ASCII 協定與 `EVT` 主動推播前綴區分](./docs/adr/0003-ascii-framing-with-evt-prefix.md)
  - [0004 — 跨設備並行情境執行與有界 `Channel<T>` 日誌管線](./docs/adr/0004-parallel-macro-and-channel-log-pipeline.md)
- 新手操作指南：[docs/user-guide.html](./docs/user-guide.html)

---

## 專案結構

```text
SmartRoomControl.sln
├── src/
│   ├── Shared/              # 領域枚舉、DTO、ASCII 協定解析器、TcpDeviceClient
│   ├── Api/                 # ASP.NET Core Minimal API + EF Core SQLite + Swagger
│   ├── DeviceSimulator/     # 單一 Console 同時監聽 TCP :5001-:5004 並提供故障注入 CLI
│   └── ControlPanel.Wpf/    # 純原生 WPF 深色觸控面板
└── tests/
    └── SmartRoomControl.Tests/  # xUnit 單元與整合測試（協定、實作 TCP Socket、Web API）
```

### 預設設備端點

| 設備代號 | 設備名稱 | TCP 端點 |
| --- | --- | --- |
| `proj` | 主投影機 (Extron) | `127.0.0.1:5001` |
| `wall` | LED 電視牆 | `127.0.0.1:5002` |
| `matrix` | 訊號矩陣 (Extron DXP) | `127.0.0.1:5003` |
| `audio` | 音訊處理器 (Biamp Tesira) | `127.0.0.1:5004` |

---

## 快速啟動（一鍵下載免安裝包）

> **[⬇️ 點此一鍵下載 Windows 免安裝展示包 (`SmartRoomControl-win-x64.zip`)](https://github.com/newesp/WPF-demo/releases/latest/download/SmartRoomControl-win-x64.zip)**
> （不需安裝 .NET 8、不需編譯；解壓縮後雙擊 `StartSmartRoomDemo.exe` 即可執行）

---

## 本機開發啟動

直接雙擊專案根目錄的 **`StartSmartRoomDemo.exe`** 即可一鍵啟動：
- 背景自動啟動 Web API（`http://localhost:5100`）
- 開啟 `DeviceSimulator` 互動故障注入視窗（TCP `5001–5004`）
- 預設**全螢幕最大化**開啟 WPF 中控面板（右上角點「**使用說明**」可開啟新手 HTML 指南 [docs/user-guide.html](./docs/user-guide.html)）
- 關閉 WPF 主視窗時會自動清理背景 API 與模擬器進程

或使用 PowerShell 腳本：

```powershell
powershell -ExecutionPolicy Bypass -File .\start-demo.ps1
```

或手動分開執行（需安裝 .NET 8 SDK）：

```powershell
dotnet test SmartRoomControl.sln
dotnet run --project src/Api/SmartRoomControl.Api.csproj --urls http://localhost:5100
dotnet run --project src/DeviceSimulator/SmartRoomControl.DeviceSimulator.csproj
dotnet run --project src/ControlPanel.Wpf/SmartRoomControl.Wpf.csproj
```

---

## 功能體驗與操作導覽（5 分鐘快速上手）

1. **啟動同步（Hydration）與服務架構**
   - 執行 `StartSmartRoomDemo.exe` 或 `start-demo.ps1` 開啟系統後，WPF 會先呼叫 `GET http://localhost:5100/api/rooms/default` 取得房間設定檔與情境腳本（可於瀏覽器開啟 `http://localhost:5100/swagger` 檢視 API 文件）。
   - 展開底部的 **LIVE SOCKET PROTOCOL LOG**，可看到 WPF 連上 4 台 TCP 設備後立即發送 `STATUS?` 取回真實狀態，確保 UI 與實體設備同步。

2. **一鍵情境（跨設備並行）& 訊號矩陣切換**
   - 點擊左側 **「視訊會議」**，Macro 會以跨設備並行（`Task.WhenAll`）且同設備保序的方式，同時向投影機、電視牆、矩陣與音訊 DSP 下發指令並等待各台 `OK` ACK。
   - 點擊中間 3×2 矩陣按鈕（例如 `IN2 → 投影機`），即可在 Protocol Log 觀察 `TX: ROUTE IN2 OUT1` 與 `RX: OK ... (RTT ms)`。

3. **悲觀 ACK 同步（避免假成功）與 Timeout 容錯**
   - 在 `DeviceSimulator` 視窗輸入：
     ```text
     delay proj 800
     ```
   - 回到 WPF 點擊投影機開關，按鈕會先進入 **琥珀色 `PENDING...`** 鎖定狀態，800ms 後收到 `OK` 才切換成功。
   - 接著輸入超過 2000ms Timeout 的延遲：
     ```text
     delay proj 3000
     ```
   - 再次點擊投影機開關，2 秒後會觸發逾時警示，UI **維持原本已確認狀態**，不會與設備實際狀態脫鉤；此時點擊「視訊會議」也能觀察到其他設備正常亮燈、不被單一卡住的投影機阻塞。（測試完輸入 `delay proj 0` 復原）

4. **主動推播（Unsolicited `EVT` Telemetry）隔離**
   - 在 `DeviceSimulator` 輸入：
     ```text
     overheat proj
     ```
   - Protocol Log 會即時收到 `RX: EVT TEMP=80C OVERHEAT`，頂部狀態膠囊轉紅警示，且不干擾其他指令的 ACK 配對。（輸入 `cool proj` 復原並自動恢復通知）

5. **單台斷線隔離與 3 秒自動重連**
   - 在 `DeviceSimulator` 輸入 `drop wall`，WPF 上電視牆卡片立刻標示 `OFFLINE` 並鎖定按鈕；執行情境時其餘設備仍可正常完成並回報部分成功。
   - 輸入 `up wall`，3 秒內自動重連並透過 `STATUS?` 重新同步，同時跳出重連成功通知。

6. **自訂情境快照持久化（Web API + SQLite）**
   - 手動調好設備與 Biamp 音量滑桿（150ms 節流與 Confirmed 讀數確認），點擊 **「+ 儲存目前狀態為情境」** 命名存回 SQLite；重新啟動程式後自訂情境仍完整保留。
