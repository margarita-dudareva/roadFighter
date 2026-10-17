using System.Text;
using Npgsql;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>БД, регистрация/вход (PBKDF2, AES + хэш логина) и проверка токена на каждом запросе.</summary>
public class DatabaseAndAuthTests
{
    [Fact]
    public async Task Schema_IsCreatedOnServerStart()
    {
        await using var server = await TestServer.StartAsync();

        var tables = await QueryListAsync(
            server,
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'");

        Assert.Subset(tables.ToHashSet(), new HashSet<string> { "users", "friends", "scores", "achievements", "inventory", "friend_requests" });
    }

    [Fact]
    public async Task Register_ReturnsTokenAndStarterInventory()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            var auth = await client.RegisterAsync("Racer_1");

            Assert.Equal("Racer_1", auth.Login);
            Assert.True(auth.UserId > 0);
            Assert.False(string.IsNullOrEmpty(auth.Token));

            await client.SendAsync(new GetProfileMessage(client.Token));
            var profile = await client.ExpectAsync<ProfileMessage>();
            Assert.Equal(500, profile.Coins);
            Assert.Contains(profile.Inventory, i => i is { Type: ItemType.Car, Equipped: true });
            Assert.Contains(profile.Inventory, i => i is { Type: ItemType.Skin, Equipped: true });
        }
    }

    [Fact]
    public async Task Database_ContainsNoPlaintextPasswordsOrLogins()
    {
        const string login = "PlainLogin_42";
        const string password = "SuperSecret!987";
        await using var server = await TestServer.StartAsync();
        using var client = await TestClient.ConnectAndRegisterAsync(server, login, password);

        var rows = await QueryListAsync(server, "SELECT row_to_json(u)::text FROM users u");
        var dump = string.Join('\n', rows);

        Assert.Single(rows);
        foreach (var secret in new[] { login, login.ToLowerInvariant(), password })
        {
            Assert.DoesNotContain(secret, dump, StringComparison.OrdinalIgnoreCase);

            // bytea в JSON выводится как hex — проверяем и такое представление.
            Assert.DoesNotContain(Convert.ToHexString(Encoding.UTF8.GetBytes(secret)), dump, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Login_WithCorrectPassword_IsCaseInsensitiveForLogin()
    {
        await using var server = await TestServer.StartAsync();
        using (await TestClient.ConnectAndRegisterAsync(server, "Alice"))
        {
        }

        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            var auth = await client.LoginAsync("  aLiCe ");
            Assert.Equal("Alice", auth.Login); // отображаемый логин — как при регистрации (расшифрован из БД)
        }
    }

    [Theory]
    [InlineData("Alice", "wrong-password")]
    [InlineData("nobody", TestClient.DefaultPassword)]
    public async Task Login_WithBadCredentials_ReturnsSameError(string login, string password)
    {
        await using var server = await TestServer.StartAsync();
        using (await TestClient.ConnectAndRegisterAsync(server, "Alice"))
        {
        }

        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            await client.SendAsync(new LoginMessage(login, password));
            Assert.Equal(ErrorCode.InvalidCredentials, (await client.ExpectAsync<ErrorMessage>()).Code);
        }
    }

    [Theory]
    [InlineData("ALICE", TestClient.DefaultPassword, ErrorCode.LoginTaken)]
    [InlineData("ab", TestClient.DefaultPassword, ErrorCode.InvalidLogin)]
    [InlineData("bad login!", TestClient.DefaultPassword, ErrorCode.InvalidLogin)]
    [InlineData("Bob", "123", ErrorCode.WeakPassword)]
    public async Task Register_WithInvalidData_IsRejected(string login, string password, ErrorCode expected)
    {
        await using var server = await TestServer.StartAsync();
        using (await TestClient.ConnectAndRegisterAsync(server, "Alice"))
        {
        }

        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            await client.SendAsync(new RegisterMessage(login, password));
            Assert.Equal(expected, (await client.ExpectAsync<ErrorMessage>()).Code);
        }
    }

    [Fact]
    public async Task Commands_WithoutLogin_AreRejected()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            IMessage[] commands =
            [
                new GetProfileMessage("x"),
                new ListRoomsMessage("x"),
                new CreateRoomMessage("x", "room", 2, false),
                new QuickMatchMessage("x"),
                new AddFriendMessage("x", "bob"),
                new ChatMessage("x", "hi"),
            ];

            foreach (var command in commands)
            {
                await client.SendAsync(command);
                Assert.Equal(ErrorCode.NotAuthenticated, (await client.ExpectAsync<ErrorMessage>()).Code);
            }
        }
    }

    [Fact]
    public async Task TokenIsCheckedOnEveryRequest()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        // Чужой и выдуманный токены не принимаются даже на залогиненном соединении.
        foreach (var token in new[] { "forged-token", bob.Token })
        {
            await alice.SendAsync(new GetProfileMessage(token));
            Assert.Equal(ErrorCode.InvalidToken, (await alice.ExpectAsync<ErrorMessage>()).Code);
        }

        await alice.SendAsync(new GetProfileMessage(alice.Token));
        Assert.Equal("Alice", (await alice.ExpectAsync<ProfileMessage>()).Login);
    }

    [Fact]
    public async Task Logout_RevokesToken()
    {
        await using var server = await TestServer.StartAsync();
        using var client = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var oldToken = client.Token;

        await client.SendAsync(new LogoutMessage(oldToken));
        Assert.Equal(PacketType.Logout, (await client.ExpectAsync<AckMessage>()).RequestType);

        await client.SendAsync(new GetProfileMessage(oldToken));
        Assert.Equal(ErrorCode.NotAuthenticated, (await client.ExpectAsync<ErrorMessage>()).Code);

        var again = await client.LoginAsync("Alice");
        Assert.NotEqual(oldToken, again.Token);
    }

    [Fact]
    public async Task TooManyFailedLogins_DisconnectClient()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            for (var i = 0; i < 4; i++)
            {
                await client.SendAsync(new LoginMessage("ghost", "wrong-password"));
                Assert.Equal(ErrorCode.InvalidCredentials, (await client.ExpectAsync<ErrorMessage>()).Code);
            }

            await client.SendAsync(new LoginMessage("ghost", "wrong-password"));
            var received = await client.ExpectClosedAsync();
            Assert.Equal(ErrorCode.TooManyAttempts, Assert.IsType<ErrorMessage>(Assert.Single(received)).Code);
        }
    }

    [Fact]
    public async Task SecondLogin_DisconnectsPreviousConnection()
    {
        await using var server = await TestServer.StartAsync();
        using var first = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var (second, _) = await TestClient.ConnectAndHelloAsync(server);
        using (second)
        {
            await second.LoginAsync("Alice");

            var received = await first.ExpectClosedAsync();
            Assert.IsType<DisconnectMessage>(Assert.Single(received));

            await second.SendAsync(new GetProfileMessage(second.Token));
            await second.ExpectAsync<ProfileMessage>();
        }
    }

    private static async Task<List<string>> QueryListAsync(TestServer server, string sql)
    {
        await using var connection = new NpgsqlConnection(server.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
