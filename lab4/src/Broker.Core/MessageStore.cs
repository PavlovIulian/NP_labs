using System.Text.Json;
namespace Broker.Core;

public class MessageStore
{
    private readonly string _dir;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { WriteIndented = true };

    public MessageStore(string dir)
    {
        _dir = dir;
        Directory.CreateDirectory(_dir);
    }

    // public void Save(string topic, List<MessageStore> messages)
    public void Save(string topic, List<Message> messages)
    {
        // var path = path.Combine(_dir, topic + ".json");
        var path = Path.Combine(_dir, topic + ".json");
        var tmp = path + ".tmp"; // .tmp for what?

        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
        {
            JsonSerializer.Serialize(fs, messages, Json);
            // fs.Flush(flushToDisc: true);
            fs.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    // public Dictionary<string, List<MessageStore>> LoadAll()
    public Dictionary<string, List<Message>> LoadAll()
    {
        var result = new Dictionary<string, List<Message>>();
        foreach (var path in Directory.GetFiles(_dir, "*.json"))
        {
            // var topic = path.GetFileNameWithoutExtension(path);
            var topic = Path.GetFileNameWithoutExtension(path);
            var json = File.ReadAllText(path);
            result[topic] = JsonSerializer.Deserialize<List<Message>>(json, Json) ?? new();
        }
        return result;
    }
}
