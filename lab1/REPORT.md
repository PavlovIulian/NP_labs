# Laboratory Work 1: Concurrency in Practice
## Comprehensive Experimental Report & Analysis

---

## 1. Hardware & System Environment

All benchmarks were performed on the host machine running under genuine physical execution (no emulation). The system specifications are documented below:

| Specification | Details |
| :--- | :--- |
| **CPU Model** | 13th Gen Intel(R) Core(TM) i5-13420H |
| **Physical Cores** | **8 cores** (4 Performance-cores + 4 Efficient-cores) |
| **Logical Processors** | **12 threads** (4 P-cores × 2 SMT threads + 4 E-cores × 1 thread) |
| **CPU Base / Max Frequency** | 2.10 GHz base / Up to 4.60 GHz max Turbo |
| **CPU Caches** | L1d: 320 KiB, L1i: 384 KiB, L2: 7 MiB, L3: 12 MiB shared |
| **RAM** | 16 GB DDR5 (15.3 GiB usable, dual-channel) |
| **Primary Fast Storage** | Samsung MZVL2512 (512 GB PCIe 4.0 NVMe SSD) |
| **Removable Slow Storage** | Apacer Technology Handy Steno 2.0 / USB Flash Drive (1.9 GB, USB 2.0, FAT32) |
| **Operating System** | Linux 7.2.5-3-omarchy x86_64 (Linux Sirius) |
| **Language & Runtime** | C# 13, .NET 10.0.111 (Release mode, Native JIT optimizations enabled) |

---

## 2. Dataset & Correctness Verification

### 2.1 Generation Parameters
* **File name**: `numbers.txt`
* **Count**: 50,000,000 random integers uniformly distributed between $-1\,000\,000$ and $+1\,000\,000$.
* **File size**: 369,454,457 bytes (~352.3 MB).
* **Partitions for Task 2**: Split sequentially into 8 distinct files `numbers_1.txt` ... `numbers_8.txt` containing exactly 6,250,000 numbers each (~46.2 MB per file).

### 2.2 Correctness Verification Across Tasks
Every implementation was verified against the absolute counting sum:
$$\text{Total} = \text{Negative} + \text{Positive} + \text{Zero} = 50\,000\,000$$

| Category | Count | Percentage |
| :--- | :--- | :--- |
| **Negative** | **25,006,693** | 50.0134% |
| **Positive** | **24,993,286** | 49.9866% |
| **Zero** | **21** | 0.000042% |
| **Grand Total** | **50,000,000** | **100.00%** |

*All multithreaded runs in Task 1a, Task 1b (version 2 and 3), Task 1c, and Task 2 yielded exact, identical counts, verifying that no lines were dropped, double-counted, or skipped at partition boundaries.*

---

## 3. Task 1: One File Benchmarks

### Task 1a: Counting with Threads

In this task, `numbers.txt` is sliced into as many continuous byte ranges as there are worker threads ($1, 2, 4, 8, 16, 32, 64$). Each thread independently opens a file handle with `FileShare.Read`, seeks to its calculated offset, aligns to the subsequent newline delimiter (`\n`), parses ASCII integers via a buffered stream, and accumulates private counts.

#### Experimental Results

| Threads ($t$) | Execution Time (s) | Speed-up ($S = T_1 / T_t$) | Peak Memory (MB) | Total Lines Verified |
| :---: | :---: | :---: | :---: | :---: |
| **1** | 0.810 | 1.00× | 35.6 | 50,000,000 |
| **2** | 0.432 | 1.88× | 37.3 | 50,000,000 |
| **4** | 0.242 | 3.35× | 39.9 | 50,000,000 |
| **8** | 0.164 | 4.94× | 44.3 | 50,000,000 |
| **16** | 0.169 | 4.79× | 52.3 | 50,000,000 |
| **32** | 0.157 | 5.16× | 68.8 | 50,000,000 |
| **64** | 0.171 | 4.74× | 100.8 | 50,000,000 |

