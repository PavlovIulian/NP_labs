using System.Collections.Concurrent;
using System.Text.RegularExpressions;
namespace Broker.Core;

public class BrokerService
{
    private readonly ConcurrentDictionary<string, Topic> _topics = new();
    private readonly BlockingCollection<Message> _queue = new();

    private readonly MessageStore _store;

    // producers -> consumer
    public BlockingCollection<Message> Queue => _queue;

    private static readonly Regex ValidName = new("^[a-zA-Z0-9_-]{1,64}$");
    public static bool IsValidTopic(string name) => ValidName.IsMatch(name);

    private Topic GetOrCreate(string topic) =>
        _topics.GetOrAdd(topic, name => new Topic(name));

    public BrokerService(MessageStore store)
    {
        _store = store;
        foreach (var (name, messages) in _store.LoadAll())
        {
            var topic = new Topic(name);
            topic.Messages.AddRange(messages);
            topic.NextId = messages.Count == 0 ? 1 : messages[^1].Id + 1;
            _topics[name] = topic;
        }
    }

    // public Message Publish(string topic, string sender, string body)
    // {
    //     var t = GetOrCreate(topic);

    //     lock (t.Lock)
    //     {
    //         var msg = new Message(t.NextId++, topic, sender, body, DateTimeOffset.UtcNow);
    //         t.Messages.Add(msg);
    //         _queue.Add(msg); // inside the lock: queue order == id order
    //         return msg;
    //     }
    // }

    public Message Publish(string topicName, string sender, string body)
    {
        var topic = _topics.GetOrAdd(topicName, name => new Topic(name));

        lock (topic.Lock)
        {
            var msg = new Message(topic.NextId, topicName, sender, body, DateTimeOffset.UtcNow);
            topic.Messages.Add(msg);

            try
            {
                _store.Save(topicName, topic.Messages); // write to disk before confirming
            }
            catch
            {
                topic.Messages.RemoveAt(topic.Messages.Count - 1); // save failed: undo the add
                throw;
            }

            topic.NextId++;  // only after a successful save, so no id is skipped
            _queue.Add(msg); // inside the lock: queue order == id order
            return msg;
        }
    }

    public Subscription Subscribe(string topic, string client)
    {
        var t = GetOrCreate(topic);
        var sub = new Subscription(topic, client);
        lock (t.Lock)
        {
            t.Subscribers.Add(sub);
        }
        return sub;
    }

    public void Unsubscribe(Subscription sub)
    {
        if (_topics.TryGetValue(sub.Topic, out var t)) // if exist
        {
            lock (t.Lock)
            {
                t.Subscribers.Remove(sub);
            }
        }
        sub.Inbox.Writer.TryComplete(); //  close subscribers channel
    }

    public Dictionary<string, int> ListTopics()
    {
        var result = new Dictionary<string, int>();
        foreach (var (name, t) in _topics)
        {
            lock (t.Lock)
            {
                result[name] = t.Messages.Count; // or t.Subscribers.Count
            }
        }
        return result;
    }

    internal IReadOnlyList<Subscription> SubscribersOf(string topic)
    {
        if (!_topics.TryGetValue(topic, out var t))
            return Array.Empty<Subscription>();

        lock (t.Lock)
        {
            return t.Subscribers.ToList(); // a copy
        }
    }
}
