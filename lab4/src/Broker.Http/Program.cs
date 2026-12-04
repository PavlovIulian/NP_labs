using System.Net;
using System.Reflection.Metadata;
using System.Text;
using System.Text.Json;
using Broker.Core;

var prefix = args.Length > 0 ? args[0] : "http://localhost:5000/";
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

// var broker = new BrokerService();
var broker = new BrokerService(new MessageStore("data"));
var tokens = new TokenStore("tokens.json");
new DeliveryWorker(broker).Start();

var listener = new HttpListener();
listener.Prefixes.Add(prefix);
listener.Start();
Console.WriteLine($"Broker listening on {prefix}");

while (true)
{
    var ctx = await listener.GetContextAsync();
    _ = Task.Run(() => Handle(ctx));// waiting for task not one request at a time  // what is this loop and what is prefix
}


async Task Handle(HttpListenerContext ctx)
{
    var client = ctx.Request.RemoteEndPoint?.ToString() ?? "?"; // what is this
    var method = ctx.Request.HttpMethod;
    var parts = ctx.Request.Url!.AbsolutePath // what does parts?
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString)
            .ToArray();
    var topic = parts.Length > 1 ? parts[1] : "-";

    try
    {
        if (parts.Length == 1 && parts[0] == "topics") // if what?'
        {
            if (method != "GET")
            {
                await Error(ctx, 405, "use GET", client, "LIST", topic);
                return;
            }
            await WriteJson(ctx, 200, broker.ListTopics());
            Log.Write(client, "LIST", "-", null, "200 OK");
        }
        else if (parts.Length == 3 && parts[0] == "topics" && parts[2] == "messages")
            {
            if (method != "POST")
            {
                await Error(ctx, 405, "use POST", client, "PUBLISH", topic);
                return;
            }
            await HandlePublish(ctx, topic, client);
            }
        
        else if (parts.Length == 3 && parts[0] == "topics" && parts[2] == "stream")
        {
            if(method != "GET")
            {
                await Error(ctx, 405, "use GET", client, "SUBSCRIBE", topic);
                return;
            }
            await HandleStream(ctx, topic, client);
        }
        else
        {
            await Error(ctx, 404, "no such endpoint", client, method, topic);
        }
    } // parts length what does          
    catch (Exception ex)
    {
        Log.Write(client, method, topic, null, $"500 {ex.GetType().Name}: {ex.Message}");
        try 
        { 
            await WriteJson(ctx, 500, new{error = "internal error"}); 
        }
        catch{ }
    }
}

async Task HandlePublish(HttpListenerContext ctx, string topic, string client)
{
    if (!BrokerService.IsValidTopic(topic))
    {
        await Error(ctx, 400, "bad topic name", client, "PUBLISH", topic);
        return;
    }

    var auth = tokens.Check(ctx.Request.Headers["Authorization"], topic, out var who);
    if (auth == AuthResult.Unauthenticated)
    {
        ctx.Response.AddHeader("WWW-Authenticate", "Bearer");
        await Error(ctx, 401, "missing or unknown token", client, "PUBLISH", topic);
        return;
    }
    if (auth == AuthResult.Forbidden)
    {
        await Error(ctx, 403, $"{who!.Publisher} may not publish to {topic}", client, "PUBLISH", topic);
        return;
    }

    PublishRequest? req;
    try
    {
        req = await JsonSerializer.DeserializeAsync<PublishRequest>(ctx.Request.InputStream, json);
    }
    catch (JsonException)
    {
        await Error(ctx, 400, "body is not valid JSON", client, "PUBLISH", topic);
        return;

    }
    // if (req is null || string.IsNullOrWhiteSpace(req.Sender) || string.IsNullOrWhiteSpace(req.Body))
    if (req is null || string.IsNullOrWhiteSpace(req.Body))
    {
        // await Error(ctx, 400, "fields sender and body are required", client, "PUBLISH", topic);
        await Error(ctx, 400, "field body is required", client, "PUBLISH", topic);
        return;
    }

    // var msg = broker.Publish(topic, req.Sender, req.Body);
    var msg = broker.Publish(topic, who!.Publisher, req.Body);
    await WriteJson(ctx, 202, msg);
    Log.Write(client, "PUBLISH", topic, msg.Id, "202 Accepted");
}

async Task HandleStream(HttpListenerContext ctx, string topic, string client)
{
    if (!BrokerService.IsValidTopic(topic))
    {
        await Error(ctx, 400, "bad topic name", client, "SUBSCRIBE", topic);
        return;
    }
    var res = ctx.Response;
    res.StatusCode = 200;
    res.ContentType = "application/x-ndjson"; // why x-ndjson
    res.SendChunked = true;

    var sub = broker.Subscribe(topic, client);
    Log.Write(client, "SUBSCRIBE", topic, null, "200 OK");

    //HttpListener sends headers only with first bytes of the body
    //An empty line makes the subscriber see "200 OK" now the it skips empty line.

    await res.OutputStream.WriteAsync("\n"u8.ToArray()); // ??
    await res.OutputStream.FlushAsync(); // ???

    long? current = null;
    try
    {
        await foreach(var msg in sub.Inbox.Reader.ReadAllAsync())
        {
            current = msg.Id;
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg,json) + "\n");
            await res.OutputStream.WriteAsync(bytes);
            await res.OutputStream.FlushAsync();
            Log.Write(client, "DELIVER", topic, msg.Id, "ok");
        }
    }
    catch (Exception ex)
    {
        Log.Write(client, "DELIVER", topic, current, $"failed ({ex.GetType().Name}), subscriber removed");
    }
    finally
    {
        broker.Unsubscribe(sub);
        try
        {
            res.Close();
        }
        catch { }
    }
}

async Task WriteJson(HttpListenerContext ctx, int status, object value)
{
    var bytes = JsonSerializer.SerializeToUtf8Bytes(value, json);
    ctx.Response.StatusCode = status;
    ctx.Response.ContentType = "application/json";
    ctx.Response.ContentLength64 = bytes.Length;
    await ctx.Response.OutputStream.WriteAsync(bytes);
    ctx.Response.Close();
}

async Task Error(HttpListenerContext ctx, int status, string message, string client, string action, string topic)
{
    Log.Write(client, action, topic, null, $"{status} {message}");
    await WriteJson(ctx, status, new {error = message});
}

record PublishRequest(string? Sender, string? Body);