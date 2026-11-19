using System.Globalization;
using System.Net;
using System.Net.Sockets;
using lab2.Protocol;
using Newtonsoft.Json.Linq;

namespace lab2.Provider
{
    /// <summary>
    /// Coffee Shop Provider role.
    /// Connects via raw TCP Socket, registers as provider, receives unsolicited low-stock alerts,
    /// and supplies restock deliveries manually or automatically.
    /// </summary>
    public class CoffeeShopProvider
    {
        private readonly string _host;
        private readonly int _port;
        private readonly string _name;
        private Socket? _socket;
        private MessageFramer? _framer;
        private readonly CancellationTokenSource _cts = new();

        public bool AutoRestockEnabled { get; set; } = true;
        public int RestockBatchSize { get; set; } = 20;

        public TaskCompletionSource<LowStockAlert> LowStockAlertTcs { get; private set; } = new();
        public TaskCompletionSource<DeliveryResponse> DeliveryResponseTcs { get; private set; } = new();

        public CoffeeShopProvider(
            string host = ProtocolConstants.DefaultHost,
            int port = ProtocolConstants.DefaultPort,
            string name = "StandardSupplier")
        {
            _host = host;
            _port = port;
            _name = name;
        }

        public MessageFramer? Framer => _framer;
        public bool IsConnected => _framer?.IsConnected ?? false;

        public async Task ConnectAndRegisterAsync()
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPAddress ip = IPAddress.Parse(_host);
            await _socket.ConnectAsync(new IPEndPoint(ip, _port));
            _framer = new MessageFramer(_socket);

            // Send registration message
            var regMsg = NetworkMessage.Create(MessageTypes.RegisterProvider, new ProviderRegister
            {
                ProviderName = _name
            });
            await _framer.SendMessageAsync(regMsg);
            Console.WriteLine($"[Provider] Connected to server at {_host}:{_port} and registered as '{_name}'.");
        }

        public void Disconnect()
        {
            _cts.Cancel();
            _framer?.Disconnect();
        }

        public async Task DeliverProductsAsync(Dictionary<string, int> products)
        {
            if (_framer == null) throw new InvalidOperationException("Not connected.");
            DeliveryResponseTcs = new TaskCompletionSource<DeliveryResponse>();

            var deliveryMsg = NetworkMessage.Create(MessageTypes.ProviderDelivery, new ProviderDelivery
            {
                Products = products
            });
            await _framer.SendMessageAsync(deliveryMsg);
        }

        /// <summary>
        /// Background listener for low-stock alerts and server notifications.
        /// </summary>
        public async Task ListenAsync(CancellationToken cancellationToken = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);

