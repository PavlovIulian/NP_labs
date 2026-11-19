using Newtonsoft.Json;
using lab2.Protocol;

namespace lab2.Server
{
    /// <summary>
    /// Thread-safe inventory managing coffee shop product stock and order preparation times.
    /// Includes persistence to disk (Bonus requirement) and atomic stock transitions.
    /// </summary>
    public class Inventory
    {
        private readonly object _lock = new();
        private readonly string _storagePath;
        private readonly Dictionary<string, int> _stock;
        private int _lastOrderId;

        public Inventory(string storagePath = "stock.json")
        {
            _storagePath = storagePath;

            if (File.Exists(_storagePath))
            {
                try
                {
                    string json = File.ReadAllText(_storagePath);
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, int>>(json);
                    if (loaded != null && loaded.Count > 0)
                    {
                        _stock = new Dictionary<string, int>(loaded, StringComparer.OrdinalIgnoreCase);
                        EnsureDefaultProducts();
                        return;
                    }
                }
                catch
                {
                    // If file is corrupted, fall back to randomized initialization
                }
            }

            _stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                [ProtocolConstants.ProductCoffee] = Random.Shared.Next(10, 51),
                [ProtocolConstants.ProductTea] = Random.Shared.Next(10, 51),
                [ProtocolConstants.ProductCroissant] = Random.Shared.Next(10, 51)
            };
            SaveToFileUnsafe();
        }

        private void EnsureDefaultProducts()
        {
            if (!_stock.ContainsKey(ProtocolConstants.ProductCoffee))
                _stock[ProtocolConstants.ProductCoffee] = Random.Shared.Next(10, 51);
            if (!_stock.ContainsKey(ProtocolConstants.ProductTea))
                _stock[ProtocolConstants.ProductTea] = Random.Shared.Next(10, 51);
            if (!_stock.ContainsKey(ProtocolConstants.ProductCroissant))
                _stock[ProtocolConstants.ProductCroissant] = Random.Shared.Next(10, 51);
        }

        public int NextOrderId()
        {
            return Interlocked.Increment(ref _lastOrderId);
        }

        /// <summary>
        /// Returns an atomic snapshot copy of the current stock.
        /// </summary>
        public Dictionary<string, int> GetStock()
        {
            lock (_lock)
            {
                return new Dictionary<string, int>(_stock, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Atomically validates and deducts an entire order.
        /// If ANY item has insufficient stock or is invalid, the deduction is aborted
        /// and no items are removed.
        /// </summary>
        public bool TryDeduct(
            Dictionary<string, int> order,
            out Dictionary<string, int> remainingStock,
            out string errorMessage)
        {
            lock (_lock)
            {
                remainingStock = new Dictionary<string, int>(_stock, StringComparer.OrdinalIgnoreCase);

                if (order == null || order.Count == 0)
                {
                    errorMessage = "Order cannot be empty.";
                    return false;
                }

                // First pass: validate all items and quantities
                foreach (var (product, quantity) in order)
                {
                    if (quantity <= 0)
                    {
                        errorMessage = $"Invalid quantity '{quantity}' for product '{product}'. Must be positive.";
                        return false;
                    }

                    if (!_stock.TryGetValue(product, out int currentAvailable))
                    {
                        errorMessage = $"Unknown product '{product}'. Available: coffee, tea, croissant.";
                        return false;
                    }

                    if (currentAvailable < quantity)
                    {
                        errorMessage = $"Insufficient stock for '{product}': requested {quantity}, but only {currentAvailable} left.";
                        return false;
                    }
                }

                // Second pass: deduct all items atomically
                foreach (var (product, quantity) in order)
                {
                    _stock[product] -= quantity;
                }

                SaveToFileUnsafe();
                remainingStock = new Dictionary<string, int>(_stock, StringComparer.OrdinalIgnoreCase);
                errorMessage = string.Empty;
                return true;
            }
        }

        /// <summary>
        /// Atomically adds restocked items delivered by the provider.
        /// </summary>
        public bool TryAdd(
            Dictionary<string, int> delivery,
            out Dictionary<string, int> updatedStock,
            out string errorMessage)
        {
            lock (_lock)
            {
                updatedStock = new Dictionary<string, int>(_stock, StringComparer.OrdinalIgnoreCase);

                if (delivery == null || delivery.Count == 0)
                {
                    errorMessage = "Delivery cannot be empty.";
                    return false;
                }

                // Validate items and quantities
                foreach (var (product, quantity) in delivery)
                {
                    if (quantity <= 0)
                    {
                        errorMessage = $"Invalid delivery quantity '{quantity}' for product '{product}'.";
                        return false;
                    }

                    if (!_stock.ContainsKey(product))
                    {
                        errorMessage = $"Cannot deliver unknown product '{product}'. Available: coffee, tea, croissant.";
                        return false;
                    }
                }

                // Apply delivery
                foreach (var (product, quantity) in delivery)
                {
                    _stock[product] += quantity;
                }

                SaveToFileUnsafe();
                updatedStock = new Dictionary<string, int>(_stock, StringComparer.OrdinalIgnoreCase);
                errorMessage = string.Empty;
                return true;
            }
        }

        /// <summary>
        /// Returns items back into inventory when an order is cancelled or client disconnects.
        /// </summary>
        public void ReturnItems(Dictionary<string, int> items)
        {
            if (items == null || items.Count == 0) return;

            lock (_lock)
            {
                foreach (var (product, quantity) in items)
                {
                    if (_stock.ContainsKey(product))
                    {
                        _stock[product] += quantity;
                    }
                }
                SaveToFileUnsafe();
            }
        }

        /// <summary>
        /// Calculates total order preparation time in seconds:
        /// 4s per coffee, 3s per tea, 2s per croissant.
        /// </summary>
        public static int CalculatePreparationTime(Dictionary<string, int> order)
        {
            if (order == null) return 0;
            int totalSeconds = 0;
            foreach (var (product, quantity) in order)
            {
                if (ProtocolConstants.PreparationTimes.TryGetValue(product, out int secondsPerUnit))
                {
                    totalSeconds += secondsPerUnit * quantity;
                }
                else
                {
                    totalSeconds += 2 * quantity; // default fallback
                }
            }
            return totalSeconds;
        }

        /// <summary>
        /// Returns all products whose stock is below the alert threshold (< 5).
        /// </summary>
        public Dictionary<string, int> GetLowStockItems(int threshold = ProtocolConstants.LowStockThreshold)
        {
            lock (_lock)
            {
                var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var (product, quantity) in _stock)
                {
                    if (quantity < threshold)
                    {
                        result[product] = quantity;
                    }
                }
                return result;
            }
        }

        private void SaveToFileUnsafe()
        {
            try
            {
                string json = JsonConvert.SerializeObject(_stock, Formatting.Indented);
                File.WriteAllText(_storagePath, json);
            }
            catch
            {
                // Silently ignore or log disk write errors to prevent server crash
            }
        }
    }
}

