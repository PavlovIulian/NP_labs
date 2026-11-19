using lab2.Protocol;

namespace lab2.Server
{
    public enum OrderStatus
    {
        Queued,
        Preparing,
        Completed,
        Cancelled
    }

    /// <summary>
    /// Represents an active or pending order in the server's producer-consumer pipeline.
    /// </summary>
    public class OrderJob
    {
        public int OrderId { get; set; }
        public string ClientEndpoint { get; set; } = string.Empty;
        public Dictionary<string, int> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int PreparationTime { get; set; }
        public MessageFramer? ClientFramer { get; set; }
        public CancellationTokenSource JobCts { get; set; } = new();
        public OrderStatus Status { get; set; } = OrderStatus.Queued;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