            try
            {
                while (!linked.Token.IsCancellationRequested && _framer != null)
                {
                    NetworkMessage? msg = await _framer.ReceiveMessageAsync(linked.Token);
                    if (msg == null)
                    {
                        Console.WriteLine("\n[Provider] Server closed the connection.");
                        break;
                    }

                    switch (msg.Type)
                    {
                        case MessageTypes.LowStockAlert:
                        {
                            var alert = msg.Payload?.ToObject<LowStockAlert>();
                            if (alert != null)
                            {
                                Console.WriteLine($"\n🚨 [LOW_STOCK_ALERT] {alert.Message}");
                                Console.WriteLine($"   Items below threshold: {FormatDict(alert.LowStockItems)}");
                                Console.WriteLine($"   Full stock state: {FormatDict(alert.CurrentStock)}");
                                LowStockAlertTcs.TrySetResult(alert);

                                if (AutoRestockEnabled && alert.LowStockItems.Count > 0)
                                {
                                    var restockBatch = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                    foreach (var item in alert.LowStockItems.Keys)
                                    {
                                        restockBatch[item] = RestockBatchSize;
                                    }

                                    Console.WriteLine($"⚡ [Auto-Restock] Delivering +{RestockBatchSize} for: {string.Join(", ", restockBatch.Keys)}");
                                    await DeliverProductsAsync(restockBatch);
                                }
                            }
                            break;
                        }

                        case MessageTypes.DeliveryResponse:
                        {
                            var delRes = msg.Payload?.ToObject<DeliveryResponse>();
                            if (delRes != null)
                            {
                                Console.WriteLine($"\n📦 [DELIVERY_ACK] {delRes.Message}");
                                Console.WriteLine($"   Updated stock: {FormatDict(delRes.UpdatedStock)}");
                                DeliveryResponseTcs.TrySetResult(delRes);
                            }
                            break;
                        }

                        case MessageTypes.Error:
                        {
                            var err = msg.Payload?.ToObject<ErrorMessage>();
                            if (err != null)
                            {
                                Console.WriteLine($"\n⚠️ [SERVER_ERROR] [{err.Code}]: {err.Message}");
                            }
                            break;
                        }

                        default:
                            Console.WriteLine($"\n[Provider] Unknown message received: {msg.Type}");
                            break;
                    }

                    Console.Write("[Provider]> ");
                }
            }
            catch (SocketException)
            {
                Console.WriteLine("\n[Provider] Server disconnected.");
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async Task RunInteractiveAsync()
        {
            Console.WriteLine("==================================================");
            Console.WriteLine("         🚚 Coffee Shop Provider Console 🚚       ");
            Console.WriteLine("==================================================");
            Console.WriteLine("Available commands:");
            Console.WriteLine("  deliver <item> <qty> [...]       - Supply restock delivery");
            Console.WriteLine("  auto <on|off>                    - Toggle automatic low-stock replenishment");
            Console.WriteLine("  status                           - View provider status & auto-mode");
            Console.WriteLine("  help                             - Show command help");
            Console.WriteLine("  exit                             - Disconnect and exit");
            Console.WriteLine("==================================================");

            while (!_cts.Token.IsCancellationRequested && IsConnected)
            {
                Console.Write("[Provider]> ");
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

                if (line.Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"Status: Connected | Auto-Restock: {(AutoRestockEnabled ? "ON" : "OFF")} (Batch size: {RestockBatchSize})");
                    continue;
                }

                if (line.StartsWith("auto", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2)
                    {
                        if (parts[1].Equals("on", StringComparison.OrdinalIgnoreCase))
                        {
                            AutoRestockEnabled = true;
                            Console.WriteLine("Auto-restock ENABLED.");
                        }
                        else if (parts[1].Equals("off", StringComparison.OrdinalIgnoreCase))
                        {
                            AutoRestockEnabled = false;
                            Console.WriteLine("Auto-restock DISABLED.");
                        }
                    }
                    else
                    {
                        Console.WriteLine("Usage: auto on | auto off");
                    }
                    continue;
                }

                if (line.StartsWith("deliver", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 3 || parts.Length % 2 == 0)
                    {
                        Console.WriteLine("Usage: deliver <product> <quantity> [product quantity ...]");
                        Console.WriteLine("Example: deliver coffee 20 tea 15 croissant 30");
                        continue;
                    }

                    var batch = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    bool valid = true;

                    for (int i = 1; i < parts.Length; i += 2)
                    {
                        string product = parts[i];
                        if (!int.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int qty) || qty <= 0)
                        {
                            Console.WriteLine($"Error: Invalid quantity '{parts[i + 1]}' for product '{product}'.");
                            valid = false;
                            break;
                        }
                        batch[product] = qty;
                    }

                    if (valid)
                    {
                        await DeliverProductsAsync(batch);
                    }
                    continue;
                }

                Console.WriteLine("Unknown command. Available: deliver, auto on/off, status, exit");
            }
        }

        private static string FormatDict(Dictionary<string, int> dict)
        {
            return string.Join(", ", dict.Select(kv => $"{kv.Key}: {kv.Value}"));
        }
    }
}

