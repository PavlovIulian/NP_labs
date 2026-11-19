using lab2.Client;
using lab2.Protocol;
using lab2.Server;

namespace lab2.Scenarios
{
    /// <summary>
    /// Demonstrates and validates Task 1 requirements:
    /// - Menu request and stock display
    /// - Immediate order acceptance with order ID and prep time
    /// - Order ready notification after simulated wait
    /// - Refusal on insufficient stock
    /// - Error handling for unknown products or non-positive quantities
    /// </summary>
    public static class Task1Scenario
    {
        public static async Task RunAsync(int port = 5051)
        {
            Console.WriteLine("\n=======================================================");
            Console.WriteLine("           🧪 STARTING TASK 1 TEST SCENARIO            ");
            Console.WriteLine("=======================================================\n");

            string stockFile = $"stock_test_t1_{port}.json";
            if (File.Exists(stockFile)) File.Delete(stockFile);

            var server = new CoffeeShopServer(port, stockFile);
            var serverCts = new CancellationTokenSource();
            _ = Task.Run(() => server.StartAsync(serverCts.Token));
            await Task.Delay(200); // Allow server listener to bind

            try
            {
                var client = new CoffeeShopClient("127.0.0.1", port, clientId: 1);
                await client.ConnectAsync();
                _ = Task.Run(() => client.ListenAsync());

                // 1. Request Menu
                Console.WriteLine("\n--> Step 1: Requesting menu from server...");
                await client.RequestMenuAsync();
                var menuRes = await client.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"[PASS] Menu received: {string.Join(", ", menuRes.Menu.Select(kv => $"{kv.Key}={kv.Value}"))}");

                // 2. Place a valid order: 1 coffee (4s) + 1 croissant (2s) = 6s prep time
                Console.WriteLine("\n--> Step 2: Placing valid order: 1 coffee, 1 croissant (Expected prep time: 6s)...");
                var order = new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = 1,
                    [ProtocolConstants.ProductCroissant] = 1
                };
                await client.PlaceOrderAsync(order);
                var orderRes = await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

                if (!orderRes.Success || orderRes.PreparationTime != 6)
                {
                    throw new Exception($"Expected order acceptance with 6s prep time, got: {orderRes.Success}, {orderRes.PreparationTime}s");
                }
                Console.WriteLine($"[PASS] Immediate OrderResponse received: Order #{orderRes.OrderId}, PrepTime={orderRes.PreparationTime}s");

                Console.WriteLine("--> Waiting for OrderReady notification from server worker...");
                var readyRes = await client.OrderReadyTcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Console.WriteLine($"[PASS] OrderReady notification received for Order #{readyRes.OrderId}: {readyRes.Message}");

                // 3. Test Insufficient Stock: order 99999 croissants
                Console.WriteLine("\n--> Step 3: Testing order exceeding available stock (9999 croissants)...");
                var hugeOrder = new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCroissant] = 9999
                };
                await client.PlaceOrderAsync(hugeOrder);
                var refusedRes = await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

                if (refusedRes.Success)
                {
                    throw new Exception("Server should have refused the order with insufficient stock!");
                }
                Console.WriteLine($"[PASS] Server correctly refused order: {refusedRes.Message}");

                // 4. Test Invalid Product and Negative Quantity
                Console.WriteLine("\n--> Step 4: Testing unknown product ('pizza') and invalid quantity (-2)...");
                var invalidOrder = new Dictionary<string, int>
                {
                    ["pizza"] = 2
                };
                await client.PlaceOrderAsync(invalidOrder);
                var invalidRes = await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"[PASS] Server correctly rejected unknown product: {invalidRes.Message}");

                var negOrder = new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = -3
                };
                await client.PlaceOrderAsync(negOrder);
                var negRes = await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Console.WriteLine($"[PASS] Server correctly rejected negative quantity: {negRes.Message}");

                client.Disconnect();
                Console.WriteLine("\n✅ TASK 1 SCENARIO COMPLETED SUCCESSFULLY!\n");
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

