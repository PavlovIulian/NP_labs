using System.Net;
using System.Net.Sockets;
using System.Text;
using lab3.Logging;
using lab3.Security;
using System.Collections.Concurrent;
using lab3.Protocol;
using lab3.UI;

namespace lab3.Core
{
    public class ChatPeer
    {
        private Guid _MyId = Guid.NewGuid();
        private string _Username;
        private readonly Socket _unicastSocket;
        private int _UnicastPort;
        private readonly Socket _multicastSocket;
        private static readonly IPAddress _multicastAddress = IPAddress.Parse("239.255.42.99");
        private readonly IPEndPoint _multicastEndPoint;
        private readonly Logger _logger;
        private readonly Cryptography? _crypto;
        private readonly ConcurrentDictionary<string, PeerInfo> _peers = new(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _cts = new();

        public ChatPeer(string username, int chatPort, string? passphrase = null)
        {
            _Username = username;
            _unicastSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _unicastSocket.Bind(new IPEndPoint(IPAddress.Any, 0));
            _UnicastPort = ((IPEndPoint)_unicastSocket.LocalEndPoint!).Port;
            _multicastSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _multicastSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _multicastSocket.Bind(new IPEndPoint(IPAddress.Any, chatPort));
            _multicastSocket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(_multicastAddress, IPAddress.Any));
            _multicastSocket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastLoopback, true);
            _multicastEndPoint = new IPEndPoint(_multicastAddress, chatPort);
            if (!string.IsNullOrEmpty(passphrase))
            {
                _crypto = new Cryptography(passphrase);
            }
            _logger = new Logger($"chat_{username}_{chatPort}.log");
        }

        private async Task SendMessageAsync(Socket socket, NetworkMessage message, EndPoint destination)
        {
            message.TimeStamp = DateTime.UtcNow;
            byte[] data = message.SerializeToUTF8();
            await socket.SendToAsync(data, destination);
            _logger.LogActivity("SENT", destination, message.Type, data.Length);
        }

        public async Task SendPublicMessageAsync(string text)
        {
            if (text.Length > 500)
            {
                ChatConsole.WriteLine("* Error: Text must be <= 500 char");
                return;
            }
            NetworkMessage message = new()
            {
                Type = MessageTypes.publicMessage,
                SenderId = _MyId,
                SenderName = _Username,
                Content = text
            };
            await SendMessageAsync(_multicastSocket, message, _multicastEndPoint);
            ChatConsole.WriteLine($"[general] {_Username}: {text}");
        }

        public async Task SendPrivateMessageAsync(string targetName, string text)
        {
            if (text.Length > 500)
            {
                ChatConsole.WriteLine("* Error: Text must be <= 500 char");
                return;
            }
            if (_crypto == null)
            {
                ChatConsole.WriteLine("* Error: Passphrase required for private messages.");
                return;
            }
            _peers.TryGetValue(targetName, out PeerInfo? peer);
            if (peer == null)
            {
                ChatConsole.WriteLine($"* Error: User '{targetName}' is not online.");
                return;
            }
            (string cipherText, byte[] nonce, byte[] tag) = _crypto!.Encrypt(text);
            NetworkMessage message = new()
            {
                Type = MessageTypes.privateMessage,
                SenderId = _MyId,
                SenderName = _Username,
                Content = cipherText,
                Nonce = nonce,
                Tag = tag
            };
            await SendMessageAsync(_unicastSocket, message, peer.UnicastEndPoint);
            ChatConsole.WriteLine($"[private to {targetName}]: {text}");
        }

