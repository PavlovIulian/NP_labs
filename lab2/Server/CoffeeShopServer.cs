using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using lab2.Protocol;
using Newtonsoft.Json.Linq;

namespace lab2.Server
{
    /// <summary>
    /// Core Coffee Shop TCP Server.
    /// Operates directly on System.Net.Sockets.Socket without high-level wrappers.
    /// Implements worker pool (Environment.ProcessorCount), FIFO order queue (producer-consumer),
    /// multi-client concurrency, inventory protection, provider alerts, and robust fault-tolerance.
    /// </summary>
    public class CoffeeShopServer
    {
        private readonly int _port;
        private readonly Inventory _inventory;
        private readonly BlockingCollection<OrderJob> _orderQueue = new();
        private readonly ConcurrentDictionary<string, ClientSession> _activeSessions = new();
        private readonly CancellationTokenSource _serverCts = new();
        private readonly object _providerLock = new();

        private Socket? _listenerSocket;
        private MessageFramer? _providerFramer;
        private string? _providerEndpoint;

        public CoffeeShopServer(int port = ProtocolConstants.DefaultPort, string stockFilePath = "stock.json")
        {
            _port = port;
            _inventory = new Inventory(stockFilePath);
        }

        public Inventory Inventory => _inventory;
        public int Port => _port;
        public int WorkerCount => Environment.ProcessorCount;

        /// <summary>
        /// Starts the server listener and worker threads.
        /// </summary>
        public async Task StartAsync(CancellationToken externalCts = default)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_serverCts.Token, externalCts);

            _listenerSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _listenerSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _listenerSocket.Bind(new IPEndPoint(IPAddress.Any, _port));
            _listenerSocket.Listen(128);

            Log("SERVER_START", $"Coffee Shop Server listening on port {_port} with {WorkerCount} worker threads (1 per CPU core).");
            LogStockSnapshot();

            // Spawn worker pool
            for (int i = 1; i <= WorkerCount; i++)
            {
                int workerId = i;
                _ = Task.Run(() => WorkerLoopAsync(workerId, linkedCts.Token));
            }

