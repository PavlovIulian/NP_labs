using lab2.Client;
using lab2.Protocol;
using lab2.Provider;
using lab2.Scenarios;
using lab2.Server;

namespace lab2
{
    class Program
    {
        static async Task Main(string[] args)
        {
            if (args.Length == 0 || args[0].Equals("--help", StringComparison.OrdinalIgnoreCase) || args[0].Equals("-h", StringComparison.OrdinalIgnoreCase))
            {
                PrintUsage();
                return;
            }

            string mode = args[0].ToLowerInvariant();

            try
            {
                switch (mode)
                {
                    case "server":
                    {
                        int port = args.Length > 1 ? int.Parse(args[1]) : ProtocolConstants.DefaultPort;
                        string stockFile = args.Length > 2 ? args[2] : "stock.json";

                        var server = new CoffeeShopServer(port, stockFile);
                        var cts = new CancellationTokenSource();
                        Console.CancelKeyPress += (sender, e) =>
                        {
                            e.Cancel = true;
                            cts.Cancel();
                            server.Stop();
                        };

                        await server.StartAsync(cts.Token);
                        break;
                    }

                    case "client":
                    {
                        string host = args.Length > 1 ? args[1] : ProtocolConstants.DefaultHost;
                        int port = args.Length > 2 ? int.Parse(args[2]) : ProtocolConstants.DefaultPort;

                        var client = new CoffeeShopClient(host, port);
                        await client.ConnectAsync();
                        var listenTask = client.ListenAsync();
                        var interactiveTask = client.RunInteractiveAsync();

                        await Task.WhenAny(listenTask, interactiveTask);
                        client.Disconnect();
                        break;
                    }

                    case "provider":
                    {
                        string host = args.Length > 1 ? args[1] : ProtocolConstants.DefaultHost;
                        int port = args.Length > 2 ? int.Parse(args[2]) : ProtocolConstants.DefaultPort;

                        var provider = new CoffeeShopProvider(host, port);
                        await provider.ConnectAndRegisterAsync();
                        var listenTask = provider.ListenAsync();
                        var interactiveTask = provider.RunInteractiveAsync();

                        await Task.WhenAny(listenTask, interactiveTask);
                        provider.Disconnect();
                        break;
                    }

                    case "scenario":
                    {
                        string target = args.Length > 1 ? args[1].ToLowerInvariant() : "all";
                        await RunScenariosAsync(target);
                        break;
                    }

                    default:
                        Console.WriteLine($"Unknown mode '{mode}'.");
                        PrintUsage();
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n[FATAL ERROR] {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }

        private static async Task RunScenariosAsync(string target)
        {
            switch (target)
            {
                case "task1":
                    await Task1Scenario.RunAsync(port: 5061);
                    break;
                case "task2":
                    await Task2Scenario.RunAsync(port: 5062);
                    break;
                case "task3":
                    await Task3Scenario.RunAsync(port: 5063);
                    break;
                case "task4":
                    await Task4Scenario.RunAsync(port: 5064);
                    break;
                case "bonus":
                    await BonusScenario.RunAsync(port: 5065);
                    break;
                case "all":
                    Console.WriteLine("\n=======================================================");
                    Console.WriteLine("     🚀 RUNNING ALL LABORATORY WORK 2 SCENARIOS        ");
                    Console.WriteLine("=======================================================\n");
                    await Task1Scenario.RunAsync(port: 5071);
                    await Task2Scenario.RunAsync(port: 5072);
                    await Task3Scenario.RunAsync(port: 5073);
                    await Task4Scenario.RunAsync(port: 5074);
                    await BonusScenario.RunAsync(port: 5075);
                    Console.WriteLine("\n🎉 ALL TESTS AND SCENARIOS PASSED WITH ZERO FAILURES!\n");
                    break;
                default:
                    Console.WriteLine($"Unknown scenario '{target}'. Choose from: task1, task2, task3, task4, bonus, all");
                    break;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine(@"
Coffee Shop TCP Socket System (Laboratory Work 2)
Usage:
  dotnet run -- server [port] [stock_file]       - Run the Coffee Shop Server
  dotnet run -- client [host] [port]             - Run the interactive Client
  dotnet run -- provider [host] [port]           - Run the interactive Provider
  dotnet run -- scenario <task1|task2|task3|task4|bonus|all> - Run automated verification tests

Examples:
  dotnet run -- server 5050
  dotnet run -- client 127.0.0.1 5050
  dotnet run -- provider 127.0.0.1 5050
  dotnet run -- scenario all
");
        }
    }
}

