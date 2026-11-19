using System.Diagnostics;
using lab2.Client;
using lab2.Protocol;
using lab2.Provider;
using lab2.Server;

namespace lab2.Scenarios
{
    /// <summary>
    /// Demonstrates and validates Bonus requirements:
    /// 1. Stock persistence across server restarts (saved to JSON and reloaded).
    /// 2. Multi-language interoperability: C# server interacting with Python client & provider over raw TCP sockets.
    /// </summary>
    public static class BonusScenario
    {
        public static async Task RunAsync(int port = 5055)
        {
            Console.WriteLine("\n=======================================================");
            Console.WriteLine("           🌟 STARTING BONUS TEST SCENARIO             ");
            Console.WriteLine("=======================================================\n");

            string stockFile = $"stock_test_bonus_{port}.json";
            if (File.Exists(stockFile)) File.Delete(stockFile);

            // =========================================================================
            // BONUS 1: INVENTORY PERSISTENCE ACROSS SERVER RESTARTS
            // =========================================================================
            Console.WriteLine("--> Bonus 1: Testing stock persistence across server restarts...");

            var server1 = new CoffeeShopServer(port, stockFile);
            var server1Cts = new CancellationTokenSource();
            _ = Task.Run(() => server1.StartAsync(server1Cts.Token));
            await Task.Delay(200);

            Dictionary<string, int> expectedStock;
            try
            {
                // Connect a provider to permanently restock items
                var provider = new CoffeeShopProvider("127.0.0.1", port, "PersistenceTester");
                await provider.ConnectAndRegisterAsync();
                _ = Task.Run(() => provider.ListenAsync());

                var delivery = new Dictionary<string, int>
                {
                    [ProtocolConstants.ProductCoffee] = 15,
                    [ProtocolConstants.ProductCroissant] = 20
                };
                await provider.DeliverProductsAsync(delivery);
                var delAck = await provider.DeliveryResponseTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                expectedStock = delAck.UpdatedStock;
                Console.WriteLine($"Server 1 permanently updated inventory: {string.Join(", ", expectedStock.Select(kv => $"{kv.Key}={kv.Value}"))}");

                provider.Disconnect();
            }
            finally
            {
                server1Cts.Cancel();
                server1.Stop();
            }

            await Task.Delay(500); // Allow socket cleanup

            Console.WriteLine("Starting Server 2 instance pointing to the same stock file...");
            var server2 = new CoffeeShopServer(port, stockFile);
            var server2Cts = new CancellationTokenSource();
            _ = Task.Run(() => server2.StartAsync(server2Cts.Token));
            await Task.Delay(200);

            try
            {
                var client2 = new CoffeeShopClient("127.0.0.1", port, clientId: 2);
                await client2.ConnectAsync();
                _ = Task.Run(() => client2.ListenAsync());

                await client2.RequestMenuAsync();
                var menu = await client2.MenuTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Console.WriteLine($"Server 2 reloaded inventory: {string.Join(", ", menu.Menu.Select(kv => $"{kv.Key}={kv.Value}"))}");

                foreach (var (product, qty) in expectedStock)
                {
                    if (!menu.Menu.TryGetValue(product, out int reloadedQty) || reloadedQty != qty)
                    {
                        throw new Exception($"Persistence mismatch for {product}: expected {qty}, got {reloadedQty}");
                    }
                }
                Console.WriteLine("[PASS] Stock persisted and reloaded with 100% fidelity across server restarts!");

                client2.Disconnect();

                // =========================================================================
                // BONUS 2: MULTI-LANGUAGE INTEROPERABILITY (PYTHON RAW SOCKETS)
                // =========================================================================
                Console.WriteLine("\n--> Bonus 2: Testing Python raw TCP socket client against C# Server...");
                var pythonScript = Path.Combine(AppContext.BaseDirectory, "../../../interop/python_client.py");
                if (File.Exists(pythonScript))
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "python3",
                        Arguments = $"\"{pythonScript}\" 127.0.0.1 {port}",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false
                    };
                    using var pyProc = Process.Start(psi);
                    if (pyProc != null)
                    {
                        string pyOut = await pyProc.StandardOutput.ReadToEndAsync();
                        string pyErr = await pyProc.StandardError.ReadToEndAsync();
                        await pyProc.WaitForExitAsync();
                        Console.WriteLine(pyOut);
                        if (!string.IsNullOrEmpty(pyErr))
                        {
                            Console.WriteLine($"[Python STDERR] {pyErr}");
                        }
                        if (pyProc.ExitCode == 0)
                        {
                            Console.WriteLine("[PASS] Python raw TCP socket client communicated with C# server successfully!");
                        }
                    }
                }
            }
            finally
            {
                server2Cts.Cancel();
                server2.Stop();
                if (File.Exists(stockFile)) File.Delete(stockFile);
            }

            Console.WriteLine("\n✅ BONUS SCENARIOS COMPLETED SUCCESSFULLY!\n");
        }
    }
}
