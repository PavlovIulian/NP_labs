namespace lab2.Protocol
{
    public static class ProtocolConstants
    {
        public const string ProductCoffee = "coffee";
        public const string ProductTea = "tea";
        public const string ProductCroissant = "croissant";

        public static readonly IReadOnlyDictionary<string, int> PreparationTimes =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                [ProductCoffee] = 4,
                [ProductTea] = 3,
                [ProductCroissant] = 2
            };

        public const int LowStockThreshold = 5;
        public const int MaxFrameLength = 64 * 1024; // 64 KB
        public const int DefaultPort = 5050;
        public const string DefaultHost = "127.0.0.1";
    }

    public static class MessageTypes
    {
        public const string MenuRequest = "MENU_REQ";
        public const string MenuResponse = "MENU_RES";
        public const string OrderRequest = "ORDER_REQ";
        public const string OrderResponse = "ORDER_RES";
        public const string OrderReady = "ORDER_READY";
        public const string RegisterProvider = "REGISTER_PROVIDER";
        public const string LowStockAlert = "LOW_STOCK_ALERT";
        public const string ProviderDelivery = "PROVIDER_DELIVERY";
        public const string DeliveryResponse = "DELIVERY_RES";
        public const string Error = "ERROR";
    }
}