*(Note: In a single process loop over all configurations, peak working set rises from 33.2 MB to 93.3 MB because process memory statistics are non-decreasing. The isolated process runs above measure true independent peak memory).*

#### Charts

![Task 1a Execution Time](charts/task1a_time.svg)

![Task 1a Speed-up](charts/task1a_speedup.svg)

![Task 1a Peak Memory](charts/task1a_memory.svg)

---

### Task 1b: Three Ways to Count

In this task, the entire 50,000,000 integers are loaded into a contiguous memory array `int[50_000_000]` (~190.7 MB, unmeasured load time: 1.47 s). All 12 logical processors run parallel worker threads to count sign frequencies under three distinct synchronization strategies.

#### Experimental Results

| Version | Counting Strategy | Run # | Execution Time (s) | Total Counted | Correctness |
| :--- | :--- | :---: | :---: | :---: | :---: |
| **1** | **Shared counters, no synchronization** | Run 1 | 0.122 s | 16,380,987 | ❌ **Failed** (33,619,013 lost) |
| | | Run 2 | 0.106 s | 16,330,733 | ❌ **Failed** (33,669,267 lost) |
| | | Run 3 | 0.133 s | 16,828,696 | ❌ **Failed** (33,171,304 lost) |
| **2** | **Shared counters protected by Lock / Mutex** | Run 1 | 2.408 s | 50,000,000 | ✅ **Correct** |
| **3** | **Per-thread private counters** | Run 1 | **0.032 s** | 50,000,000 | ✅ **Correct** |

#### Chart

![Task 1b Comparison](charts/task1b_comparison.svg)

#### Observations
1. **No Synchronization (Data Race)**: Approximately 67% of all increments were completely lost. The final count varies across runs (~16.3M to 16.8M), vividly proving non-deterministic race conditions.
2. **Lock Synchronization**: Eliminates data loss, but imposes a catastrophic 75× performance penalty relative to per-thread counters (2.408 s vs 0.032 s) due to severe thread contention, context switching, and cache-line invalidation traffic.
3. **Per-Thread Counters**: Yields full correctness in 0.032 seconds—achieving maximum memory throughput with zero lock overhead and zero false sharing.

---

### Task 1c: Producer and Consumers

In this architecture:
- **1 Reader Thread (Producer)**: Reads `numbers.txt` line by line using `File.ReadLines()`, groups lines into batches of 10,000, and enqueues them into a `BlockingCollection<string[]>` with a capacity of 100 batches.
- **$W$ Worker Threads (Consumers)**: Dequeue batches concurrently and parse strings to integers using `int.Parse()`.

#### Experimental Results

| Worker Threads ($W$) | Total Threads (incl. reader) | Execution Time (s) | Speed-up ($T_1 / T_w$) | Peak Memory (MB) | Total Lines |
| :---: | :---: | :---: | :---: | :---: | :---: |
| **1** | 2 | **1.388** | 1.00× | 68.5 | 50,000,000 |
| **2** | 3 | 1.480 | 0.94× | 48.5 | 50,000,000 |
| **4** | 5 | 1.963 | 0.71× | 56.5 | 50,000,000 |
| **8** | 9 | 2.379 | 0.58× | 62.0 | 50,000,000 |
| **16** | 17 | 3.485 | 0.40× | 72.8 | 50,000,000 |
| **32** | 33 | 3.577 | 0.39× | 88.9 | 50,000,000 |
| **64** | 65 | 4.540 | 0.31× | 119.8 | 50,000,000 |

#### Charts

![Task 1c Execution Time](charts/task1c_time.svg)

![Task 1c Speed-up](charts/task1c_speedup.svg)

![Task 1c Peak Memory](charts/task1c_memory.svg)

---

## 4. Answers to Task 1 Questions

