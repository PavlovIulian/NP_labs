using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace lab2.Protocol
{
    /// <summary>
    /// Envelope wrapping all messages sent across the raw TCP socket.
    /// Delimited by a trailing newline ('\n').
    /// </summary>
    public class NetworkMessage
    {
        [JsonProperty("t")]
        public string Type { get; set; } = string.Empty;

        [JsonProperty("p")]
        public JToken? Payload { get; set; }

        public static NetworkMessage Create<T>(string type, T payload)
        {
            return new NetworkMessage
            {
                Type = type,
                Payload = payload != null ? JToken.FromObject(payload) : null
            };
        }

        public static NetworkMessage Create(string type)
        {
            return new NetworkMessage { Type = type };
        }
    }

    public class MenuRequest
    {
    }

    public class MenuResponse
    {
        [JsonProperty("menu")]
        public Dictionary<string, int> Menu { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class OrderRequest
    {
        [JsonProperty("items")]
        public Dictionary<string, int> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class OrderResponse
    {
        [JsonProperty("success")]
        public bool Success { get; set; }

        [JsonProperty("orderId")]
        public int OrderId { get; set; }

        [JsonProperty("preparationTime")]
        public int PreparationTime { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("remainingStock")]
        public Dictionary<string, int> RemainingStock { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class OrderReady
    {
        [JsonProperty("orderId")]
        public int OrderId { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("timestamp")]
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class ProviderRegister
    {
        [JsonProperty("providerName")]
        public string ProviderName { get; set; } = "DefaultProvider";
    }

    public class LowStockAlert
    {
        [JsonProperty("lowStockItems")]
        public Dictionary<string, int> LowStockItems { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonProperty("currentStock")]
        public Dictionary<string, int> CurrentStock { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;
    }

    public class ProviderDelivery
    {
        [JsonProperty("products")]
        public Dictionary<string, int> Products { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class DeliveryResponse
    {
        [JsonProperty("success")]
        public bool Success { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("updatedStock")]
        public Dictionary<string, int> UpdatedStock { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ErrorMessage
    {
        [JsonProperty("code")]
        public string Code { get; set; } = "INVALID_REQUEST";

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;
    }
}