        public async Task ReceiveLoopAsync(Socket socket)
        {
            byte[] buffer = new byte[65535];
            EndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);
            while (!_cts.Token.IsCancellationRequested)
                try
                {
                    NetworkMessage? message;
                    SocketReceiveFromResult result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, remoteEndPoint, _cts.Token);
                    byte[] receivedBytes = buffer[..result.ReceivedBytes];
                    try
                    {
                        message = NetworkMessage.DeserializeFromUTF8(receivedBytes);
                    }
                    catch
                    {
                        _logger.LogActivity("DROPPED", result.RemoteEndPoint, "MALFORMED", result.ReceivedBytes, "Invalid JSON");
                        continue;
                    }
                    if (message == null)
                    {
                        _logger.LogActivity("DROPPED", result.RemoteEndPoint, "MALFORMED", result.ReceivedBytes, "Null message");
                        continue;
                    }
                    if (!NetworkMessage.Validate(message))
                    {
                        _logger.LogActivity("DROPPED", result.RemoteEndPoint, message.Type, result.ReceivedBytes, "Failed validation");
                        continue;
                    }
                    if (message.SenderId == _MyId)
                    {
                        continue;
                    }
                    _logger.LogActivity("RECEIVED", result.RemoteEndPoint, message.Type, result.ReceivedBytes);
                    await HandleMessageAsync(message, (IPEndPoint)result.RemoteEndPoint, result.ReceivedBytes);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (_cts.Token.IsCancellationRequested)
                    {
                        break;
                    }
                }
        }

        private async Task HandleMessageAsync(NetworkMessage message, IPEndPoint remoteEndPoint, int byteSize)
        {
            switch (message.Type)
            {
                case MessageTypes.publicMessage:
                    {
                        ChatConsole.WriteLine($"[general] {message.SenderName}: {message.Content}");
                        _peers.TryGetValue(message.SenderName, out var peer);
                        if (peer != null)
                        {
                            peer.LastSeen = DateTime.UtcNow;
                        }
                        break;
                    }
                case MessageTypes.privateMessage:
                    {
                        if (_crypto == null)
                        {
                            _logger.LogActivity("DROPPED", remoteEndPoint, message.Type, byteSize, "Cannot decrypt without passphrase");
                            break;
                        }
                        string? plainText = _crypto.Decrypt(message.Content, message.Nonce, message.Tag);
                        if (plainText == null)
                        {
                            _logger.LogActivity("DROPPED", remoteEndPoint, message.Type, byteSize, "Decryption Failed.");
                            break;
                        }
                        if (plainText.Length > 500)
                        {
                            _logger.LogActivity("DROPPED", remoteEndPoint, message.Type, byteSize, "Decrypted message > 500 chars");
                            break;
                        }
                        ChatConsole.WriteLine($"[private] {message.SenderName}: {plainText}");
                        break;
                    }
                case MessageTypes.introduce:
                    {
                        bool nameIsMine = string.Equals(message.SenderName, _Username, StringComparison.OrdinalIgnoreCase);
                        bool nameTakenByOther = _peers.TryGetValue(message.SenderName, out PeerInfo? existing) && existing.Id != message.SenderId;
                        if (nameIsMine || nameTakenByOther)
                        {
                            // Duplicate username: reject it, and do NOT overwrite/announce the existing peer.
                            NetworkMessage messageResponse = new()
                            {
                                Type = MessageTypes.usernameTaken,
                                SenderId = _MyId,
                                SenderName = _Username
                            };
                            await SendMessageAsync(_unicastSocket, messageResponse, new IPEndPoint(remoteEndPoint.Address, message.PrivatePort));
                        }
                        else
                        {
                            PeerInfo peer = new()
                            {
                                UnicastEndPoint = new IPEndPoint(remoteEndPoint.Address, message.PrivatePort),
                                Id = message.SenderId,
                                LastSeen = DateTime.UtcNow
                            };
                            _peers[message.SenderName] = peer;
                            ChatConsole.WriteLine($"* {message.SenderName} joined the chat");
                            NetworkMessage messageResponse = new()
                            {
                                Type = MessageTypes.acknowledge,
                                SenderId = _MyId,
                                SenderName = _Username,
                                PrivatePort = _UnicastPort
                            };
                            await SendMessageAsync(_unicastSocket, messageResponse, peer.UnicastEndPoint);
                        }
                        break;
                    }
                case MessageTypes.acknowledge:
                    {
                        if (string.Equals(message.SenderName, _Username, StringComparison.OrdinalIgnoreCase))
                        {
                            ChatConsole.WriteLine("* Someone already got that username!");
                            _cts.Cancel();
                        }
                        else
                        {
                            PeerInfo peer = new()
                            {
                                Id = message.SenderId,
                                UnicastEndPoint = new IPEndPoint(remoteEndPoint.Address, message.PrivatePort),
                                LastSeen = DateTime.UtcNow
                            };
                            _peers[message.SenderName] = peer;
                        }
                        break;
                    }
                case MessageTypes.heartbeat:
                    {
                        if (_peers.TryGetValue(message.SenderName, out var peer))
                        {
                            if (peer.Id == message.SenderId)
                            {
                                peer.LastSeen = DateTime.UtcNow;
                            }
                            break;
                        }
                        PeerInfo peerAdd = new()
                        {
                            Id = message.SenderId,
                            UnicastEndPoint = new IPEndPoint(remoteEndPoint.Address, message.PrivatePort),
                            LastSeen = DateTime.UtcNow
                        };
                        _peers[message.SenderName] = peerAdd;
                        break;
                    }
                case MessageTypes.exit:
                    {
                        if (_peers.TryGetValue(message.SenderName, out var leaving) && leaving.Id == message.SenderId
                            && _peers.TryRemove(message.SenderName, out _))
                        {
                            ChatConsole.WriteLine($"* {message.SenderName} left the chat.");
                        }
                        break;
                    }
                case MessageTypes.usernameTaken:
                    {
                        ChatConsole.WriteLine($"* Error: Username '{_Username}' is already in use.");
                        _cts.Cancel();
                        break;
                    }
            }
        }

        public async Task HeartbeatLoopAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token);
                    NetworkMessage heartBeatMessage = new()
                    {
                        Type = MessageTypes.heartbeat,
                        SenderId = _MyId,
                        SenderName = _Username,
                        PrivatePort = _UnicastPort
                    };
                    await SendMessageAsync(_multicastSocket, heartBeatMessage, _multicastEndPoint);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
        }

        public async Task CleanupLoopAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), _cts.Token);
                    foreach (var kvp in _peers)
                    {
                        if ((DateTime.UtcNow - kvp.Value.LastSeen).TotalSeconds > 15)
                        {
                            if (_peers.TryRemove(kvp.Key, out _))
                            {
                                ChatConsole.WriteLine($"* {kvp.Key} left the chat");
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
        }

        public async Task<bool> StartAsync()
        {
            _ = Task.Run(() => ReceiveLoopAsync(_multicastSocket));
            _ = Task.Run(() => ReceiveLoopAsync(_unicastSocket));
            NetworkMessage helloMessage = new()
            {
                Type = MessageTypes.introduce,
                SenderId = _MyId,
                SenderName = _Username,
                PrivatePort = _UnicastPort
            };
            await SendMessageAsync(_multicastSocket, helloMessage, _multicastEndPoint);
            try
            {
                await Task.Delay(800, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            if (_cts.Token.IsCancellationRequested) return false;
            _ = Task.Run(() => HeartbeatLoopAsync());
            _ = Task.Run(() => CleanupLoopAsync());
            return true;
        }

        public async Task StopAsync()
        {
            if (!_cts.Token.IsCancellationRequested)
            {
                NetworkMessage byeMessage = new()
                {
                    Type = MessageTypes.exit,
                    SenderId = _MyId,
                    SenderName = _Username,
                    PrivatePort = _UnicastPort
                };
                await SendMessageAsync(_multicastSocket, byeMessage, _multicastEndPoint);
            }
            _cts.Cancel();
            _multicastSocket.Close();
            _unicastSocket.Close();
        }

        public void PrintOnlineUsers()
        {
            ChatConsole.WriteLine("* Online users:");
            ChatConsole.WriteLine($"* {_Username} (you) - port {_UnicastPort}");
            foreach (var kvp in _peers)
            {
                ChatConsole.WriteLine($"* {kvp.Key} - port {kvp.Value.UnicastEndPoint}");
            }
        }
    }

    public class PeerInfo
    {
        public Guid Id { get; init; }
        public required IPEndPoint UnicastEndPoint { get; init; }
        public DateTime LastSeen { get; set; }
    }
}

