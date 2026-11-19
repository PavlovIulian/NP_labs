using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace lab2.Protocol
{
    /// <summary>
    /// Handles message serialization, framing (newline-delimited '\n'), and thread-safe transport
    /// directly over raw System.Net.Sockets.Socket.
    /// Wrappers like TcpClient, TcpListener, NetworkStream are strictly avoided.
    /// </summary>
    public class MessageFramer
    {
        private readonly Socket _socket;
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly StringBuilder _receiveBuffer = new();
        private readonly byte[] _byteBuffer = new byte[2048];
        private bool _isDisposed;

        public MessageFramer(Socket socket)
        {
            _socket = socket ?? throw new ArgumentNullException(nameof(socket));
        }

        public Socket Socket => _socket;

        public bool IsConnected
        {
            get
            {
                try
                {
                    return !_isDisposed && _socket.Connected;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Sends a network message atomically over the raw socket.
        /// Thread-safe: serializes multiple concurrent writers using SemaphoreSlim.
        /// </summary>
        public async Task SendMessageAsync(NetworkMessage msg, CancellationToken cancellationToken = default)
        {
            if (_isDisposed) return;

            string json = JsonConvert.SerializeObject(msg);
            string framed = json + "\n";
            byte[] bytes = Encoding.UTF8.GetBytes(framed);

            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                if (!_socket.Connected) return;
                int totalSent = 0;
                while (totalSent < bytes.Length)
                {
                    int sent = await _socket.SendAsync(
                        new ArraySegment<byte>(bytes, totalSent, bytes.Length - totalSent),
                        SocketFlags.None,
                        cancellationToken);

                    if (sent <= 0)
                    {
                        throw new SocketException((int)SocketError.ConnectionReset);
                    }
                    totalSent += sent;
                }
            }
            finally
            {
                _sendLock.Release();
            }
        }

        /// <summary>
        /// Reads and extracts the next complete message delimited by '\n'.
        /// Handles message fragmentation (partial reads) and message concatenation (multiple frames in one packet).
        /// Returns null on graceful TCP disconnection (EOF / FIN).
        /// </summary>
        public async Task<NetworkMessage?> ReceiveMessageAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                // Check if our accumulated buffer already contains a newline delimiter
                int newlineIndex = FindNewlineIndex();
                if (newlineIndex != -1)
                {
                    string rawFrame = _receiveBuffer.ToString(0, newlineIndex).TrimEnd('\r');
                    _receiveBuffer.Remove(0, newlineIndex + 1);

                    if (string.IsNullOrWhiteSpace(rawFrame))
                    {
                        continue; // Skip empty keep-alive lines
                    }

                    try
                    {
                        NetworkMessage? message = JsonConvert.DeserializeObject<NetworkMessage>(rawFrame);
                        if (message != null)
                        {
                            return message;
                        }
                    }
                    catch (Exception ex) when (ex is JsonReaderException or JsonSerializationException)
                    {
                        // Malformed JSON received: return an error message to the peer
                        var err = NetworkMessage.Create(MessageTypes.Error, new ErrorMessage
                        {
                            Code = "MALFORMED_JSON",
                            Message = $"Invalid JSON syntax received: {ex.Message}"
                        });
                        await SendMessageAsync(err, cancellationToken);
                        continue;
                    }
                }

                // Buffer check: protect against denial-of-service via huge unbounded frames
                if (_receiveBuffer.Length > ProtocolConstants.MaxFrameLength)
                {
                    _receiveBuffer.Clear();
                    var err = NetworkMessage.Create(MessageTypes.Error, new ErrorMessage
                    {
                        Code = "FRAME_TOO_LARGE",
                        Message = $"Frame exceeded maximum allowed size of {ProtocolConstants.MaxFrameLength} bytes."
                    });
                    await SendMessageAsync(err, cancellationToken);
                    continue;
                }

                // Read more raw bytes from the socket
                int bytesRead;
                try
                {
                    bytesRead = await _socket.ReceiveAsync(
                        new ArraySegment<byte>(_byteBuffer),
                        SocketFlags.None,
                        cancellationToken);
                }
                catch (SocketException)
                {
                    // Connection reset or closed abruptly by peer
                    return null;
                }
                catch (ObjectDisposedException)
                {
                    return null;
                }

                // Graceful close: remote peer sent TCP FIN (read returns 0 bytes)
                if (bytesRead == 0)
                {
                    return null;
                }

                _receiveBuffer.Append(Encoding.UTF8.GetString(_byteBuffer, 0, bytesRead));
            }
        }

        private int FindNewlineIndex()
        {
            for (int i = 0; i < _receiveBuffer.Length; i++)
            {
                if (_receiveBuffer[i] == '\n')
                {
                    return i;
                }
            }
            return -1;
        }

        public void Disconnect()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            try
            {
                if (_socket.Connected)
                {
                    _socket.Shutdown(SocketShutdown.Both);
                }
            }
            catch
            {
                // Socket may already be closed or in an error state
            }
            finally
            {
                try
                {
                    _socket.Close();
                    _socket.Dispose();
                }
                catch
                {
                }
            }
        }
    }
}

