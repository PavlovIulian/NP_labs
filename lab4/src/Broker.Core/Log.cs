namespace Broker.Core;

public static class Log
{
    private static readonly object _lock = new();
    private const string FilePath = "broker.log";

    public static void Write(string client, string action, string topic, long? id, string result)
    {
        var idText = id?.ToString() ?? "-";
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} | {client,-21} | {action, -9 } | {topic, -10} | {idText, 5} | {result}"; // -21 -9 - 10 5 why ?

        lock (_lock)
        {
            Console.WriteLine(line);
            File.AppendAllText(FilePath, line + Environment.NewLine); // Environment.Newline ?
        }
    }
}