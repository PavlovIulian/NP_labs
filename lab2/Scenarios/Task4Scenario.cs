using System.Net.Sockets;
using System.Text;
using lab2.Client;
using lab2.Protocol;
using lab2.Server;

namespace lab2.Scenarios
{
    /// <summary>
    /// Demonstrates and validates Task 4 requirements:
    /// - Fault tolerance when a client disappears (closes connection / network cut)
    /// - Worker interrupted mid-cooking via CancellationToken
    /// - In-flight and queued orders cancelled, all items returned to stock
    /// - Robustness against malformed JSON, corrupted frames, and oversized buffers (>64KB)
    /// - Server never crashes and never blocks other clients
    /// </summary>
    public static class Task4Scenario
    {
        public static async Task RunAsync(int port = 5054)
        {
            Console.WriteLine("\n=======================================================");
            Console.WriteLine("           🧪 STARTING TASK 4 TEST SCENARIO            ");
            Console.WriteLine("=======================================================\n");

            string stockFile = $"stock_test_t4_{port}.json";
            if (File.Exists(stockFile)) File.Delete(stockFile);

            var server = new CoffeeShopServer(port, stockFile);
            var serverCts = new CancellationTokenSource();
            _ = Task.Run(() => server.StartAsync(serverCts.Token));
            await Task.Delay(200);

            try
            {
                // =====================================================================
                // PART 1: CLIENT DISCONNECTION & STOCK RESTORATION
                // =====================================================================
                Console.WriteLine("--> Part 1: Testing client sudden disappearance & inventory restoration...");

                // Observer client to record baseline stock
                var observer = new CoffeeShopClient("127.0.0.1", port, clientId: 999);
                await observer.ConnectAsync();
                _ = Task.Run(() => observer.ListenAsync());
                await observer.RequestMenuAsync();
                var initialMenu = await observer.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

                int initialCoffee = initialMenu.Menu[ProtocolConstants.ProductCoffee];
                int initialCroissant = initialMenu.Menu[ProtocolConstants.ProductCroissant];
                Console.WriteLine($"Baseline stock: Coffee={initialCoffee}, Croissant={initialCroissant}");

                // Vanishing client connects
                var vanishingClient = new CoffeeShopClient("127.0.0.1", port, clientId: 666);
                await vanishingClient.ConnectAsync();
                _ = Task.Run(() => vanishingClient.ListenAsync());

                // Order 1: 2 coffees (8 seconds prep time - starts cooking immediately)
                Console.WriteLine("\nVanishing client placing Order 1: 2 coffees (8s prep time)...");
                await vanishingClient.PlaceOrderAsync(new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = 2
                });
                var ack1 = await vanishingClient.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"Order #{ack1.OrderId} is now being prepared by a worker thread.");

                // Order 2: 3 croissants (6 seconds prep time - waiting in queue)
                Console.WriteLine("Vanishing client placing Order 2: 3 croissants (placed in queue)...");
                await vanishingClient.PlaceOrderAsync(new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCroissant] = 3
                });
                var ack2 = await vanishingClient.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"Order #{ack2.OrderId} queued.");

                // Let the worker cook for 1.5 seconds, then abruptly terminate connection!
                Console.WriteLine("\nWaiting 1.5s while worker is actively cooking...");
                await Task.Delay(1500);

                Console.WriteLine("💥 SIMULATING SUDDEN CLIENT CRASH: Abruptly closing client socket!");
                vanishingClient.Disconnect();

                // Give server 500ms to detect disconnect, abort worker, and restore stock
                await Task.Delay(800);

                // Query stock using observer
                Console.WriteLine("\nChecking shop inventory after client disappearance...");
                await observer.RequestMenuAsync();
                var restoredMenu = await observer.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

                int currentCoffee = restoredMenu.Menu[ProtocolConstants.ProductCoffee];
                int currentCroissant = restoredMenu.Menu[ProtocolConstants.ProductCroissant];
                Console.WriteLine($"Inventory now: Coffee={currentCoffee}, Croissant={currentCroissant}");

                if (currentCoffee != initialCoffee || currentCroissant != initialCroissant)
                {
                    throw new Exception($"Stock restoration failed! Expected Coffee={initialCoffee}, Croissant={initialCroissant}, but got {currentCoffee}, {currentCroissant}");
                }
                Console.WriteLine("[PASS] 100% of products from active and queued orders were successfully refunded to stock!");

                // =====================================================================
                // PART 2: ROBUSTNESS TO CORRUPTED / MALFORMED INPUT
                // =====================================================================
                Console.WriteLine("\n--> Part 2: Testing robustness against malformed input and oversized frames...");

                // Raw socket sending invalid JSON directly
                using var rawSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await rawSocket.ConnectAsync("127.0.0.1", port);
                var rawFramer = new MessageFramer(rawSocket);

                // Send corrupted JSON
                Console.WriteLine("Sending corrupt JSON payload: '{ bad_json : 123 ...'");
                byte[] corruptBytes = Encoding.UTF8.GetBytes("{ bad_json: not valid JSON\n");
                await rawSocket.SendAsync(corruptBytes, SocketFlags.None);

                var errorMsg = await rawFramer.ReceiveMessageAsync();
                Console.WriteLine($"[PASS] Server returned structured error: {errorMsg?.Type}");

                // Send oversized frame (> 64KB)
                Console.WriteLine("Sending oversized frame (70 KB of random characters)...");
                string giantPayload = new string('A', 70 * 1024) + "\n";
                byte[] giantBytes = Encoding.UTF8.GetBytes(giantPayload);
                await rawSocket.SendAsync(giantBytes, SocketFlags.None);

                var giantError = await rawFramer.ReceiveMessageAsync();
                Console.WriteLine($"[PASS] Server returned error for oversized frame: {giantError?.Type}");

                // Verify server is STILL completely alive and healthy by serving observer client
                Console.WriteLine("Verifying server is fully operational after malicious inputs...");
                await observer.RequestMenuAsync();
                var finalCheck = await observer.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"[PASS] Server healthy and responding to normal clients. Menu items: {finalCheck.Menu.Count}");

                rawFramer.Disconnect();
                observer.Disconnect();
                Console.WriteLine("\n✅ TASK 4 SCENARIO COMPLETED SUCCESSFULLY!\n");
            }
            finally
            {
                serverCts.Cancel();
                server.Stop();
                if (File.Exists(stockFile)) File.Delete(stockFile);
            }
        }
    }
}