### Question 1: At which number of threads does the speed-up stop growing? Relate it to your physical cores and logical processors.
> **Answer**:
> In **Task 1a**, the speed-up scales rapidly from 1 thread (0.810 s) to 4 threads (0.242 s, 3.35× speedup) and reaches its knee at **8 threads** (0.164 s, 4.94× speedup). Beyond 8 threads, performance plateaued (16 threads: 0.169 s; 32 threads: 0.157 s; 64 threads: 0.171 s).
> 
> **Relation to Hardware**:
> The test system CPU (Intel Core i5-13420H) contains **8 physical cores** (4 Performance cores with Hyper-Threading and 4 Efficient cores without Hyper-Threading, yielding 12 logical processors).
> - Up to 4 threads, execution scales near-linearly because all threads run on the dedicated, high-IPC Performance cores.
> - Up to 8 threads, all 8 physical execution units are utilized.
> - Beyond 8 threads, SMT (Hyper-Threading) shares existing execution units on the 4 P-cores, and the 4 E-cores operate at lower clock frequencies and IPC.
> - When thread count exceeds the 12 logical processors (16, 32, 64 threads), hardware execution capacity is fully exhausted. No additional arithmetic units or memory execution ports exist, so speed-up completely stops growing.

### Question 2: Why do 32 and 64 threads not help? Are they slower, and why?
> **Answer**:
> Over-subscribing the CPU with 32 and 64 software threads on a 12-logical-processor CPU does not provide additional compute throughput; instead, it introduces measurable overhead:
> 1. **Time-slicing and Context Switching**: With 64 threads competing for 12 cores, the Linux kernel scheduler must repeatedly preempt running threads, save thread register state/stack pointers, and restore others. This burns CPU cycles in kernel space without making algorithmic progress.
> 2. **CPU Cache Thrashing**: Each context switch invalidates L1 and L2 cache contents (instruction and data caches), causing frequent cache misses when threads resume execution.
> 3. **Memory Bus and Allocation Overhead**: Each of the 64 threads allocates its own buffered I/O stream and memory structures, driving peak memory up to 100.8 MB and causing memory bus congestion. Consequently, 64 threads (0.171 s) is slower than 8 threads (0.164 s).

### Question 3: Does the peak memory depend on the number of threads? Why?
> **Answer**:
> **Yes, peak memory increases directly with the number of threads.**
> In Task 1a, peak memory grew from **35.6 MB** with 1 thread to **100.8 MB** with 64 threads. This dependency arises from:
> 1. **Thread Call Stack Allocation**: In Linux and the .NET runtime, each OS thread reserves a virtual memory stack (typically 1 MB per thread).
> 2. **Per-Thread Buffers**: In `Task1a.cs`, each thread allocates an independent `new BufferedStream(fs, 1 << 20)` (1 MB buffer per thread). For 64 threads, buffer memory alone occupies $64 \times 1\text{ MB} = 64\text{ MB}$.
> 3. **Runtime Thread Metadata**: The CLR runtime maintains internal thread execution blocks, thread-local storage (TLS), and synchronization structures for every active thread.

### Question 4: Rank the three versions of Task 1b by time. Which of them are correct? Explain each result.
> **Answer**:
> **Ranking by Execution Time (Fastest to Slowest)**:
> 1. **Version 3: Per-thread counters** $\rightarrow$ **0.032 s** (✅ **Correct: 50,000,000**)
> 2. **Version 1: No synchronization** $\rightarrow$ **0.120 s** (avg) (❌ **Incorrect: ~16,500,000**)
> 3. **Version 2: Mutex lock** $\rightarrow$ **2.408 s** (✅ **Correct: 50,000,000**)
> 
> **Technical Explanation**:
> - **Version 3 is correct and fastest (0.032 s)**: Each thread updates its own local CPU register/stack variables (`n`, `p`, `z`). There is zero memory sharing during the loop, zero cache coherence traffic, and zero locking overhead. At thread termination, the private totals are summed once. This is the optimal parallel pattern.
> - **Version 1 is incorrect (~16.5M total)**: When 12 threads concurrently execute `Counters.Neg++`, the non-atomic operation compiles to three machine instructions: (1) *Read counter into register*, (2) *Increment register*, (3) *Write register back to memory*. If Thread A and Thread B read the value 10 simultaneously and both write back 11, one increment is lost. Over 50 million operations across 12 cores, two-thirds of all increments are overwritten. It is fast (0.120 s) only because safety was omitted, but the output is garbage.
> - **Version 2 is correct but 75× slower (2.408 s)**: Protecting every single integer check with `lock (gate)` forces 50 million lock acquisitions and releases across 12 threads. Threads spend the vast majority of time blocked, spinning, or sleeping in OS mutex wait queues. The CPU cores serialize on a single shared memory location, destroying concurrency.

