using Broker.Core;
using BrokerProto;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Broker.Grpc;

public class BrokerGrpcService : BrokerProto.Broker.BrokerBase
{
    private readonly BrokerService _broker;
    private readonly TokenStore _tokens;

    public BrokerGrpcService(BrokerService broker, TokenStore tokens)
    {
        _broker = broker;
        _tokens = tokens;
    }

    public override Task<PublishReply> Publish(PublishRequest request, ServerCallContext context)
    {
        var client = context.Peer;
        var topic = request.Topic;

        if (!BrokerService.IsValidTopic(topic))
            throw Fail(client, "PUBLISH", topic, StatusCode.InvalidArgument, "bad topic name");

        // Task 3: token from the "authorization" metadata
        var auth = _tokens.Check(context.RequestHeaders.GetValue("authorization"), topic, out var who);
        if (auth == AuthResult.Unauthenticated)
            throw Fail(client, "PUBLISH", topic, StatusCode.Unauthenticated, "missing or unknown token");
        if (auth == AuthResult.Forbidden)
            throw Fail(client, "PUBLISH", topic, StatusCode.PermissionDenied,
                $"{who!.Publisher} may not publish to {topic}");

        if (string.IsNullOrWhiteSpace(request.Body))
            throw Fail(client, "PUBLISH", topic, StatusCode.InvalidArgument, "field body is required");

        var msg = _broker.Publish(topic, who!.Publisher, request.Body); // sender comes from the token
        Log.Write(client, "PUBLISH", topic, msg.Id, "OK");
        return Task.FromResult(new PublishReply { Message = ToProto(msg) });
    }

    public override async Task Subscribe(SubscribeRequest request,
        IServerStreamWriter<BrokerProto.Message> responseStream, ServerCallContext context)
    {
        var client = context.Peer;
        var topic = request.Topic;
        if (!BrokerService.IsValidTopic(topic))
            throw Fail(client, "SUBSCRIBE", topic, StatusCode.InvalidArgument, "bad topic name");

        var sub = _broker.Subscribe(topic, client);
        Log.Write(client, "SUBSCRIBE", topic, null, "OK");
        long? current = null;
        try
        {
            // CancellationToken fires when the subscriber disconnects
            await foreach (var msg in sub.Inbox.Reader.ReadAllAsync(context.CancellationToken))
            {
                current = msg.Id;
                await responseStream.WriteAsync(ToProto(msg));
                Log.Write(client, "DELIVER", topic, msg.Id, "ok");
            }
        }
        catch (Exception ex)
        {
            Log.Write(client, "DELIVER", topic, current, $"subscriber gone ({ex.GetType().Name}), removed");
        }
        finally
        {
            _broker.Unsubscribe(sub);
        }
    }

    public override Task<ListTopicsReply> ListTopics(ListTopicsRequest request, ServerCallContext context)
    {
        var reply = new ListTopicsReply();
        foreach (var (name, count) in _broker.ListTopics())
            reply.Topics[name] = count;
        Log.Write(context.Peer, "LIST", "-", null, "OK");
        return Task.FromResult(reply);
    }

    // Core message -> generated (proto) message
    private static BrokerProto.Message ToProto(Broker.Core.Message m) => new()
    {
        Id = m.Id,
        Topic = m.Topic,
        Sender = m.Sender,
        Body = m.Body,
        Time = Timestamp.FromDateTimeOffset(m.Time),
    };

    // log the error and build the exception in one place
    private static RpcException Fail(string client, string action, string topic,
                                     StatusCode code, string detail)
    {
        Log.Write(client, action, topic, null, $"{code}: {detail}");
        return new RpcException(new Status(code, detail));
    }
}
