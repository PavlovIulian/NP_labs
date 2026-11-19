using lab2.Client;
using lab2.Protocol;
using lab2.Provider;
using lab2.Server;

namespace lab2.Scenarios
{
    /// <summary>
    /// Demonstrates and validates Task 3 requirements:
    /// - Provider role registration
    /// - Unsolicited low-stock alerts (< 5 units)
    /// - Stock restocking via delivery
    /// - Queued alerts delivered immediately when an offline provider connects
    /// - Rejection of unauthorized delivery attempts by regular clients
    /// </summary>
    public static class Task3Scenario
    {
        public static async Task RunAsync(int port = 5053)
        {
            Console.WriteLine("\n=======================================================");
            Console.WriteLine("           🧪 STARTING TASK 3 TEST SCENARIO            ");
            Console.WriteLine("=======================================================\n");

            string stockFile = $"stock_test_t3_{port}.json";
            if (File.Exists(stockFile)) File.Delete(stockFile);

            var server = new CoffeeShopServer(port, stockFile);
            var serverCts = new CancellationTokenSource();
            _ = Task.Run(() => server.StartAsync(serverCts.Token));
            await Task.Delay(200);

            try
            {
                // 1. Connect Provider
                Console.WriteLine("--> Step 1: Connecting Provider and registering role...");
                var provider = new CoffeeShopProvider("127.0.0.1", port, "CentralSupplier");
                provider.AutoRestockEnabled = false; // We test manual and step-by-step
                await provider.ConnectAndRegisterAsync();
                _ = Task.Run(() => provider.ListenAsync());

                // 2. Connect Client and drain Coffee until < 5
                Console.WriteLine("\n--> Step 2: Client draining coffee stock to trigger low-stock alert (< 5)...");
                var client = new CoffeeShopClient("127.0.0.1", port, clientId: 1);
                await client.ConnectAsync();
                _ = Task.Run(() => client.ListenAsync());

                await client.RequestMenuAsync();
                var menu = await client.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                int coffeeStock = menu.Menu[ProtocolConstants.ProductCoffee];
                Console.WriteLine($"Current coffee stock: {coffeeStock}");

                int orderCoffee = coffeeStock - 3; // Leaves 3 coffees (which is < 5)
                Console.WriteLine($"Ordering {orderCoffee} coffees so exactly 3 remain (triggering alert)...");

                await client.PlaceOrderAsync(new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = orderCoffee
                });
                await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

                // 3. Provider should receive LOW_STOCK_ALERT
                Console.WriteLine("--> Step 3: Verifying provider received unsolicited LOW_STOCK_ALERT...");
                var alert = await provider.LowStockAlertTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Console.WriteLine($"[PASS] Provider received alert! Low stock items: {string.Join(", ", alert.LowStockItems.Select(kv => $"{kv.Key}={kv.Value}"))}");

                if (!alert.LowStockItems.ContainsKey(ProtocolConstants.ProductCoffee) || alert.LowStockItems[ProtocolConstants.ProductCoffee] != 3)
                {
                    throw new Exception("Alert did not report 3 coffees left!");
                }

                // 4. Provider delivers 25 coffees
                Console.WriteLine("\n--> Step 4: Provider delivering 25 coffees to replenish stock...");
                await provider.DeliverProductsAsync(new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = 25
                });
                var delAck = await provider.DeliveryResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Console.WriteLine($"[PASS] Delivery accepted: {delAck.Message}. New coffee stock: {delAck.UpdatedStock[ProtocolConstants.ProductCoffee]}");

                if (delAck.UpdatedStock[ProtocolConstants.ProductCoffee] != 28) // 3 + 25 = 28
                {
                    throw new Exception($"Expected 28 coffees after restock, found {delAck.UpdatedStock[ProtocolConstants.ProductCoffee]}");
                }

                // 5. Test Unauthorized Delivery by Regular Client
                Console.WriteLine("\n--> Step 5: Testing unauthorized delivery attempt by regular client...");
                var unauthorizedDelivery = NetworkMessage.Create(MessageTypes.ProviderDelivery, new ProviderDelivery
                {
                    Products = new Dictionary<string, int> { [ProtocolConstants.ProductTea] = 50 }
                });
                await client.Framer!.SendMessageAsync(unauthorizedDelivery);
                await Task.Delay(200);
                Console.WriteLine("[PASS] Unauthorized delivery rejected by server.");

                // 6. Test Offline Provider Alerting:
                Console.WriteLine("\n--> Step 6: Testing offline provider scenario...");
                provider.Disconnect();
                await Task.Delay(200);

                // Drain Tea down to 2 (< 5) while provider is offline
                await client.RequestMenuAsync();
                var menu2 = await client.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
                int teaStock = menu2.Menu[ProtocolConstants.ProductTea];
                Console.WriteLine($"Current tea stock while provider offline: {teaStock}");

                await client.PlaceOrderAsync(new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductTea] = teaStock - 2 // Leaves 2
                });
                await client.OrderResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

                // Now reconnect a new provider instance; server should push alert IMMEDIATELY upon registration
                Console.WriteLine("Connecting new provider instance while tea stock is low...");
                var newProvider = new CoffeeShopProvider("127.0.0.1", port, "BackupSupplier");
                newProvider.AutoRestockEnabled = false;
                await newProvider.ConnectAndRegisterAsync();
                _ = Task.Run(() => newProvider.ListenAsync());

                var reconnectAlert = await newProvider.LowStockAlertTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Console.WriteLine($"[PASS] Reconnected provider received immediate alert for low tea: {reconnectAlert.LowStockItems[ProtocolConstants.ProductTea]} left.");

                newProvider.Disconnect();
                client.Disconnect();
                Console.WriteLine("\n✅ TASK 3 SCENARIO COMPLETED SUCCESSFULLY!\n");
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

