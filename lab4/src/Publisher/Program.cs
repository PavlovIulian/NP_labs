using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

if (args.Length < 3)
{
    Console.WriteLine("usage: Publisher <broker-url> <topic> <name> [token]");
    return;
}
var (url, topic, name) = (args[0].TrimEnd('/'), args[1], args[2]);
var token = args.Length > 3 ? args[3] :Environment.GetEnvironmentVariable("BROKER_TOKEN");

var http = new HttpClient();
if (token is not null)
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
Console.WriteLine($"Publishing to [{topic}] as {name}. Type a line and press Enter (Ctrl+D - quit or Ctrl+Z then Enter on Win)");

string? line;
while ((line = Console.ReadLine()) is not null)
{
    if (line.Length == 0)
        continue;
    try
    {
        var res = await http.PostAsJsonAsync($"{url}/topics/{topic}/messages", new { sender = name, body = line}, json);
        var text = await res.Content.ReadAsStringAsync();
        if ((int)res.StatusCode == 202)
        {
            var msg = JsonSerializer.Deserialize<Message>(text, json)!; // why !
            Console.WriteLine($" sent, id {msg.Id}");
        }
        else
        {
            Console.WriteLine($" error{(int)res.StatusCode}: {text}");
        }
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($" broker unreachable: {ex.Message}");
    }
}

record Message(long Id, string Topic, string Sender, string Body, DateTimeOffset Time);