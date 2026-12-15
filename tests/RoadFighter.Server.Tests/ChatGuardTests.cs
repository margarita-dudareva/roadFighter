using RoadFighter.Server.Sessions;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Фильтр чатов: длина, не больше 5 сообщений за 10 секунд, без повторов подряд.</summary>
public class ChatGuardTests
{
    [Fact]
    public void Guard_LimitsBurstAndAllowsAfterWindow()
    {
        long now = 0;
        var guard = new ChatGuard(() => now);
        for (var i = 0; i < ChatGuard.BurstLimit; i++)
        {
            Assert.Null(guard.Check(i % 2 == 0 ? ChatChannel.Lobby : ChatChannel.Room, $"сообщение {i}"));
            now += 100;
        }

        var spam = guard.Check(ChatChannel.Lobby, "ещё одно");
        Assert.Equal(ErrorCode.ChatSpam, spam?.Code);

        now = (long)ChatGuard.BurstWindow.TotalMilliseconds; // самое первое сообщение вышло из окна
        Assert.Null(guard.Check(ChatChannel.Lobby, "ещё одно"));
    }

    [Fact]
    public void Guard_RejectsRepeatInSameChannelOnly()
    {
        long now = 0;
        var guard = new ChatGuard(() => now);
        Assert.Null(guard.Check(ChatChannel.Lobby, "привет"));
        Assert.Equal(ErrorCode.ChatSpam, guard.Check(ChatChannel.Lobby, "ПРИВЕТ")?.Code);
        Assert.Null(guard.Check(ChatChannel.Room, "привет"));

        now = (long)ChatGuard.RepeatWindow.TotalMilliseconds;
        Assert.Null(guard.Check(ChatChannel.Lobby, "привет"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void Guard_RejectsEmptyAndTooLong(string raw)
    {
        var guard = new ChatGuard(() => 0);
        Assert.Equal(ErrorCode.InvalidChatMessage, guard.Check(ChatChannel.Lobby, ChatGuard.Clean(raw))?.Code);
        Assert.Equal(ErrorCode.InvalidChatMessage,
            guard.Check(ChatChannel.Lobby, new string('a', ProtocolConstants.MaxChatLength + 1))?.Code);
        // отклонённые сообщения в лимит не засчитываются
        for (var i = 0; i < ChatGuard.BurstLimit; i++)
            Assert.Null(guard.Check(ChatChannel.Lobby, $"ok {i}"));
    }

    [Fact]
    public async Task LobbyChat_IsCleanedAndSpamIsRejected()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new ChatMessage(alice.Token, "  всем\nпривет  "));
        var expected = new ChatBroadcastMessage(alice.UserId, "Alice", "всем привет");
        Assert.Equal(expected, await bob.WaitForAsync<ChatBroadcastMessage>());

        await alice.SendAsync(new ChatMessage(alice.Token, new string('a', ProtocolConstants.MaxChatLength + 1)));
        Assert.Equal(ErrorCode.InvalidChatMessage, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new ChatMessage(alice.Token, "всем привет"));
        Assert.Equal(ErrorCode.ChatSpam, (await alice.WaitForAsync<ErrorMessage>()).Code);

        for (var i = 1; i < ChatGuard.BurstLimit; i++)
            await alice.SendAsync(new ChatMessage(alice.Token, $"сообщение {i}"));
        await alice.SendAsync(new ChatMessage(alice.Token, "лишнее"));
        var spam = await alice.WaitForAsync<ErrorMessage>();
        Assert.Equal(ErrorCode.ChatSpam, spam.Code);
        Assert.StartsWith("Слишком часто", spam.Message);

        // до Боба дошли все разрешённые сообщения, а «лишнее» — нет
        for (var i = 1; i < ChatGuard.BurstLimit; i++)
            Assert.Equal($"сообщение {i}", (await bob.WaitForAsync<ChatBroadcastMessage>()).Text);
        await bob.SendAsync(new EchoMessage("эхо"));
        await bob.WaitForAsync<IMessage>(message =>
        {
            Assert.False(message is ChatBroadcastMessage { Text: "лишнее" });
            return message is EchoMessage;
        });
    }
}
