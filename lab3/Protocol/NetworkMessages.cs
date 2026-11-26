using Newtonsoft.Json;
using System.Collections.Frozen;
using System.Text;

namespace lab3.Protocol
{
    public class NetworkMessage
    {
        [JsonProperty(nameof(Type))]
        public string Type { get; set; } = string.Empty;

        [JsonProperty(nameof(SenderId))]
        public Guid SenderId { get; set; }

        [JsonProperty(nameof(SenderName))]
        public string SenderName { get; set; } = string.Empty;

        [JsonProperty(nameof(PrivatePort))]
        public int PrivatePort { get; set; }

        [JsonProperty(nameof(Content))]
        public string Content { get; set; } = string.Empty;

        [JsonProperty(nameof(Nonce))]
        public byte[] Nonce { get; set; } = [];

        [JsonProperty(nameof(Tag))]
        public byte[] Tag { get; set; } = [];

        [JsonProperty(nameof(TimeStamp))]
        public DateTime TimeStamp { get; set; }

        public byte[] SerializeToUTF8()
        {
            string json = JsonConvert.SerializeObject(this);
            return Encoding.UTF8.GetBytes(json);
        }

        public static NetworkMessage? DeserializeFromUTF8(byte[] utf8Bytes)
        {
            string json = Encoding.UTF8.GetString(utf8Bytes);
            return JsonConvert.DeserializeObject<NetworkMessage>(json);
        }

        public static bool Validate(NetworkMessage message)
        {
            if (MessageTypes.IsValid(message.Type))
            {
                if (message.SenderName != string.Empty)
                {
                    if (message.SenderId != Guid.Empty)
                    {
                        if (message.Type == MessageTypes.publicMessage)
                        {
                            if (message.Content.Length <= 500)
                            {
                                return true;
                            }
                        }
                        else if (message.Type == MessageTypes.privateMessage)
                        {
                            return ValidatePrivateMessage(message);
                        }
                        else
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static bool ValidatePrivateMessage(NetworkMessage message)
        {
            if (message.Content != string.Empty)
            {
                if (message.Nonce != null)
                {
                    if (message.Tag != null)
                    {
                        if (message.Nonce.Length == 12)
                        {
                            if (message.Tag.Length == 16)
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }
    }

    public static class MessageTypes
    {
        public const string introduce = "HELLO";
        public const string acknowledge = "ACK-HELLO";
        public const string heartbeat = "HEARTBEAT";
        public const string exit = "BYE";
        public const string publicMessage = "PUBLIC";
        public const string privateMessage = "PRIVATE";
        public const string usernameTaken = "TAKEN";

        public static readonly FrozenSet<string> All = new[]
            {
        introduce,
        acknowledge,
        heartbeat,
        exit,
        publicMessage,
        privateMessage,
        usernameTaken
    }.ToFrozenSet(StringComparer.Ordinal);

        public static bool IsValid(string? messageType) =>
            messageType is not null && All.Contains(messageType);
    }
}