            try
            {
                while (!linkedCts.Token.IsCancellationRequested)
                {
                    Socket clientSocket = await _listenerSocket.AcceptAsync(linkedCts.Token);
                    string remoteEndpoint = clientSocket.RemoteEndPoint?.ToString() ?? "Unknown";

                    Log("CONNECTION", remoteEndpoint, "Client connected.");

                    var session = new ClientSession(remoteEndpoint, clientSocket);
                    _activeSessions[remoteEndpoint] = session;

                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await HandleConnectionAsync(session);
                        }
                        finally
                        {
                            _activeSessions.TryRemove(remoteEndpoint, out _);
                        }
                    });
                }
            }
            catch (OperationCanceledException)
            {
                Log("SERVER_STOP", "Server shutdown requested.");
            }
            catch (Exception ex)
            {
                Log("SERVER_ERROR", $"Listener error: {ex.Message}");
            }
            finally
            {
                Stop();
            }
        }

        public void Stop()
        {
            _serverCts.Cancel();
            try
            {
                _listenerSocket?.Close();
                _listenerSocket?.Dispose();
            }
            catch { }

            foreach (var session in _activeSessions.Values)
            {
                session.Framer.Disconnect();
            }
        }

        /// <summary>
        /// Worker execution loop. Acts as the consumer in the Producer-Consumer architecture.
        /// </summary>
        private async Task WorkerLoopAsync(int workerId, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                OrderJob job;
                try
                {
                    job = _orderQueue.Take(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                // Check if already cancelled before worker began cooking
                if (job.JobCts.IsCancellationRequested)
                {
                    continue; // Stock was already refunded upon client disconnection
                }

                job.Status = OrderStatus.Preparing;
                Log("ORDER_PREPARING", job.ClientEndpoint,
                    $"[Worker {workerId}] Started preparing Order #{job.OrderId} ({job.PreparationTime}s) | Items: {FormatItems(job.Items)}");

                try
                {
                    // Simulate preparation time with interruptible cancellation
                    await Task.Delay(job.PreparationTime * 1000, job.JobCts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Client disconnected while this worker was actively cooking!
                    job.Status = OrderStatus.Cancelled;
                    _inventory.ReturnItems(job.Items);
                    Log("ORDER_ABORTED", job.ClientEndpoint,
                        $"[Worker {workerId}] Order #{job.OrderId} ABORTED mid-preparation (client disappeared). Items returned to stock.");
                    LogStockSnapshot();
                    continue;
                }

                // Preparation completed successfully!
                job.Status = OrderStatus.Completed;
                Log("ORDER_READY", job.ClientEndpoint,
                    $"[Worker {workerId}] Order #{job.OrderId} is READY! Notifying client.");

                var readyMsg = NetworkMessage.Create(MessageTypes.OrderReady, new OrderReady
                {
                    OrderId = job.OrderId,
                    Message = $"Your order #{job.OrderId} ({FormatItems(job.Items)}) is ready for pickup!",
                    Timestamp = DateTime.UtcNow
                });

                if (job.ClientFramer != null && job.ClientFramer.IsConnected)
                {
                    try
                    {
                        await job.ClientFramer.SendMessageAsync(readyMsg, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Log("WARN", job.ClientEndpoint, $"Could not deliver OrderReady notification for #{job.OrderId}: {ex.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// Handles incoming frames and protocol dispatching for a specific connection.
        /// </summary>
        private async Task HandleConnectionAsync(ClientSession session)
        {
            string endpoint = session.Endpoint;
            MessageFramer framer = session.Framer;

            try
            {
                while (session.IsActive)
                {
                    NetworkMessage? message = await framer.ReceiveMessageAsync(session.SessionCts.Token);

                    // Client closed connection cleanly (TCP FIN)
                    if (message == null)
                    {
                        break;
                    }

                    await DispatchMessageAsync(session, message);
                }
            }
            catch (SocketException ex)
            {
                Log("WARN", endpoint, $"Socket error: {ex.Message}");
            }
            catch (OperationCanceledException)
            {
                // Session cancelled
            }
            catch (Exception ex)
            {
                Log("ERROR", endpoint, $"Unexpected error handling client: {ex.Message}");
            }
            finally
            {
                await HandleDisconnectionAsync(session);
            }
        }

        private async Task DispatchMessageAsync(ClientSession session, NetworkMessage message)
        {
            string endpoint = session.Endpoint;
            MessageFramer framer = session.Framer;

            switch (message.Type)
            {
                case MessageTypes.MenuRequest:
                {
                    var menu = _inventory.GetStock();
                    var response = NetworkMessage.Create(MessageTypes.MenuResponse, new MenuResponse
                    {
                        Menu = menu
                    });
                    await framer.SendMessageAsync(response);
                    Log("MENU_REQUEST", endpoint, $"Served menu: {FormatItems(menu)}");
                    break;
                }

                case MessageTypes.OrderRequest:
                {
                    OrderRequest? orderReq = message.Payload?.ToObject<OrderRequest>();
                    if (orderReq == null || orderReq.Items == null || orderReq.Items.Count == 0)
                    {
                        await SendErrorAsync(framer, "EMPTY_ORDER", "Order cannot be empty.");
                        Log("ERROR", endpoint, "Received empty order request.");
                        break;
                    }

                    bool success = _inventory.TryDeduct(orderReq.Items, out var remainingStock, out string errorMsg);

                    if (!success)
                    {
                        // Order refused due to insufficient stock or invalid product/quantity
                        var refusedResponse = NetworkMessage.Create(MessageTypes.OrderResponse, new OrderResponse
                        {
                            Success = false,
                            Message = errorMsg,
                            RemainingStock = remainingStock
                        });
                        await framer.SendMessageAsync(refusedResponse);
                        Log("ORDER_REFUSED", endpoint, $"Refused order ({FormatItems(orderReq.Items)}) - {errorMsg}");
                    }
                    else
                    {
                        // Order accepted!
                        int orderId = _inventory.NextOrderId();
                        int prepTime = Inventory.CalculatePreparationTime(orderReq.Items);

                        var orderJob = new OrderJob
                        {
                            OrderId = orderId,
                            ClientEndpoint = endpoint,
                            Items = orderReq.Items,
                            PreparationTime = prepTime,
                            ClientFramer = framer,
                            Status = OrderStatus.Queued
                        };

                        // Link order cancellation to session CTS
                        session.AddOrder(orderJob);

                        var acceptedResponse = NetworkMessage.Create(MessageTypes.OrderResponse, new OrderResponse
                        {
                            Success = true,
                            OrderId = orderId,
                            PreparationTime = prepTime,
                            Message = $"Order #{orderId} accepted! Estimated preparation time: {prepTime}s.",
                            RemainingStock = remainingStock
                        });

                        await framer.SendMessageAsync(acceptedResponse);
                        Log("ORDER_ACCEPTED", endpoint,
                            $"Order #{orderId} accepted | Items: {FormatItems(orderReq.Items)} | PrepTime: {prepTime}s | Remaining: {FormatItems(remainingStock)}");

                        // Add to worker queue
                        _orderQueue.Add(orderJob);

                        // Check low stock trigger (< 5)
                        await CheckAndAlertLowStockAsync();
                    }
                    break;
                }

                case MessageTypes.RegisterProvider:
                {
                    lock (_providerLock)
                    {
                        _providerFramer = framer;
                        _providerEndpoint = endpoint;
                    }
                    session.IsProvider = true;
                    Log("PROVIDER_REGISTERED", endpoint, "Provider connected and registered successfully.");

                    // Check if stock is currently below threshold; alert provider immediately if so!
                    await CheckAndAlertLowStockAsync();
                    break;
                }

                case MessageTypes.ProviderDelivery:
                {
                    if (!session.IsProvider)
                    {
                        await SendErrorAsync(framer, "UNAUTHORIZED", "Delivery is only allowed from a registered provider.");
                        Log("ERROR", endpoint, "Unauthorized delivery attempt rejected (connection is not registered as provider).");
                        break;
                    }

                    ProviderDelivery? delivery = message.Payload?.ToObject<ProviderDelivery>();
                    if (delivery == null || delivery.Products == null || delivery.Products.Count == 0)
                    {
                        await SendErrorAsync(framer, "INVALID_DELIVERY", "Delivery products cannot be empty.");
                        break;
                    }

                    bool added = _inventory.TryAdd(delivery.Products, out var updatedStock, out string addError);
                    if (added)
                    {
                        var deliveryResponse = NetworkMessage.Create(MessageTypes.DeliveryResponse, new DeliveryResponse
                        {
                            Success = true,
                            Message = "Delivery received and stock updated successfully.",
                            UpdatedStock = updatedStock
                        });
                        await framer.SendMessageAsync(deliveryResponse);
                        Log("DELIVERY", endpoint, $"Restocked items: {FormatItems(delivery.Products)} | New stock: {FormatItems(updatedStock)}");
                    }
                    else
                    {
                        await SendErrorAsync(framer, "DELIVERY_FAILED", addError);
                        Log("ERROR", endpoint, $"Delivery rejected: {addError}");
                    }
                    break;
                }

                default:
                {
                    await SendErrorAsync(framer, "UNKNOWN_COMMAND", $"Unrecognized message type '{message.Type}'.");
                    Log("ERROR", endpoint, $"Unknown command '{message.Type}' received.");
                    break;
                }
            }
        }

        private async Task HandleDisconnectionAsync(ClientSession session)
        {
            string endpoint = session.Endpoint;
            session.Close();

            if (session.IsProvider)
            {
                lock (_providerLock)
                {
                    if (_providerFramer == session.Framer)
                    {
                        _providerFramer = null;
                        _providerEndpoint = null;
                    }
                }
                Log("DISCONNECT", endpoint, "Provider disconnected. The coffee shop continues running with existing stock.");
                return;
            }

            // Normal client disconnected: cancel all pending/in-progress orders
            var cancelledOrders = session.CancelAllOrders();
            int refundedCount = 0;

            foreach (var order in cancelledOrders)
            {
                if (order.Status == OrderStatus.Queued)
                {
                    order.Status = OrderStatus.Cancelled;
                    _inventory.ReturnItems(order.Items);
                    refundedCount++;
                    Log("ORDER_CANCELLED", endpoint,
                        $"Order #{order.OrderId} cancelled while waiting in queue. Stock refunded: {FormatItems(order.Items)}.");
                }
                else if (order.Status == OrderStatus.Preparing)
                {
                    // The worker thread executing this order will catch OperationCanceledException
                    // and return the items to stock.
                    refundedCount++;
                }
            }

            Log("DISCONNECT", endpoint,
                $"Client disconnected. Cancelled {refundedCount} active/queued order(s). Stock restored.");
            LogStockSnapshot();
        }

        public async Task CheckAndAlertLowStockAsync()
        {
            var lowItems = _inventory.GetLowStockItems();
            if (lowItems.Count == 0) return;

            MessageFramer? provider;
            string? providerEp;
            lock (_providerLock)
            {
                provider = _providerFramer;
                providerEp = _providerEndpoint;
            }

            if (provider != null && provider.IsConnected)
            {
                var alert = NetworkMessage.Create(MessageTypes.LowStockAlert, new LowStockAlert
                {
                    LowStockItems = lowItems,
                    CurrentStock = _inventory.GetStock(),
                    Message = $"Alert! Products with stock < {ProtocolConstants.LowStockThreshold}: {FormatItems(lowItems)}"
                });

                try
                {
                    await provider.SendMessageAsync(alert);
                    Log("LOW_STOCK_ALERT", providerEp ?? "Provider",
                        $"Low-stock alert dispatched to provider: {FormatItems(lowItems)}");
                }
                catch (Exception ex)
                {
                    Log("WARN", providerEp ?? "Provider", $"Failed to send low-stock alert: {ex.Message}");
                }
            }
            else
            {
                Log("LOW_STOCK", "Server",
                    $"Low stock detected ({FormatItems(lowItems)}), but provider is currently offline. Alert queued for connection.");
            }
        }

        private async Task SendErrorAsync(MessageFramer framer, string code, string message)
        {
            var err = NetworkMessage.Create(MessageTypes.Error, new ErrorMessage
            {
                Code = code,
                Message = message
            });
            await framer.SendMessageAsync(err);
        }

        private void LogStockSnapshot()
        {
            var stock = _inventory.GetStock();
            Log("STOCK_STATUS", $"Current inventory: {FormatItems(stock)}");
        }

        private static string FormatItems(Dictionary<string, int> dict)
        {
            return string.Join(", ", dict.Select(kv => $"{kv.Key}: {kv.Value}"));
        }

        private static void Log(string tag, string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [{tag}] {message}");
        }

        private static void Log(string tag, string endpoint, string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [{tag}] [{endpoint}] {message}");
        }
    }

    /// <summary>
    /// Tracks state, framer, cancellation tokens, and orders for a single active connection.
    /// </summary>
    public class ClientSession
    {
        public string Endpoint { get; }
        public Socket Socket { get; }
        public MessageFramer Framer { get; }
        public CancellationTokenSource SessionCts { get; } = new();
        public bool IsProvider { get; set; }
        public bool IsActive => !SessionCts.IsCancellationRequested && Framer.IsConnected;

        private readonly List<OrderJob> _orders = new();
        private readonly object _ordersLock = new();

        public ClientSession(string endpoint, Socket socket)
        {
            Endpoint = endpoint;
            Socket = socket;
            Framer = new MessageFramer(socket);
        }

        public void AddOrder(OrderJob job)
        {
            lock (_ordersLock)
            {
                _orders.Add(job);
            }
        }

        public List<OrderJob> CancelAllOrders()
        {
            SessionCts.Cancel();
            lock (_ordersLock)
            {
                foreach (var order in _orders)
                {
                    if (order.Status == OrderStatus.Queued || order.Status == OrderStatus.Preparing)
                    {
                        order.JobCts.Cancel();
                    }
                }
                return new List<OrderJob>(_orders);
            }
        }

        public void Close()
        {
            try
            {
                SessionCts.Cancel();
            }
            catch { }

            Framer.Disconnect();
        }
    }
}

