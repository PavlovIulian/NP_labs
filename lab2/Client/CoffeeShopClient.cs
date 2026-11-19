using System.Globalization;
using System.Net;
using System.Net.Sockets;
using lab2.Protocol;
using Newtonsoft.Json.Linq;

namespace lab2.Client
{
    /// <summary>
    /// Interactive Coffee Shop Client using raw TCP Sockets.
    /// Manages concurrent background server reception and interactive user input.
    /// </summary>
    public class CoffeeShopClient
    {
        private readonly string _host;
        private readonly int _port;
        private readonly int _clientId;
        private Socket? _socket;
        private MessageFramer? _framer;
        private readonly CancellationTokenSource _cts = new();

        // TaskCompletionSources for scenario automation
        public TaskCompletionSource<MenuResponse> MenuTcs { get; private set; } = new();
        public TaskCompletionSource<OrderResponse> OrderResponseTcs { get; private set; } = new();
        public TaskCompletionSource<OrderReady> OrderReadyTcs { get; private set; } = new();

        public CoffeeShopClient(string host = ProtocolConstants.DefaultHost, int port = ProtocolConstants.DefaultPort, int clientId = 0)
        {
            _host = host;
            _port = port;
            _clientId = clientId;
        }

        public MessageFramer? Framer => _framer;
        public bool IsConnected => _framer?.IsConnected ?? false;

        public async Task ConnectAsync()
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPAddress ip = IPAddress.Parse(_host);
            await _socket.ConnectAsync(new IPEndPoint(ip, _port));
            _framer = new MessageFramer(_socket);
        }

        public void Disconnect()
        {
            _cts.Cancel();
            _framer?.Disconnect();
        }

        public async Task RequestMenuAsync()
        {
            if (_framer == null) throw new InvalidOperationException("Not connected.");
            MenuTcs = new TaskCompletionSource<MenuResponse>();
            var req = NetworkMessage.Create(MessageTypes.MenuRequest, new MenuRequest());
            await _framer.SendMessageAsync(req);
        }

        public async Task PlaceOrderAsync(Dictionary<string, int> items)
        {
            if (_framer == null) throw new InvalidOperationException("Not connected.");
            OrderResponseTcs = new TaskCompletionSource<OrderResponse>();
            OrderReadyTcs = new TaskCompletionSource<OrderReady>();

            var req = NetworkMessage.Create(MessageTypes.OrderRequest, new OrderRequest
            {
                Items = items
            });
            await _framer.SendMessageAsync(req);
        }

