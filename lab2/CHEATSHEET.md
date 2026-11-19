# 🎓 Laboratory Work 2 — Defense Cheatsheet & Quick Reference Guide

> **Student:** Iulian Pavlov (FAF-241)  
> **Course:** Network Programming | **Lecturer:** Ernest Bîtca  
> **Topic:** Laboratory Work 2 — Direct TCP Sockets, Multi-Client Concurrency, Producer-Consumer, Shared State, and Fault Tolerance.

---

## ⚡ Quick CLI Demo Commands (For Defense)

```bash
# 1. Run all automated tests in one command (verifies Tasks 1-4 and Bonus):
dotnet run -- scenario all

# 2. Run specific task demos:
dotnet run -- scenario task1    # Task 1: Single client menu, immediate ack, order ready notification, refusal
dotnet run -- scenario task2    # Task 2: Concurrency > CPU cores & The Last Croissant Battle race check
dotnet run -- scenario task3    # Task 3: Provider registration, unsolicited alert (<5), delivery restock
dotnet run -- scenario task4    # Task 4: Client kill mid-cook, worker cancellation, 100% stock refund, corrupted JSON
dotnet run -- scenario bonus    # Bonus: Disk persistence across server restarts & Python raw socket client

# 3. Interactive manual testing:
dotnet run -- server 5050                  # Terminal 1: Server
dotnet run -- client 127.0.0.1 5050        # Terminal 2: Client (type: menu, order coffee 1, exit)
dotnet run -- provider 127.0.0.1 5050      # Terminal 3: Provider (type: deliver coffee 20, auto on/off)
python3 interop/python_client.py 127.0.0.1 5050  # Terminal 4: Cross-language client
```

---

## 📌 Task 1 Defense Questions & Answers

### Q1: How does your code cut the received bytes into messages? What does it do when a message arrives in two pieces, or two messages arrive in one receive?
* **Answer:**
  * **Framing Mechanism:** We use **newline-delimited (`\n`) UTF-8 JSON framing** implemented in `MessageFramer`.
  * **Two pieces (Fragmentation):** `socket.ReceiveAsync` reads bytes into a persistent `StringBuilder` buffer. If `\n` is not found, the partial bytes remain in the buffer, and subsequent `ReceiveAsync` calls continue appending bytes until a full delimiter `\n` arrives.
  * **Two messages in one receive (Coalescing/Packing):** The message extraction loop checks `FindNewlineIndex()` in a `while` loop over the accumulated buffer. When found, it slices out the substring `[0 .. index]`, removes that segment + `\n` from the buffer, parses that single frame, and immediately checks if another `\n` is already present before calling `ReceiveAsync` again.
  * **Protection:** If a client sends an unclosed frame exceeding **64 KB** (`MaxFrameLength`), the buffer is wiped and an error returned to prevent memory exhaustion attacks.

### Q2: Why does the server answer at once, and tell the client later that the order is ready? What would the client see otherwise?
* **Answer:**
  * **Asynchronous Decoupled Processing:** The server immediately validates stock, assigns a sequential `OrderId`, calculates total preparation time, reserves the stock atomically, and responds with `ORDER_RES`. Then, an independent worker thread prepares the order asynchronously in the background.
  * **What the client would see otherwise:** If the server blocked synchronously for the entire cooking duration (e.g. 11 seconds for 2 croissants, 1 tea, 1 coffee):
    1. The client would see an **unresponsive, hanging connection** with zero feedback.
    2. The client would not receive its `OrderId` or know if the order succeeded or failed.
    3. The client could not perform any concurrent queries (such as checking `menu` or placing another order) while waiting.
    4. Client timeouts would trigger prematurely.

---

## 📌 Task 2 Defense Questions & Answers

### Q1: Which data is shared between threads in your server, and how is each of them protected?
* **Answer:**
  1. **Inventory Stock (`_stock` dictionary):** Shared between client request threads (reading menu, deducting items), worker threads (refunding cancelled items), and provider thread (adding restocks).  
     * **Protection:** Monitored with `lock (_lock)` ensuring strict mutual exclusion and atomic check-and-deduct transitions.
  2. **Order ID Counter (`_lastOrderId`):** Shared across client request threads.  
     * **Protection:** `Interlocked.Increment(ref _lastOrderId)` providing atomic hardware-level increments.
  3. **Order Queue (`_orderQueue`):** Shared between client threads (producers) and worker threads (consumers).  
     * **Protection:** `System.Collections.Concurrent.BlockingCollection<OrderJob>` (thread-safe, lock-free producer-consumer queue).
  4. **Client Socket Sending:** Shared between client request thread (sending `OrderResponse`/`MenuResponse`) and worker thread (sending `OrderReady`).  
     * **Protection:** `SemaphoreSlim(1, 1)` in `MessageFramer` serializing all socket `SendAsync` operations.

