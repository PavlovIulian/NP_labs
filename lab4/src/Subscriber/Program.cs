using System.Text.Json;

if (args.Length < 2)
{
    Console.WriteLine("usage: Subscriber <broker-url> <topic>");
    return;
}

var (url, topic) = (args[0].TrimEnd('/'), args[1]); // ?

var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan};
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

using var res = await http.GetAsync($"{url}/topics/{topic}/stream",HttpCompletionOption.ResponseHeadersRead);
if (!res.IsSuccessStatusCode)
{
    Console.WriteLine($"error {(int)res.StatusCode} : {await res.Content.ReadAsStringAsync()}");
    return;
}
Console.WriteLine($"Subscribed to [{topic}] Waiting for messages...");

using var reader = new StreamReader(await res.Content.ReadAsStreamAsync());
string? line;
while ((line = await reader.ReadLineAsync()) is not null)
{
    if (line.Length == 0) continue;
    var msg = JsonSerializer.Deserialize<Message>(line, json)!;
    Console.WriteLine($"[{msg.Topic}] {msg.Sender}: {msg.Body}");
}

Console.WriteLine("The brokerrr closed the stream");

record Message(long Id, string Topic, string Sender, string Body, DateTimeOffset Time);