        /// <summary>
        /// Background listener task receiving server messages asynchronously.
        /// </summary>
        public async Task ListenAsync(CancellationToken cancellationToken = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
            string prefix = _clientId > 0 ? $"[Client #{_clientId}] " : "";

            try
            {
                while (!linked.Token.IsCancellationRequested && _framer != null)
                {
                    NetworkMessage? msg = await _framer.ReceiveMessageAsync(linked.Token);
                    if (msg == null)
                    {
                        Console.WriteLine($"\n{prefix}[DISCONNECT] Server closed the connection.");
                        break;
                    }

                    switch (msg.Type)
                    {
                        case MessageTypes.MenuResponse:
                        {
                            var menu = msg.Payload?.ToObject<MenuResponse>();
                            if (menu != null)
                            {
                                Console.WriteLine($"\n{prefix}📋 Current Menu Stock: {FormatDict(menu.Menu)}");
                                MenuTcs.TrySetResult(menu);
                            }
                            break;
                        }

                        case MessageTypes.OrderResponse:
                        {
                            var orderRes = msg.Payload?.ToObject<OrderResponse>();
                            if (orderRes != null)
                            {
                                if (orderRes.Success)
                                {
                                    Console.WriteLine($"\n{prefix}✅ Order #{orderRes.OrderId} ACCEPTED! Est. preparation time: {orderRes.PreparationTime}s");
                                    Console.WriteLine($"{prefix}   Remaining shop stock: {FormatDict(orderRes.RemainingStock)}");
                                }
                                else
                                {
                                    Console.WriteLine($"\n{prefix}❌ Order REFUSED: {orderRes.Message}");
                                    Console.WriteLine($"{prefix}   Remaining shop stock: {FormatDict(orderRes.RemainingStock)}");
                                }
                                OrderResponseTcs.TrySetResult(orderRes);
                            }
                            break;
                        }

                        case MessageTypes.OrderReady:
                        {
                            var ready = msg.Payload?.ToObject<OrderReady>();
                            if (ready != null)
                            {
                                Console.WriteLine($"\n{prefix}☕ 🔔 BEEP! Order #{ready.OrderId} is READY for pickup! ({ready.Message})");
                                OrderReadyTcs.TrySetResult(ready);
                            }
                            break;
                        }

                        case MessageTypes.Error:
                        {
                            var err = msg.Payload?.ToObject<ErrorMessage>();
                            if (err != null)
                            {
                                Console.WriteLine($"\n{prefix}⚠️ Server Error [{err.Code}]: {err.Message}");
                            }
                            break;
                        }

                        default:
                            Console.WriteLine($"\n{prefix}Unrecognized server message: {msg.Type}");
                            break;
                    }

                    if (_clientId == 0)
                    {
                        Console.Write("> ");
                    }
                }
            }
            catch (SocketException)
            {
                Console.WriteLine($"\n{prefix}[DISCONNECT] Connection terminated.");
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>
        /// Interactive console input loop. Runs concurrently with ListenAsync.
        /// </summary>
        public async Task RunInteractiveAsync()
        {
            Console.WriteLine("==================================================");
            Console.WriteLine("        ☕ Welcome to the Coffee Shop Client ☕    ");
            Console.WriteLine("==================================================");
            Console.WriteLine("Available commands:");
            Console.WriteLine("  menu                              - View menu & current stock");
            Console.WriteLine("  order <product> <qty> [...]       - Order items (e.g. order coffee 2 croissant 1)");
            Console.WriteLine("  help                              - Show command help");
            Console.WriteLine("  exit                              - Disconnect and exit");
            Console.WriteLine("==================================================");

            while (!_cts.Token.IsCancellationRequested && IsConnected)
            {
                Console.Write("> ");
                string? line = await Console.In.ReadLineAsync();
                if (line == null) break;

                line = line.Trim();
                if (line.Length == 0) continue;

                if (line.Equals("exit", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("quit", StringComparison.OrdinalIgnoreCase))
                {
                    Disconnect();
                    break;
                }

                if (line.Equals("help", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Commands: menu | order <item> <qty> [...] | exit");
                    continue;
                }

                if (line.Equals("menu", StringComparison.OrdinalIgnoreCase))
                {
                    await RequestMenuAsync();
                    continue;
                }

                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts[0].Equals("order", StringComparison.OrdinalIgnoreCase))
                {
                    if (parts.Length < 3 || parts.Length % 2 == 0)
                    {
                        Console.WriteLine("Usage: order <product> <quantity> [product quantity ...]");
                        Console.WriteLine("Example: order coffee 1 croissant 2");
                        continue;
                    }

                    var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    bool valid = true;

                    for (int i = 1; i < parts.Length; i += 2)
                    {
                        string product = parts[i];
                        if (!int.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int qty) || qty <= 0)
                        {
                            Console.WriteLine($"Error: Quantity '{parts[i + 1]}' for product '{product}' must be a positive integer.");
                            valid = false;
                            break;
                        }
                        order[product] = qty;
                    }

                    if (valid)
                    {
                        await PlaceOrderAsync(order);
                    }
                    continue;
                }

                Console.WriteLine($"Unknown command '{parts[0]}'. Type 'help' for available commands.");
            }
        }

        private static string FormatDict(Dictionary<string, int> dict)
        {
            return string.Join(", ", dict.Select(kv => $"{kv.Key}: {kv.Value}"));
        }
    }
}

