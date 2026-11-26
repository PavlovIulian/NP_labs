using System.Text;

namespace lab3.UI
{
    /// <summary>
    /// Thread-safe chat console. Incoming messages are printed above the line
    /// the user is typing, and the typed text is redrawn underneath, so
    /// network output never gets mixed into the input line.
    /// </summary>
    public static class ChatConsole
    {
        private const string Reset = "\x1b[0m";
        private const string Dim = "\x1b[2m";
        private const string Bold = "\x1b[1m";
        private const string Red = "\x1b[31m";
        private const string Green = "\x1b[32m";
        private const string Yellow = "\x1b[33m";
        private const string Blue = "\x1b[34m";
        private const string Magenta = "\x1b[35m";
        private const string Cyan = "\x1b[36m";

        private const string PromptText = "> ";

        private static readonly object _lock = new();
        private static readonly StringBuilder _buffer = new();
        private static bool _inputActive;
        private static int _drawnRows;

        // Fall back to plain line I/O when stdin/stdout are pipes or files.
        private static readonly bool _interactive = !Console.IsInputRedirected && !Console.IsOutputRedirected;

        public static string Me { get; set; } = string.Empty;

        public static void WriteLine(string text)
        {
            lock (_lock)
            {
                if (!_interactive)
                {
                    Console.WriteLine(text);
                    return;
                }
                ClearInput();
                Console.Write(Style(text) + "\n");
                DrawInput();
            }
        }

        /// <summary>Reads one line; returns null on Ctrl+C / Ctrl+D (treated as /quit).</summary>
        public static string? ReadLine()
        {
            if (!_interactive)
            {
                return Console.ReadLine();
            }

            Console.TreatControlCAsInput = true;
            lock (_lock)
            {
                _inputActive = true;
                DrawInput();
            }

            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                lock (_lock)
                {
                    bool ctrl = key.Modifiers.HasFlag(ConsoleModifiers.Control);
                    if (ctrl && (key.Key == ConsoleKey.C || (key.Key == ConsoleKey.D && _buffer.Length == 0)))
                    {
                        FinishInput();
                        return null;
                    }

                    switch (key.Key)
                    {
                        case ConsoleKey.Enter:
                            {
                                string line = _buffer.ToString();
                                FinishInput();
                                return line;
                            }
                        case ConsoleKey.Backspace:
                            if (_buffer.Length > 0)
                            {
                                _buffer.Length--;
                                Redraw();
                            }
                            break;
                        case ConsoleKey.Escape:
                            _buffer.Clear();
                            Redraw();
                            break;
                        default:
                            if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
                            {
                                _buffer.Append(key.KeyChar);
                                Redraw();
                            }
                            break;
                    }
                }
            }
        }

        // Erases the typed line so the sent message is shown once, formatted.
        private static void FinishInput()
        {
            ClearInput();
            _buffer.Clear();
            _inputActive = false;
        }

        private static void Redraw()
        {
            ClearInput();
            DrawInput();
        }

        private static void ClearInput()
        {
            if (!_inputActive)
            {
                return;
            }
            if (_drawnRows > 0)
            {
                Console.Write($"\x1b[{_drawnRows}A");
            }
            Console.Write("\r\x1b[J");
            _drawnRows = 0;
        }

        private static void DrawInput()
        {
            if (!_inputActive)
            {
                return;
            }
            Console.Write($"{Green}{Bold}{PromptText}{Reset}{_buffer}");
            int visible = PromptText.Length + _buffer.Length;
            _drawnRows = (visible - 1) / Math.Max(1, WindowWidth());
        }

        private static int WindowWidth()
        {
            try
            {
                int width = Console.WindowWidth;
                return width > 0 ? width : 80;
            }
            catch
            {
                return 80;
            }
        }

        private static string Style(string text)
        {
            string time = $"{Dim}{DateTime.Now:HH:mm}{Reset} ";

            if (text.StartsWith("[general] "))
            {
                string rest = text["[general] ".Length..];
                int colon = rest.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0)
                {
                    string name = rest[..colon];
                    string nameColor = name == Me ? Green : Cyan;
                    return $"{time}{Blue}[general]{Reset} {Bold}{nameColor}{name}{Reset}: {rest[(colon + 2)..]}";
                }
            }
            else if (text.StartsWith("[private"))
            {
                int end = text.IndexOf(": ", StringComparison.Ordinal);
                if (end > 0)
                {
                    return $"{time}{Magenta}{Bold}{text[..(end + 1)]}{Reset} {text[(end + 2)..]}";
                }
            }
            else if (text.StartsWith("* Error") || text.Contains("already"))
            {
                return $"{time}{Red}{text}{Reset}";
            }
            else if (text.StartsWith("*"))
            {
                return $"{time}{Yellow}{text}{Reset}";
            }
            return time + text;
        }
    }
}
