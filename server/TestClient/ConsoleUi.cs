using System.Text;

namespace RoadFighter.TestClient;

/// <summary>
/// Консоль с приглашением в стиле shell: <c>Alice@127.0.0.1:7777 &gt; </c>.
/// Сообщения из других потоков (входящие пакеты) печатаются над строкой ввода,
/// а приглашение и уже набранный текст перерисовываются — ввод не разрывается.
/// Поддерживает историю (↑/↓), автодополнение команд (Tab), Esc — очистить строку.
/// </summary>
internal sealed class ConsoleUi(IReadOnlyList<string> commands)
{
    private const string ClearToEnd = "\e[J";

    private readonly Lock _lock = new();
    private readonly StringBuilder _input = new();
    private readonly List<string> _history = [];
    private readonly bool _interactive = !Console.IsInputRedirected && !Console.IsOutputRedirected;
    private PromptSegment[] _prompt = [];
    private int _historyIndex;
    private bool _promptVisible;

    /// <summary>Часть приглашения со своим цветом.</summary>
    public readonly record struct PromptSegment(string Text, ConsoleColor Color);

    private int PromptLength => _prompt.Sum(s => s.Text.Length);

    public void SetPrompt(params PromptSegment[] segments)
    {
        lock (_lock)
        {
            ClearInputLine();
            _prompt = segments;
            DrawInputLine();
        }
    }

    /// <summary>Печатает строку над приглашением. Можно вызывать из любого потока.</summary>
    public void WriteLine(ConsoleColor color, string text)
    {
        lock (_lock)
        {
            ClearInputLine();
            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ResetColor();
            DrawInputLine();
        }
    }

    /// <summary>Читает команду. <c>null</c> — конец ввода (Ctrl+D или закрытый stdin).</summary>
    public string? ReadLine()
    {
        if (!_interactive)
        {
            // Ввод из файла/пайпа: без приглашения и перерисовки.
            return Console.ReadLine();
        }

        lock (_lock)
        {
            _promptVisible = true;
            DrawInputLine();
        }

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            lock (_lock)
            {
                switch (key.Key)
                {
                    case ConsoleKey.Enter:
                        Console.WriteLine();
                        _promptVisible = false;
                        return Submit();

                    case ConsoleKey.Backspace:
                        if (_input.Length > 0)
                        {
                            _input.Length--;
                            Console.Write("\b \b");
                        }

                        break;

                    case ConsoleKey.UpArrow:
                        if (_historyIndex > 0)
                        {
                            ReplaceInput(_history[--_historyIndex]);
                        }

                        break;

                    case ConsoleKey.DownArrow:
                        if (_historyIndex < _history.Count)
                        {
                            _historyIndex++;
                            ReplaceInput(_historyIndex < _history.Count ? _history[_historyIndex] : string.Empty);
                        }

                        break;

                    case ConsoleKey.Escape:
                        ReplaceInput(string.Empty);
                        break;

                    case ConsoleKey.Tab:
                        Complete();
                        break;

                    case ConsoleKey.D when key.Modifiers.HasFlag(ConsoleModifiers.Control) && _input.Length == 0:
                        Console.WriteLine();
                        _promptVisible = false;
                        return null;

                    default:
                        if (!char.IsControl(key.KeyChar))
                        {
                            _input.Append(key.KeyChar);
                            Console.Write(key.KeyChar);
                        }

                        break;
                }
            }
        }
    }

    private string Submit()
    {
        var line = _input.ToString();
        _input.Clear();

        if (!string.IsNullOrWhiteSpace(line) && (_history.Count == 0 || _history[^1] != line))
        {
            _history.Add(line);
        }

        _historyIndex = _history.Count;
        return line;
    }

    private void Complete()
    {
        var text = _input.ToString();
        if (text.Contains(' ', StringComparison.Ordinal))
        {
            return; // Дополняем только имя команды.
        }

        var matches = commands.Where(c => c.StartsWith(text, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 1)
        {
            ReplaceInput(matches[0] + " ");
        }
        else if (matches.Count > 1)
        {
            ClearInputLine();
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine(string.Join("  ", matches));
            Console.ResetColor();
            DrawInputLine();
        }
    }

    private void ReplaceInput(string text)
    {
        ClearInputLine();
        _input.Clear().Append(text);
        DrawInputLine();
    }

    /// <summary>Стирает приглашение и ввод (с учётом переноса длинной строки).</summary>
    private void ClearInputLine()
    {
        if (!_interactive || !_promptVisible)
        {
            return;
        }

        // Если строка длиннее ширины окна, она перенесена — поднимаемся на её первую строку.
        var length = PromptLength + _input.Length;
        var width = GetWindowWidth();
        var rowsAbove = width > 0 && length > 0 ? (length - 1) / width : 0;
        Console.Write(rowsAbove > 0 ? $"\r\e[{rowsAbove}A{ClearToEnd}" : $"\r{ClearToEnd}");
    }

    /// <summary>Ширина окна терминала; 0, если неизвестна (например, в псевдотерминале без размера).</summary>
    private static int GetWindowWidth()
    {
        try
        {
            return Console.WindowWidth;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private void DrawInputLine()
    {
        if (!_interactive || !_promptVisible)
        {
            return;
        }

        foreach (var segment in _prompt)
        {
            Console.ForegroundColor = segment.Color;
            Console.Write(segment.Text);
        }

        Console.ResetColor();
        Console.Write(_input.ToString());
    }
}
