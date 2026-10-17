using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Экран регистрации: логин и пароль, Enter — создать. После успеха показывает «Игрок создан»;
/// дальше игрок возвращается ко входу стрелкой или кнопкой «Войти» и вводит данные заново.
/// </summary>
public sealed partial class RegisterView : UserControl
{
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#B3261E"));
    private static readonly IBrush SuccessBrush = new SolidColorBrush(Color.Parse("#2E7D32"));
    private static readonly IBrush InfoBrush = new SolidColorBrush(Color.Parse("#555555"));

    private ServerConnection? _server;
    private bool _busy;

    public RegisterView()
    {
        InitializeComponent();
        LoginBox.KeyDown += OnFieldKeyDown;
        PasswordBox.KeyDown += OnFieldKeyDown;
        BackButton.PointerPressed += (_, _) => GoBack();
        LoginLink.PointerPressed += (_, _) => GoBack();
    }

    /// <summary>Вернуться на экран входа (стрелка или «Войти»).</summary>
    public event Action? BackRequested;

    public void Attach(ServerConnection server) => _server = server;

    /// <summary>Очищает поля и сообщение — вызывается при каждом открытии экрана.</summary>
    public void Reset()
    {
        LoginBox.Text = string.Empty;
        PasswordBox.Text = string.Empty;
        ShowStatus(null, InfoBrush);
        LoginBox.Focus();
    }

    private void GoBack()
    {
        if (!_busy)
            BackRequested?.Invoke();
    }

    private void OnFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SubmitAsync();
        }
    }

    private async Task SubmitAsync()
    {
        if (_busy || _server is null)
            return;

        var login = LoginBox.Text?.Trim() ?? string.Empty;
        var password = PasswordBox.Text ?? string.Empty;
        if (login.Length == 0 || password.Length == 0)
        {
            ShowStatus("Введите логин и пароль.", ErrorBrush);
            return;
        }

        SetBusy(true);
        ShowStatus("Подключение…", InfoBrush);
        var result = await _server.RegisterAsync(login, password);
        SetBusy(false);

        if (result.Session is not null)
        {
            LoginBox.Text = string.Empty;
            PasswordBox.Text = string.Empty;
            ShowStatus("Игрок создан", SuccessBrush);
        }
        else if (result.Code == ErrorCode.LoginTaken)
        {
            ShowStatus("Игрок с таким именем уже существует.", ErrorBrush);
            LoginBox.Focus();
        }
        else
        {
            ShowStatus(result.Error, ErrorBrush);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        LoginBox.IsEnabled = !busy;
        PasswordBox.IsEnabled = !busy;
    }

    private void ShowStatus(string? text, IBrush brush)
    {
        Status.Text = text ?? string.Empty;
        Status.Foreground = brush;
    }
}