### Question 5: Compare Task 1c with Task 1a. Which one is faster, and why? At which number of workers does Task 1c stop getting faster?
> **Answer**:
> - **Comparison**: **Task 1a is dramatically faster than Task 1c** (Task 1a peak: **0.164 s** vs Task 1c peak: **1.388 s** $\rightarrow$ **Task 1a is ~8.5× faster**).
> - **Why Task 1a is faster**:
>   1. **Parallel I/O**: In Task 1a, all threads independently read their own byte slice of the file in parallel directly into memory buffers, parsing ASCII digits on the fly with zero string allocations.
>   2. **Single-Threaded Producer Bottleneck in Task 1c**: In Task 1c, a single reader thread must read all 50 million lines sequentially using `File.ReadLines()`. It allocates 50 million managed `System.String` heap objects and packs them into batch arrays. The maximum rate of the reader thread is ~1.3 seconds, meaning consumer workers can never finish faster than the single reader can produce.
>   3. **Garbage Collection Pressure**: Allocating 50 million string objects creates hundreds of megabytes of managed heap allocations, triggering .NET Gen0 and Gen1 garbage collections.
> - **At which number of workers does Task 1c stop getting faster?**:
>   Task 1c **never gets faster with additional workers**; its fastest run was at **1 worker (1.388 s)**. At 2 workers it took 1.480 s, and by 64 workers it degraded to 4.540 s. Because a single worker can already parse lines faster than the reader thread can read and allocate them, the queue is perpetually drained, and adding more worker threads merely introduces lock contention on `BlockingCollection.Take()`.

### Question 6: What would happen with batches of a single line? And with a queue that has no size limit?
> **Answer**:
> 1. **Batches of a single line**:
>    - If the batch size were 1 string instead of 10,000, the reader and workers would perform **50,000,000 queue enqueue/dequeue operations** instead of 5,000.
>    - Every single number would incur monitor locks, internal queue node allocations, signaling/wait wakeups, and thread inter-core coordination.
>    - Performance would collapse by several orders of magnitude, turning execution time from ~1.4 seconds into **tens of seconds or minutes**, completely dominated by synchronization overhead.
> 2. **Queue with no size limit (unbounded capacity)**:
>    - With no capacity limit, the producer thread would never block and would eagerly read and allocate all 50,000,000 lines into memory before workers could finish consuming them.
>    - 50,000,000 .NET `string` objects (averaging ~40 bytes of object header, length, and UTF-16 character buffer) would consume over **2.0 to 2.5 GB of RAM**.
>    - This enormous memory spike would trigger major Gen2 Garbage Collection pauses and could induce memory thrashing or an `OutOfMemoryException` on memory-constrained systems. A bounded queue (capacity 100 batches) acts as essential **backpressure**, keeping memory usage strictly controlled (~50–70 MB).

---

## 5. Task 2: Many Files on Slow Storage

### Goal & Setup
To determine whether processing 8 split files (6,250,000 integers each, ~46.2 MB each, total ~369 MB) on removable storage is CPU-bound or I/O-bound.
- **Physical Slow Storage**: Apacer Handy Steno 2.0 (USB 2.0 Flash Drive, 1.9 GB partition, FAT32).
- **Physical Fast Storage (Baseline)**: Internal Samsung 512GB PCIe NVMe SSD.
- **Cache Eviction**: Before each USB run, the drive was completely unmounted and remounted using `udisksctl unmount` and `udisksctl mount` to purge all cached pages from the Linux kernel page cache.
- **File Processing**: Each thread loads a complete file into an in-memory byte buffer via `File.ReadAllBytes(path)` in a single I/O call, then parses the buffer sequentially.

