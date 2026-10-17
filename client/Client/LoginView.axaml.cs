using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>Экран входа: логин и пароль, Enter — войти. Ошибки показываются под полями.</summary>
public sealed partial class LoginView : UserControl
{
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#B3261E"));
    private static readonly IBrush InfoBrush = new SolidColorBrush(Color.Parse("#555555"));

    private ServerConnection? _server;
    private bool _busy;

    public LoginView()
    {
        InitializeComponent();
        LoginBox.KeyDown += OnFieldKeyDown;
        PasswordBox.KeyDown += OnFieldKeyDown;
        RegisterLink.PointerPressed += (_, _) =>
        {
            if (!_busy)
                RegisterRequested?.Invoke();
        };
    }

    /// <summary>Вход выполнен; соединение остаётся открытым в <see cref="ServerConnection"/>.</summary>
    public event Action<AuthSuccessMessage>? LoggedIn;

    /// <summary>Нажата «Зарегистрироваться».</summary>
    public event Action? RegisterRequested;

    public void Attach(ServerConnection server) => _server = server;

    /// <summary>Показывает экран заново: пустой пароль, при необходимости — сообщение (например, «соединение потеряно»).</summary>
    public void Reset(string? message = null, bool isError = true)
    {
        PasswordBox.Text = string.Empty;
        ShowStatus(message, isError);
        LoginBox.Focus();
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
            ShowStatus("Введите логин и пароль.", isError: true);
            return;
        }

        SetBusy(true);
        ShowStatus("Подключение…", isError: false);
        var result = await _server.LoginAsync(login, password);
        SetBusy(false);

        if (result.Session is { } session)
        {
            ShowStatus(null, isError: false);
            PasswordBox.Text = string.Empty;
            LoggedIn?.Invoke(session);
        }
        else
        {
            ShowStatus(result.Error, isError: true);
            PasswordBox.Focus();
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        LoginBox.IsEnabled = !busy;
        PasswordBox.IsEnabled = !busy;
    }

    private void ShowStatus(string? text, bool isError)
    {
        Status.Text = text ?? string.Empty;
        Status.Foreground = isError ? ErrorBrush : InfoBrush;
    }
}
