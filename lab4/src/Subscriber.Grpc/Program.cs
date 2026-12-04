using BrokerProto;
using Grpc.Core;
using Grpc.Net.Client;

if (args.Length < 2)
{
    Console.WriteLine("usage: Subscriber.Grpc <broker-url> <topic>");
    return;
}
var (url, topic) = (args[0], args[1]);

using var channel = GrpcChannel.ForAddress(url);
var client = new BrokerProto.Broker.BrokerClient(channel);

try
{
    using var call = client.Subscribe(new SubscribeRequest { Topic = topic }); // server streaming call
    Console.WriteLine($"Subscribed to [{topic}]. Waiting for messages...");
    await foreach (var msg in call.ResponseStream.ReadAllAsync())
        Console.WriteLine($"[{msg.Topic}] {msg.Sender}: {msg.Body}");
    Console.WriteLine("The broker closed the stream.");
}
catch (RpcException ex)
{
    Console.WriteLine($"error {ex.StatusCode}: {ex.Status.Detail}");
}
