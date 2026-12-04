using BrokerProto;
using Grpc.Core;
using Grpc.Net.Client;

if (args.Length < 3)
{
    Console.WriteLine("usage: Publisher.Grpc <broker-url> <topic> <name> [token]");
    return;
}
var (url, topic, name) = (args[0], args[1], args[2]);
var token = args.Length > 3 ? args[3] : Environment.GetEnvironmentVariable("BROKER_TOKEN");

using var channel = GrpcChannel.ForAddress(url);              // the HTTP/2 connection
var client = new BrokerProto.Broker.BrokerClient(channel);    // generated client

var headers = new Metadata();                                 // Task 3: token as metadata
if (token is not null) headers.Add("authorization", $"Bearer {token}");

Console.WriteLine($"Publishing to [{topic}] as {name}. Type a line and press Enter (Ctrl+D to quit).");
string? line;
while ((line = Console.ReadLine()) is not null)
{
    if (line.Length == 0) continue;
    try
    {
        var reply = await client.PublishAsync(
            new PublishRequest { Topic = topic, Sender = name, Body = line }, headers);
        Console.WriteLine($"  sent, id {reply.Message.Id}");
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"  error {ex.StatusCode}: {ex.Status.Detail}");
    }
}