### Q2: Two clients order the last croissant at the same moment. Show, step by step, what could go wrong without your protection.
* **Answer (Step-by-Step Race Condition):**
  * Initial State: `stock["croissant"] = 1`.
  * **Step 1 (Thread A):** Client A's thread reads `stock["croissant"]` $\rightarrow$ reads `1`. Condition `1 >= 1` evaluates to **True**.
  * **Step 2 (Thread Context Switch):** OS preempts Thread A before it writes the new stock. Thread B (Client B) executes.
  * **Step 3 (Thread B):** Client B's thread reads `stock["croissant"]` $\rightarrow$ still reads `1`. Condition `1 >= 1` evaluates to **True**.
  * **Step 4 (Thread B):** Client B deducts: `stock["croissant"] = 1 - 1 = 0`. Client B receives `OrderAccepted`.
  * **Step 5 (Thread A resumes):** Thread A resumes right after the check: `stock["croissant"] = 0 - 1 = -1`. Client A also receives `OrderAccepted`!
  * **Disaster:** Both clients were promised the croissant, physical stock is corrupted to $-1$, and double-allocation occurs.
  * **Our Solution:** `TryDeduct` performs both validation and deduction inside a single atomic `lock (_lock)` block. Thread B is blocked until Thread A finishes, seeing stock at 0 and getting cleanly refused.

### Q3: A worker tells a client that its order is ready while the thread of that client is reading from the same connection. What must you take care of?
* **Answer:**
  * **Duplex Nature of Sockets:** In TCP sockets, sending and receiving operate over two independent, full-duplex byte streams. Reading (`ReceiveAsync`) and writing (`SendAsync`) can legally happen simultaneously.
  * **The Real Danger (Concurrent Writing):** If the worker writes `OrderReady` to the socket while the client handler thread also writes `MenuResponse` to that same socket, raw bytes from the two frames could interleave (`{"t":"ORDER_READY"{"t":"MENU_RES"...`), corrupting the protocol.
  * **What we take care of:** Every client connection has a `MessageFramer` protected by an internal `SemaphoreSlim(1, 1)` wrapping `SendAsync`. Only one thread can write to the socket buffer at any instant.

### Q4: Why one worker per CPU core? The workers spend their time waiting: what would happen with twice as many?
* **Answer:**
  * **PDF Design Philosophy:** In CPU-bound workloads, optimal parallelism is achieved when active worker threads equal logical CPU cores (`Environment.ProcessorCount`), preventing costly OS CPU context switching and cache thrashing.
  * **Simulation Reality (Simulated Waiting):** In our coffee shop, preparation is simulated by waiting (`Task.Delay`). Because `Task.Delay` uses asynchronous non-blocking timer callbacks rather than pinning an OS thread, the CPU cost of waiting is near zero.
  * **What would happen with twice as many workers?**
    1. If workers are synchronous OS threads (`Thread.Sleep`), having $2\times$ workers consumes double the thread stack memory (typically 1 MB per thread) and causes unnecessary context switches.
    2. In business terms, having $2\times$ workers would mean the coffee shop has twice as many simulated baristas, doubling concurrent preparation capacity and halving queue wait times under heavy load.

---

## 📌 Task 3 Defense Questions & Answers

### Q1: How does your server know which connection is the provider?
* **Answer:**
  * Via an explicit **Role Handshake Message** (`REGISTER_PROVIDER`).
  * When a connection opens, it defaults to a regular client.
  * The provider sends `{"t": "REGISTER_PROVIDER", "p": {"providerName": "SupplierCorp"}}`.
  * The server connection session marks `session.IsProvider = true` and stores the provider framer reference in `_providerFramer`.
  * If a regular connection attempts to issue a `PROVIDER_DELIVERY`, the server checks `session.IsProvider` and returns error code `UNAUTHORIZED`.

