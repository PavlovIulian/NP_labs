using System.Threading.Channels;
namespace Broker.Core;

public class Subscription{
    public string Topic {get;}
    public string Client {get;}
    public Channel<Message> Inbox {get;} = Channel.CreateUnbounded<Message>();

    public Subscription(string topic, string client)
    {
        Topic = topic;
        Client = client;
    }
}