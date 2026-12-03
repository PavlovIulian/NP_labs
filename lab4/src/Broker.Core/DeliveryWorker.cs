namespace Broker.Core;

public class DeliveryWorker
{
    private readonly BrokerService _broker;
    public DeliveryWorker(BrokerService broker) => _broker = broker;

    public void Start() => new Thread(Run){IsBackground = true,  Name = "delivery"}.Start(); // isBackground and .Start() ?? 

    private void Run()
    {
     foreach (var msg in _broker.Queue.GetConsumingEnumerable())
        {
            var subs = _broker.SubscribersOf(msg.Topic);
            foreach (var sub in subs)
                sub.Inbox.Writer.TryWrite(msg);
            Log.Write("broker", "Dispatch", msg.Topic, msg.Id, $"to {subs.Count} subscriber(s)");

        }   
    }
}