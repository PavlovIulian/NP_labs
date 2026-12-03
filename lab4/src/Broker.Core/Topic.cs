namespace Broker.Core;

public class Topic{
    public string Name {get;}
    public long NextId{get; set;} = 1;
    public List<Message> Messages{get;} = new();
    public List<Subscription> Subscribers {get;} = new();
    public object Lock {get;} = new();

    public Topic(string name) => Name = name;
}