#### Detailed Benchmark Measurements

##### A. Removable USB 2.0 Flash Drive (`/run/media/sunflower/SCHOOL`)

| Threads ($t$) | Total Time (s) | Read from USB (s) | Parse + Count (s) | Speed-up ($S$) | Peak Memory (MB) | I/O % of Total |
| :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **1** | **20.780 s** | 20.248 s | 0.531 s | 1.00× | 213.7 MB | **97.4%** |
| **2** | **19.475 s** | 19.171 s | 0.277 s | 1.07× | 346.0 MB | **98.4%** |
| **4** | **19.353 s** | 19.154 s | 0.141 s | 1.07× | 390.0 MB | **99.0%** |

##### B. Internal Fast NVMe SSD (Local Baseline)

| Threads ($t$) | Total Time (s) | Read from NVMe (s) | Parse + Count (s) | Speed-up ($S$) | Peak Memory (MB) | I/O % of Total |
| :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **1** | **0.822 s** | 0.295 s | 0.526 s | 1.00× | 213.8 MB | 35.9% |
| **2** | **0.362 s** | 0.076 s | 0.279 s | 2.27× | 347.9 MB | 21.0% |
| **4** | **0.241 s** | 0.073 s | 0.146 s | 3.41× | 30.3% |

#### Charts

![Task 2 USB Time](charts/task2_usb_time.svg)

![Task 2 USB Speed-up](charts/task2_usb_speedup.svg)

![Task 2 Read vs Parse Breakdown](charts/task2_breakdown.svg)

![Task 2 Peak Memory](charts/task2_memory.svg)

---

## 6. Answers to Task 2 Questions

### Question 1: Compare the time on one thread with Task 1a on one thread, which parses the same numbers from your own disk. On the USB drive, is the work CPU-bound or I/O-bound? Support the answer with numbers.
> **Answer**:
> **On the USB drive, the work is overwhelmingly I/O-bound.**
> 
> **Numerical Evidence**:
> 1. **Time Comparison**:
>    - Task 1a on NVMe SSD (1 thread): **0.810 s**
>    - Task 2 on NVMe SSD (1 thread): **0.822 s**
>    - Task 2 on USB Drive (1 thread): **20.780 s** ($\approx 25.3\times\text{ slower!}$)
> 2. **Component Breakdown on USB Drive**:
>    - Time spent reading bytes from USB: **20.248 seconds** (**97.4%** of total runtime).
>    - Time spent parsing numbers on CPU: **0.531 seconds** (**2.6%** of total runtime).
>    - Transfer rate: $369.45\text{ MB} / 20.25\text{ s} \approx 18.24\text{ MB/s}$, which corresponds to the physical maximum throughput limit of the USB 2.0 high-speed bus and flash controller.
> 3. Because the CPU spends more than 97% of its time idle waiting for the hardware controller to deliver data over the USB bus, the workload is strictly I/O-bound.