### Q2: A delivery and an order change the stock at the same moment. Show that no change is lost.
* **Answer:**
  * Both `TryDeduct` (orders) and `TryAdd` (deliveries) acquire the exact same mutual exclusion lock `lock (_lock)`.
  * **Case 1 (Order first):** Order acquires lock $\rightarrow$ stock changes from $S$ to $S - \Delta_{order}$ $\rightarrow$ lock releases. Delivery acquires lock $\rightarrow$ stock changes to $(S - \Delta_{order}) + \Delta_{delivery}$.
  * **Case 2 (Delivery first):** Delivery acquires lock $\rightarrow$ stock changes to $S + \Delta_{delivery}$ $\rightarrow$ lock releases. Order acquires lock $\rightarrow$ stock changes to $(S + \Delta_{delivery}) - \Delta_{order}$.
  * In both interleavings, serialized execution guarantees $S_{final} = S - \Delta_{order} + \Delta_{delivery}$. No lost updates!

### Q3: Which thread sends the alert to the provider, and when?
* **Answer:**
  * **When:** Immediately whenever an order deduction causes any item's remaining stock to fall below the threshold of 5 units (`< 5`), OR when an offline provider connects and low-stock items already exist.
  * **Which thread:** The **client connection handler thread** that just executed the order deduction detects the condition (`stock < 5`) and directly invokes `CheckAndAlertLowStockAsync()`, sending the `LOW_STOCK_ALERT` message through `_providerFramer`.

---

## 📌 Task 4 Defense Questions & Answers

### Q1: How does your server notice that a client has disappeared? Which kind of disappearance does it notice at once, and which one not?
* **Answer:**
  * **Graceful Disconnection (TCP FIN):** When a client closes the socket cleanly, `ReceiveAsync` returns **0 bytes read**. The server notices this **instantly**.
  * **Process Kill / Abrupt Termination (TCP RST):** When the client process is killed or crashes, the OS TCP stack sends an RST packet. `ReceiveAsync` throws a `SocketException` (Connection reset by peer). The server notices this **instantly**.
  * **Network Cable Cut / Power Loss (Silent Drop):** Neither FIN nor RST is transmitted. The server does **NOT** notice immediately; the TCP connection remains half-open until:
    1. The server attempts to write to the socket and fails.
    2. TCP Keep-Alive probes time out (`SocketOptionName.KeepAlive`).

### Q2: A client disappears while a worker is preparing its order. How does the worker find out and stop, and how do the products get back to the stock?
* **Answer:**
  1. Each client session holds a `CancellationTokenSource` linked to all its orders (`orderJob.JobCts`).
  2. The moment disconnection is detected, the server calls `session.CancelAllOrders()`, which signals `orderJob.JobCts.Cancel()`.
  3. The worker actively preparing the order is awaiting `Task.Delay(prepTime * 1000, job.JobCts.Token)`.
  4. The cancellation token immediately interrupts the delay, throwing an `OperationCanceledException`.
  5. The worker catches this exception, marks the job as `Cancelled`, logs the interruption, and calls `_inventory.ReturnItems(job.Items)`.
  6. Products are returned to inventory atomically inside `lock (_lock)`.

### Q3: Why must the client receive and read the keyboard at the same time? How does yours do it?
* **Answer:**
  * **Why:** The server sends asynchronous, unsolicited notifications (`OrderReady`, `LowStockAlert`, disconnect notices) at arbitrary times while the user might be actively typing an order or reading the menu. If the client blocked on console input, it would never display notifications until the user pressed Enter!
  * **How ours does it:** We run two decoupled, concurrent asynchronous tasks:
    1. `ListenAsync`: Loops on `_framer.ReceiveMessageAsync()` in the background and prints incoming messages to the console immediately.
    2. `RunInteractiveAsync`: Awaits `Console.In.ReadLineAsync()` to process user typing without blocking the socket read loop.

---

## 📌 Control Questions (1 to 7) & Comprehensive Answers

### 1. What is the difference between the listening socket and the sockets returned by accept? How many of each does your server have with five clients and the provider?
* **Difference:**
  * **Listening Socket (`listener`):** Bound to the server's local port (e.g. `0.0.0.0:5050`). It does not send or receive application data; its sole purpose is to listen in the `LISTEN` state for incoming TCP SYN connection handshakes.
  * **Accepted Sockets (`clientSocket`):** Created by the OS kernel upon completing the 3-way handshake (`accept()`). Each accepted socket is dedicated to a specific established connection (`ESTABLISHED`), bound to an ephemeral client port, and handles `send()` and `recv()` data transfer.
* **Socket Count with 5 clients and 1 provider:**
  * **1 listening socket** (`0.0.0.0:5050`)
  * **6 accepted sockets** (5 for the clients + 1 for the provider)
  * Total: **7 sockets** open on the server.

