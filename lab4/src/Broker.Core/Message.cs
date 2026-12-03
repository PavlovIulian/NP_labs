namespace Broker.Core;

public record Message(long Id, string Topic, string Sender, string Body, DateTimeOffset Time);