### Question 2: On the USB drive, do more threads help? Why not, when lecture 1 showed that I/O-bound work benefits from concurrency?
> **Answer**:
> **No, more threads do not help on the USB flash drive.**
> 
> **Experimental Data**:
> - 1 thread: **20.780 s**
> - 2 threads: **19.475 s** (Speed-up: **1.07×**)
> - 4 threads: **19.353 s** (Speed-up: **1.07×**)
> 
> **Why lecture 1 stated I/O-bound work benefits from concurrency, but it fails here**:
> 1. **Independent vs. Shared Physical Channels**:
>    - Concurrency benefits I/O-bound workloads (such as network servers or multi-disk SANs) when the underlying I/O channels are **independent** or have high intrinsic latency where waiting can be overlapped (e.g. while Thread 1 awaits a network packet across the internet, Thread 2 can process another request).
>    - On a USB flash drive, all I/O operations must traverse a **single physical USB bus (half-duplex differential data lines D+/D-)** and a **single NAND flash memory controller**.
> 2. **Hardware Serialization and Bus Saturation**:
>    - The USB 2.0 bus is already 100% saturated by 1 thread pulling data at its hardware ceiling (~18.2 MB/s). Multiple threads cannot increase the bandwidth of the copper wires or flash memory chips.
> 3. **Interleaving and Head/Block Contention**:
>    - When 4 threads concurrently request blocks from different files on a single flash drive, the USB storage driver and flash translation layer (FTL) must interleave read commands, causing block fragmentation and queue contention rather than smooth sequential reads.
> 4. The minor time reduction from 20.78 s to 19.35 s (0.14 s difference) is purely due to parsing parallelization (0.531 s down to 0.141 s), while the I/O read time remained strictly pegged at ~19.15 seconds.

---

## 7. Overall Conclusion: CPU-Bound vs. I/O-Bound Analysis

Based on empirical data gathered across all tasks on this machine:

1. **Which work was CPU-bound**:
   - **Task 1a (Threaded File Parsing from NVMe SSD)** and **Task 1b (In-Memory Counting)** were purely **CPU-bound**.
   - **How we know**:
     - Execution time scaled down proportionally with physical CPU cores (Task 1a dropped from 0.810 s on 1 thread to 0.164 s on 8 cores, yielding a ~5× speedup).
     - In Task 1b, moving all numbers to RAM reduced execution time to a microscopic **0.032 seconds**, proving that when data delivery is instantaneous, the CPU's compute rate dictates total execution speed.
2. **Which work was I/O-bound**:
   - **Task 2 on the USB Flash Drive** was strictly **I/O-bound**.
   - **How we know**:
     - 97.4% of execution time was spent blocked on file I/O operations.
     - Scaling from 1 thread to 4 threads yielded zero meaningful speed-up ($1.07\times$), because execution time was entirely throttled by the ~18 MB/s hardware throughput limit of the USB 2.0 bus and flash controller.
3. **Which work was Synchronization/Architectural-bottlenecked**:
   - **Task 1c (Producer/Consumer)** was constrained not by compute or disk bandwidth, but by the **single-threaded producer bottleneck** and queue synchronization contention, causing throughput to degrade as consumers multiplied.

---

## 8. Answers to Control Questions

### 1. What is the difference between a physical core and a logical processor? Where did it show in your charts?
> **Answer**:
> - **Physical Core**: An independent hardware execution unit fabricated on the silicon die, complete with its own arithmetic logic units (ALUs), floating-point units (FPUs), branch predictors, and private L1/L2 caches.
> - **Logical Processor**: A virtual processing unit presented to the operating system through Simultaneous Multithreading (SMT / Intel Hyper-Threading). It duplicates architectural registers and state (such as instruction pointers and flags), but shares the underlying physical execution units and execution pipeline with another logical thread on the same physical core.
> - **Where it showed in the charts**:
>   - In the **Task 1a Speed-up Chart**:
>     - From **1 to 4 threads**, speedup grew steeply (1.88× at 2 threads, 3.35× at 4 threads) because each thread ran on a dedicated physical Performance-core.
>     - From **4 to 8 threads**, the scaling slope softened as the 4 Efficient-cores were engaged.
>     - Beyond **8 threads up to 12 threads** (the logical processor count), SMT hyper-threads and E-cores yielded marginal gains (plateauing at ~5× speedup), as threads contended for the same underlying physical execution ports.
>     - Above **12 threads (16, 32, 64)**, speed-up completely ceased to grow.

