using Broker.Core;
using Broker.Grpc;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var port = args.Length > 0 ? int.Parse(args[0]) : 5001;

var builder = WebApplication.CreateBuilder();
builder.WebHost.ConfigureKestrel(k =>
    k.ListenAnyIP(port, o => o.Protocols = HttpProtocols.Http2)); // gRPC = HTTP/2, no TLS here

var broker = new BrokerService(new MessageStore("data"));     // Task 2: persistence
builder.Services.AddSingleton(broker);
builder.Services.AddSingleton(new TokenStore("tokens.json")); // Task 3: tokens
builder.Services.AddGrpc();

var app = builder.Build();
app.MapGrpcService<BrokerGrpcService>();

new DeliveryWorker(broker).Start(); // Task 1: the consumer
Console.WriteLine($"gRPC broker listening on port {port}");
app.Run();
