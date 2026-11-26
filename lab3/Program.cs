using lab3.Core;
using lab3.UI;

if (args.Length < 2)
{
    Console.WriteLine("Usage: dotnet run -- <username> <port> [passphrase]");
    return;
}

string username = args[0];
if (!int.TryParse(args[1], out int port) || port is < 1 or > 65535)
{
    Console.WriteLine("* Error: Port must be between 1 and 65535.");
    return;
}

string? passphrase = args.Length >= 3 ? args[2] : null;
var peer = new ChatPeer(username, port, passphrase);

bool joined = await peer.StartAsync();
if (!joined)
{
    await peer.StopAsync();
    return;
}

ChatConsole.Me = username;
ChatConsole.WriteLine($"* Joined chat as {username} on port {port}. Commands: /msg <name> <text>, /users, /quit");

while (true)
{
    string? line = ChatConsole.ReadLine();
    if (line == null || line.Trim() == "/quit")
    {
        break;
    }

    if (string.IsNullOrWhiteSpace(line))
    {
        continue;
    }

    if (line.Trim() == "/users")
    {
        peer.PrintOnlineUsers();
    }
    else if (line.StartsWith("/msg "))
    {
        string[] parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            ChatConsole.WriteLine("* Usage: /msg <name> <text>");
        }
        else
        {
            await peer.SendPrivateMessageAsync(parts[1], parts[2]);
        }
    }
    else if (line.StartsWith("/"))
    {
        ChatConsole.WriteLine("* Unknown command.");
    }
    else
    {
        await peer.SendPublicMessageAsync(line);
    }
}

await peer.StopAsync();