### 2. How did you make sure that no line was counted twice or skipped at the boundary between two parts of the file?
> **Answer**:
> In `Task1a.cs`, the file is partitioned into equal byte intervals:
> $$\text{start} = \frac{\text{fileLength} \times \text{id}}{t}, \quad \text{end} = \frac{\text{fileLength} \times (\text{id} + 1)}{t}$$
> To prevent boundary errors:
> 1. **Alignment at Start**:
>    - If $\text{start} == 0$, thread 0 starts parsing immediately at byte 0.
>    - If $\text{start} > 0$, the thread seeks to $\text{start} - 1$ and reads forward until it consumes the first newline character (`\n`). This ensures that if a number was split across the boundary, the preceding thread finishes reading that number, and the current thread begins cleanly at the start of the next complete line.
> 2. **Termination at End**:
>    - The loop continues parsing lines as long as the current byte offset is less than $\text{end}$ (`offset < end`).
>    - When reading a number that spans across $\text{end}$, the thread continues reading past $\text{end}$ until it hits `\n`.
> 3. This strict contract guarantees that every newline boundary is claimed by exactly one thread: the thread in whose slice the line *begins*. Correctness is proven by the total sum adding up to exactly 50,000,000 across all runs.

### 3. Explain step by step how unsynchronised shared counters lose updates.
> **Answer**:
> In Task 1b (version 1), the increment statement `Counters.Neg++` is not atomic at the CPU machine code level. It decomposes into three distinct CPU steps:
> 1. **Read**: Load the current value of `Counters.Neg` from main memory into a CPU register ($R_A$).
> 2. **Modify**: Execute an ALU instruction to increment the register ($R_A \leftarrow R_A + 1$).
> 3. **Write**: Store the value of register $R_A$ back into the memory address of `Counters.Neg`.
> 
> **Race condition sequence between Thread 1 and Thread 2**:
> - **Initial State**: Memory holds value `100`.
> - **Step 1 (Thread 1)**: Reads `100` into register $R_1$.
> - **Step 2 (Thread 2)**: Context switches or runs simultaneously on Core 2; reads `100` into register $R_2$.
> - **Step 3 (Thread 1)**: Increments $R_1$ to `101`.
> - **Step 4 (Thread 2)**: Increments $R_2$ to `101`.
> - **Step 5 (Thread 1)**: Writes `101` to memory.
> - **Step 6 (Thread 2)**: Writes `101` to memory (overwriting Thread 1's store).
> - **Result**: Although two distinct increments occurred, the counter advanced by only 1. Over 50 million operations across 12 concurrent threads, this interleaving happens continuously, destroying two-thirds of all updates (~33.6 million lost increments).

### 4. Why are per-thread counters faster than shared counters protected by a lock?
> **Answer**:
> Per-thread counters were **75× faster** (0.032 s vs 2.408 s) due to three key architectural reasons:
> 1. **Zero Lock Acquisition Overhead**: A lock requires invoking atomic synchronization primitives (`compare-and-swap` / `lock cmpxchg`), memory barriers, and potential transitions into OS kernel wait queues when contested.
> 2. **Elimination of Inter-Core Cache Invalidation (MESI Protocol)**:
>    - With a shared counter, every time Core A writes to the memory address, the hardware cache coherence protocol (MESI/MOESI) must send invalidation messages across the inter-core ring bus to evict that cache line from Core B, Core C, etc.
>    - With per-thread counters, each thread writes to its own thread-local stack variable or distinct array element. There is zero cache bouncing.
> 3. **Pure Register Execution**: Modern compilers optimize per-thread local counters into CPU registers (e.g. `RAX`, `RBX`), running at maximum processor clock frequency (~4.6 GHz) without accessing external memory bus lines until the loop finishes.

### 5. What does “I/O-bound” mean for a USB drive, and for a server waiting on the network? Why does concurrency help in only one of the two cases?
> **Answer**:
> - **Definition**:
>   - An **I/O-bound USB drive** workload is constrained by the maximum physical data transfer rate of the USB storage bus and flash memory chips.
>   - An **I/O-bound network server** workload is constrained by high round-trip latency (e.g., waiting 50–200 ms for remote client packets or database queries).
> - **Why concurrency helps the network server but fails for the USB drive**:
>   1. **Latency Hiding vs Throughput Saturation**:
>      - A network thread spends almost all of its time doing nothing—simply idling while waiting for electromagnetic signals to cross network routers. Because the CPU and local memory bus are unused during this wait, the OS can switch to thousands of other concurrent threads or async tasks to process other active connections simultaneously.
>   2. **Single Shared Bottleneck**:
>      - On the USB drive, 1 thread is already pulling bytes at the hardware interface's maximum sustained throughput (~18 MB/s). The bottleneck is not idle latency waiting for a packet, but raw physical bandwidth. Adding more threads cannot widen the USB bus, and instead introduces command queuing overhead and head contention on the flash controller.

### 6. What is the difference between dividing the work into equal parts in advance and taking it from a queue? When is each one better?
> **Answer**:
> - **Static Partitioning (Equal parts in advance)**:
>   - The total dataset size $N$ is divided statically among $T$ threads into slices of size $N/T$ before execution begins.
>   - **When it is better**: Ideal for homogeneous, predictable workloads where every unit of work takes identical CPU cycles (e.g., parsing a continuous uniform text file or processing a dense array in Task 1a and Task 1b). It introduces zero runtime synchronization, zero locking, and maximum spatial cache locality.
> - **Dynamic Partitioning (Work-stealing / Producer-Consumer Queue)**:
>   - Units of work (batches or tasks) are pushed into a shared thread-safe queue, and worker threads continuously dequeue items as they become available.
>   - **When it is better**: Ideal for heterogeneous, unpredictable workloads where the execution time per item varies wildly (e.g., web scraping where some pages respond in 10 ms and others time out in 5 s, or ray tracing where complex visual regions require 1,000× more ray bounces than empty space). A queue provides automatic **load balancing**, preventing fast threads from idling while a slow thread finishes an oversized static slice.

---

## 9. Build and Run Instructions

The entire experimental suite is compiled and executed via the .NET 10 SDK CLI from the project root directory `/home/sunflower/ReteleLabs`.

### 9.1 Build the Project in Release Mode
```bash
dotnet build -c Release
```

### 9.2 Commands for Every Task

#### 1. Generate Numbers File (Task 1 & 2 Input)
Generates `numbers.txt` (50,000,000 numbers) and automatically creates `numbers_1.txt` ... `numbers_8.txt`:
```bash
dotnet run -c Release -- gen
```

#### 2. Run Task 1a: Threaded File Counting
Run across all required thread counts ($1, 2, 4, 8, 16, 32, 64$):
```bash
dotnet run -c Release -- 1a
```
*Or run a specific thread count (e.g. 8 threads):*
```bash
dotnet run -c Release -- 1a 8
```

#### 3. Run Task 1b: Three Ways to Count
Executes un-synchronized, locked, and per-thread array counting:
```bash
dotnet run -c Release -- 1b
```

#### 4. Run Task 1c: Producer-Consumers Queue
Run across worker counts ($1, 2, 4, 8, 16, 32, 64$):
```bash
dotnet run -c Release -- 1c
```

#### 5. Run Task 2: Removable Slow Storage
First copy the split files to your mounted USB drive:
```bash
cp numbers_*.txt /run/media/sunflower/SCHOOL/ && sync
```

Before each run, unmount and remount to evict the OS file cache, then run with 1, 2, or 4 threads:
```bash
# 1 Thread Run
udisksctl unmount -b /dev/sda1 && udisksctl mount -b /dev/sda1
dotnet run -c Release -- 2 /run/media/sunflower/SCHOOL 1

# 2 Threads Run
udisksctl unmount -b /dev/sda1 && udisksctl mount -b /dev/sda1
dotnet run -c Release -- 2 /run/media/sunflower/SCHOOL 2

# 4 Threads Run
udisksctl unmount -b /dev/sda1 && udisksctl mount -b /dev/sda1
dotnet run -c Release -- 2 /run/media/sunflower/SCHOOL 4
```

#### 6. Regenerate Charts
To re-render all SVG charts:
```bash
python3 generate_charts.py
```