### 2. Why is one send not one receive? How does your protocol deal with it?
* **Why:**
  * TCP is a **byte-stream protocol**, not a message-based protocol. It provides a continuous stream of bytes without record boundaries.
  * TCP features **Nagle's algorithm**, segmentation, MSS, and socket buffering.
  * Multiple calls to `send()` can be merged into a single TCP packet (**coalescing/packing**).
  * A single large `send()` can be broken across multiple IP packets (**fragmentation**).
* **How our protocol deals with it:**
  * We implement explicit **framing** using a delimiter byte: newline `\n`.
  * `MessageFramer` accumulates raw bytes into an internal buffer and extracts full messages only when `\n` is encountered, parsing multiple concatenated frames in a loop and buffering partial frames until the rest arrives.

### 3. What does it mean when receive returns 0? And when it fails because the connection was reset?
* **Receive returns 0:**
  * Indicates **Graceful Close** (EOF).
  * The remote peer cleanly closed its sending stream by transmitting a TCP **FIN** packet (via `shutdown()` or `close()`).
* **Receive fails with Connection Reset (`SocketException` / `WSAECONNRESET` / `ECONNRESET`):**
  * Indicates **Abrupt Disconnect**.
  * The remote peer crashed, was killed by OS signal (`kill -9`), or closed the socket with unread data in its receive buffer, sending a TCP **RST** (Reset) flag.

### 4. Where in your server is a producer consumer pattern? Name the producers, the consumers and the queue between them.
* **Producers:** The **client connection handler threads** that receive and validate `ORDER_REQ` from clients.
* **Queue:** The thread-safe FIFO queue `BlockingCollection<OrderJob> _orderQueue`.
* **Consumers:** The **worker threads** (`Environment.ProcessorCount`) that consume `OrderJob` objects from the queue and simulate cooking.

### 5. What does it cost when a thread waits for a client? What would change with 1000 clients?
* **Cost:**
  * A dedicated OS thread waiting synchronously (blocking I/O) consumes:
    * **Memory:** $\approx 1\text{ MB}$ of virtual memory for thread stack.
    * **CPU:** Context switching overhead when the thread sleeps and wakes.
  * For 1000 clients with thread-per-client blocking I/O:
    * Would require **1000 OS threads** $\rightarrow \approx 1\text{ GB}$ of RAM allocated to thread stacks alone!
    * Severe context switching overhead degrades throughput.
* **Our Modern Asynchronous Solution:**
  * We use **non-blocking asynchronous I/O** (`Socket.ReceiveAsync`, `Socket.AcceptAsync`, `Task.Delay`).
  * Asynchronous tasks register callbacks with the OS kernel multiplexer (`epoll` on Linux, `IOCP` on Windows) and release the thread back to the thread pool while idle.
  * Serving 1000 idle clients costs almost zero CPU and negligible memory.

### 6. Explain step by step a race condition that could happen on your server without its locks.
* **Scenario:** Two clients ordering the last tea bag (`stock["tea"] = 1`).
  1. Thread 1 executes: `if (stock["tea"] >= 1)` $\rightarrow$ True.
  2. Thread 1 interrupted before subtraction.
  3. Thread 2 executes: `if (stock["tea"] >= 1)` $\rightarrow$ True.
  4. Thread 2 executes: `stock["tea"] = stock["tea"] - 1` $\rightarrow$ `stock["tea"] = 0`.
  5. Thread 2 accepts Order #2.
  6. Thread 1 resumes: `stock["tea"] = stock["tea"] - 1` $\rightarrow$ `stock["tea"] = -1`.
  7. Thread 1 accepts Order #1.
  8. Result: Physical stock is violated, negative inventory $(-1)$, business loss.

### 7. What identifies one TCP connection? How can five clients on the same machine all be connected to the same port of the server?
* **Identification:**
  * A TCP connection is uniquely identified by the **4-tuple**:
    $$\text{Connection ID} = (\text{Source IP}, \text{Source Port}, \text{Destination IP}, \text{Destination Port})$$
* **Why 5 clients on the same machine can connect to port 5050:**
  * Destination IP (`127.0.0.1`) and Destination Port (`5050`) are identical for all 5 clients.
  * However, each client is assigned a **unique ephemeral source port** by the operating system kernel (e.g. `127.0.0.1:51230`, `127.0.0.1:51231`, etc.).
  * Because the source port in the 4-tuple is distinct for each connection, the TCP stack demultiplexes incoming packets to their respective socket buffers without collision.

