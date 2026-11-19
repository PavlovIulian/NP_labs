# Laboratory Work No. 2: A Coffee Shop Server

**Course:** Network Programming  
**Institution:** Technical University of Moldova  
**Faculty:** Computers, Informatics and Microelectronics  
**Department:** Software Engineering and Automatics  
**Author:** Iulian Pavlov (Group FAF-241)  
**Supervisor:** Ernest Bîtca  

---

## ☕ Project Overview

This project implements a multi-client concurrent **Coffee Shop Server** using **raw TCP sockets directly** in C# (.NET 10.0). High-level abstractions such as `TcpListener`, `TcpClient`, `NetworkStream`, HTTP, or messaging libraries are strictly avoided in compliance with the laboratory requirements.

Clients connect via raw TCP sockets, query the menu, and place orders. A fixed pool of worker threads (matching the host machine's logical CPU core count: `Environment.ProcessorCount`) processes orders concurrently from a thread-safe FIFO queue (Producer-Consumer pattern). A dedicated **Provider** role connects to deliver restocks and receives automated, unsolicited low-stock alerts whenever items fall below 5 units. The system incorporates fault-tolerant lifecycle management: if a client abruptly disconnects, all its in-flight and queued orders are cancelled immediately, active worker preparation is aborted, and reserved products are atomically returned to inventory.

---

## 🛠️ Architecture and Requirements

| Requirement | Implementation Detail |
|---|---|
| **Direct Socket API** | Native `System.Net.Sockets.Socket` (`Bind`, `Listen`, `AcceptAsync`, `ConnectAsync`, `SendAsync`, `ReceiveAsync`, `Close`, `Shutdown`). No wrapper classes used. |
| **Three Distinct Roles** | **Server**, **Client**, and **Provider** accessible via unified CLI arguments. |
| **Worker Threads** | Exactly `Environment.ProcessorCount` workers running parallel execution loops. |
| **Shared State & Concurrency** | Atomic stock management protected by mutual exclusion locks (`lock (_lock)`). Zero race conditions during concurrent orders. |
| **Low-Stock Alerting** | Server triggers immediate, unsolicited push notifications (`LOW_STOCK_ALERT`) when stock falls below 5. Alerts are buffered if the provider is offline. |
| **Fault Tolerance** | Automatic disconnect detection (FIN and RST). Active worker interrupted via `CancellationTokenSource`, queued jobs cancelled, stock 100% refunded. |
| **Malformed Frame Protection** | Max frame size limit (64 KB) and JSON validation prevent memory exhaustion and crashes. |
| **Bonus 1: Persistence** | Inventory saved to `stock.json` on every atomic mutation and restored across server restarts. |
| **Bonus 2: Cross-Language Interop** | Python 3 raw TCP socket client and provider scripts (`interop/python_client.py`, `interop/python_provider.py`) verifying protocol interoperability. |

---

## 🚀 How to Build and Run

### Prerequisites
- .NET 10.0 SDK (or .NET 8.0+)
- Python 3 (optional, for cross-language bonus tests)

### Build
```bash
cd lab2
dotnet build
```

### Running the Programs

#### 1. Server
```bash
# Start server on default port 5050 (or specify custom port and stock file)
dotnet run -- server [port] [stock_file]

# Example:
dotnet run -- server 5050 stock.json
```

#### 2. Interactive Client
```bash
dotnet run -- client [host] [port]

# Example:
dotnet run -- client 127.0.0.1 5050
```
**Client Commands:**
- `menu` - Request current shop menu and available stock.
- `order <product> <qty> [product qty ...]` - Order items (e.g. `order coffee 2 croissant 1`).
- `help` - Show command help.
- `exit` - Disconnect cleanly.

#### 3. Interactive Provider
```bash
dotnet run -- provider [host] [port]

# Example:
dotnet run -- provider 127.0.0.1 5050
```
**Provider Commands:**
- `deliver <product> <qty> [...]` - Supply product restock (e.g. `deliver coffee 20 tea 15`).
- `auto <on|off>` - Enable or disable automatic low-stock replenishment (+20 units upon alert).
- `status` - Check provider connection status and auto-mode.
- `exit` - Disconnect cleanly.

---

## 🧪 Automated Verification Scenarios

Run all laboratory verification scenarios automatically:
```bash
dotnet run -- scenario all
```

Or run individual task scenarios:
```bash
dotnet run -- scenario task1    # Task 1: Single client, menu, valid/refused/invalid orders
dotnet run -- scenario task2    # Task 2: Multi-client concurrency & Last Croissant Battle
dotnet run -- scenario task3    # Task 3: Provider registration, alerts (<5), restock delivery
dotnet run -- scenario task4    # Task 4: Client sudden crash mid-prep, cancellation, stock refund, malformed inputs
dotnet run -- scenario bonus    # Bonus: Disk persistence across restarts & Python socket interop
```

---

## 🐍 Python Cross-Language Interoperability

Run the Python raw socket client against a running C# server:
```bash
python3 interop/python_client.py 127.0.0.1 5050
```

Run the Python raw socket provider:
```bash
python3 interop/python_provider.py 127.0.0.1 5050
```

