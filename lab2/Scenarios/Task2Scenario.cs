using lab2.Client;
using lab2.Protocol;
using lab2.Server;

namespace lab2.Scenarios
{
    /// <summary>
    /// Demonstrates and validates Task 2 requirements:
    /// - Concurrent clients > CPU worker count
    /// - Clients can query menu or place new orders while waiting
    /// - Thread-safe shared inventory
    /// - Last Croissant Battle: prevents race conditions when multiple clients order the last item
    /// </summary>
    public static class Task2Scenario
    {
        public static async Task RunAsync(int port = 5052)
        {
            Console.WriteLine("\n=======================================================");
            Console.WriteLine("           🧪 STARTING TASK 2 TEST SCENARIO            ");
            Console.WriteLine("=======================================================\n");

            string stockFile = $"stock_test_t2_{port}.json";
            if (File.Exists(stockFile)) File.Delete(stockFile);

            var server = new CoffeeShopServer(port, stockFile);
            var serverCts = new CancellationTokenSource();
            _ = Task.Run(() => server.StartAsync(serverCts.Token));
            await Task.Delay(200);

            try
            {
                int workerCount = server.WorkerCount;
                int concurrentClients = workerCount + 4;
                Console.WriteLine($"--> System CPU Worker Count: {workerCount}");
                Console.WriteLine($"--> Spawning {concurrentClients} concurrent clients (more clients than workers)...\n");

                var clientTasks = new List<Task>();
                var clients = new List<CoffeeShopClient>();

                for (int i = 1; i <= concurrentClients; i++)
                {
                    int clientId = i;
                    var client = new CoffeeShopClient("127.0.0.1", port, clientId);
                    clients.Add(client);
                    await client.ConnectAsync();
                    _ = Task.Run(() => client.ListenAsync());

                    clientTasks.Add(Task.Run(async () =>
                    {
                        // Place an order: 1 croissant (2s prep time)
                        var myOrder = new Dictionary<string, int>
                        {
                            [ProtocolConstants.ProductCroissant] = 1
                        };
                        await client.PlaceOrderAsync(myOrder);
                        var ack = await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        Console.WriteLine($"[Client #{clientId}] Order #{ack.OrderId} accepted. Now querying menu while waiting...");

                        // Client queries menu while waiting for previous order to be prepared
                        await client.RequestMenuAsync();
                        var menu = await client.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

                        // Wait for order completion
                        var done = await client.OrderReadyTcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
                        Console.WriteLine($"[Client #{clientId}] Order #{done.OrderId} successfully finished!");
                    }));
                }

                await Task.WhenAll(clientTasks);
                Console.WriteLine($"\n[PASS] All {concurrentClients} concurrent clients served without deadlock or race condition.\n");

                // Disconnect test clients
                foreach (var c in clients) c.Disconnect();
                await Task.Delay(200);

                // =========================================================================
                // THE LAST CROISSANT BATTLE
                // =========================================================================
                Console.WriteLine("=======================================================");
                Console.WriteLine("        ⚔️ RUNNING THE LAST CROISSANT BATTLE ⚔️        ");
                Console.WriteLine("=======================================================");

                // We use a setup client to drain croissants until exactly 1 remains
                var setupClient = new CoffeeShopClient("127.0.0.1", port, clientId: 99);
                await setupClient.ConnectAsync();
                _ = Task.Run(() => setupClient.ListenAsync());
                await setupClient.RequestMenuAsync();
                var currentMenu = await setupClient.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

                int croissantsLeft = currentMenu.Menu[ProtocolConstants.ProductCroissant];
                Console.WriteLine($"Current croissant stock: {croissantsLeft}");

                if (croissantsLeft > 1)
                {
                    int toDrain = croissantsLeft - 1;
                    Console.WriteLine($"Draining {toDrain} croissants to leave exactly 1 croissant in stock...");
                    await setupClient.PlaceOrderAsync(new Dictionary<string, int>
                    {
                        [ProtocolConstants.ProductCroissant] = toDrain
                    });
                    await setupClient.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                }

                // Verify stock is now exactly 1
                await setupClient.RequestMenuAsync();
                var menuCheck = await setupClient.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                int finalCroissantCount = menuCheck.Menu[ProtocolConstants.ProductCroissant];
                Console.WriteLine($"Croissants left in stock right now: {finalCroissantCount}");

                if (finalCroissantCount != 1)
                {
                    throw new Exception($"Expected exactly 1 croissant, but found {finalCroissantCount}");
                }

                // Now spawn Client A and Client B waiting on a synchronized starting gate
                var runnerA = new CoffeeShopClient("127.0.0.1", port, clientId: 101);
                var runnerB = new CoffeeShopClient("127.0.0.1", port, clientId: 102);
                await runnerA.ConnectAsync();
                await runnerB.ConnectAsync();
                _ = Task.Run(() => runnerA.ListenAsync());
                _ = Task.Run(() => runnerB.ListenAsync());

                var startingGate = new TaskCompletionSource();
                OrderResponse? responseA = null;
                OrderResponse? responseB = null;

                var taskA = Task.Run(async () =>
                {
                    await startingGate.Task;
                    await runnerA.PlaceOrderAsync(new Dictionary<string, int> { [ProtocolConstants.ProductCroissant] = 1 });
                    responseA = await runnerA.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                });

                var taskB = Task.Run(async () =>
                {
                    await startingGate.Task;
                    await runnerB.PlaceOrderAsync(new Dictionary<string, int> { [ProtocolConstants.ProductCroissant] = 1 });
                    responseB = await runnerB.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                });

                await Task.Delay(100); // Allow both tasks to line up at starting gate
                Console.WriteLine("--> Releasing starting gate! Both clients fire order for last croissant simultaneously!");
                startingGate.SetResult();

                await Task.WhenAll(taskA, taskB);

                Console.WriteLine($"Result Client A (101): Success={responseA?.Success}, Msg={responseA?.Message}");
                Console.WriteLine($"Result Client B (102): Success={responseB?.Success}, Msg={responseB?.Message}");

                if (responseA == null || responseB == null)
                {
                    throw new Exception("Both clients must receive a response.");
                }

                // Check that EXACTLY ONE client got the croissant!
                bool exactlyOneWon = (responseA.Success && !responseB.Success) ||
                                     (!responseA.Success && responseB.Success);

                if (!exactlyOneWon)
                {
                    throw new Exception($"Race condition detected! Clients received success={responseA.Success}/{responseB.Success}");
                }

                // Verify stock is now 0
                await setupClient.RequestMenuAsync();
                var postBattleMenu = await setupClient.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                int remainingAfter = postBattleMenu.Menu[ProtocolConstants.ProductCroissant];
                Console.WriteLine($"Croissants remaining in stock after battle: {remainingAfter}");

                if (remainingAfter != 0)
                {
                    throw new Exception($"Expected 0 croissants remaining, got {remainingAfter}");
                }

                Console.WriteLine("\n[PASS] The Last Croissant Battle passed with 100% thread safety! Exactly one client acquired the item, one was refused, and stock is exactly 0.");
                Console.WriteLine("\n✅ TASK 2 SCENARIO COMPLETED SUCCESSFULLY!\n");

                runnerA.Disconnect();
                runnerB.Disconnect();
                setupClient.Disconnect();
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
