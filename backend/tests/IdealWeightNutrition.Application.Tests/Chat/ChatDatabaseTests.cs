using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Chat;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Chat;

[Trait("Category", "Database")]
public sealed class ChatDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    private readonly Presence _presence = new();
    private readonly IChatRealtime _realtime = NoOp<IChatRealtime>.Create();
    private readonly IEmailService _mail = NoOp<IEmailService>.Create();
    private readonly Clock _clock = new();

    [Fact]
    public async Task A_guest_and_staff_write_to_each_other()
    {
        var guest = Guest();
        await using var db = fixture.CreateContext();
        var first = await Chats(db).StartAsync(guest, Start("  Is it <b>halal</b>?  ", page: "/product/5?x=1"));
        Assert.Equal(("Is it <b>halal</b>?", false), (first.Text, first.FromStaff));
        Assert.Equal(DateTimeKind.Utc, first.SentAt.Kind);
        var id = (await Chats(db).FindOwnIdAsync(guest))!.Value;

        var before = (await Chats(db).GetAsync(id, null))!.Conversation;
        Assert.Equal(("Sam", "/product/5", 1, false), (before.CustomerName, before.Page, before.Unread, before.HasAccount));

        var staff = await UserAsync("Sara Ahmed");
        var reply = await Chats(db).ReplyAsync(id, staff, Send("Yes, it is."));
        Assert.Equal((true, "Sara"), (reply!.FromStaff, reply.StaffName));

        var own = await Chats(db).GetOwnAsync(guest, null);
        Assert.Equal(["Is it <b>halal</b>?", "Yes, it is."], own.Messages.Select(m => m.Text));
        Assert.True(own.StaffReadId >= first.Id);
        Assert.True(own.CustomerReadId < reply.Id);
        Assert.Equal(0, (await Chats(db).GetAsync(id, null))!.Conversation.Unread);
        Assert.Equal(2, NoOp<IChatRealtime>.Calls(_realtime).Count(c => c.Method == nameof(IChatRealtime.MessageAsync)));
    }

    [Fact]
    public async Task Nobody_opens_a_chat_without_its_key()
    {
        var guest = Guest();
        await using var db = fixture.CreateContext();
        await Chats(db).StartAsync(guest, Start("Private"));

        foreach (var stranger in new[] { Guest(), new ChatCustomer(null, null), new ChatCustomer(null, "short"), new ChatCustomer(await UserAsync("Other"), null) })
        {
            var seen = await Chats(db).GetOwnAsync(stranger, null);
            Assert.False(seen.Started);
            Assert.Empty(seen.Messages);
            Assert.Null(await Chats(db).SendAsync(stranger, Send("Hello")));
        }

        var stored = await db.ChatConversations.AsNoTracking().SingleAsync(c => c.GuestKeyHash == ChatService.GuestKeyHash(guest.GuestKey));
        Assert.NotEqual(guest.GuestKey, stored.GuestKeyHash);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Chats(db).StartAsync(new ChatCustomer(null, null), Start("No key")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Chats(db).StartAsync(Guest(), Start("No name", name: " ")));
    }

    [Fact]
    public async Task The_same_message_sent_at_once_is_stored_once()
    {
        var guest = Guest();
        var request = Start("Hello");
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            await using var own = fixture.CreateContext();
            return await Chats(own).StartAsync(guest, request);
        })));

        Assert.Single(answers.Select(a => a.Id).Distinct());
        await using var db = fixture.CreateContext();
        Assert.Single((await Chats(db).GetOwnAsync(guest, null)).Messages);
    }

    [Fact]
    public async Task A_guest_who_signs_in_keeps_the_chat_and_the_key_stops_working()
    {
        var guest = Guest();
        var user = await UserAsync("Mona Ali");
        await using var db = fixture.CreateContext();
        await Chats(db).StartAsync(guest, Start("As a guest"));

        var own = await Chats(db).GetOwnAsync(guest with { UserId = user }, null);
        Assert.Equal("As a guest", Assert.Single(own.Messages).Text);
        Assert.False((await Chats(db).GetOwnAsync(guest, null)).Started);

        // Later, as a guest on another device, then signed in there too.
        var second = Guest();
        await Chats(db).StartAsync(second, Start("From my phone"));
        var secondId = await Chats(db).FindOwnIdAsync(second);
        var both = await Chats(db).GetOwnAsync(second with { UserId = user }, null);
        Assert.Equal(["As a guest", "From my phone"], both.Messages.Select(m => m.Text));
        Assert.False(await db.ChatConversations.AnyAsync(c => c.Id == secondId));
        var chat = await db.ChatConversations.AsNoTracking().SingleAsync(c => c.UserId == user);
        Assert.Equal("Mona Ali", chat.CustomerName);
        Assert.Equal(2, (await Chats(db).GetAsync(chat.Id, null))!.Conversation.Unread);
    }

    [Fact]
    public async Task The_inbox_finds_open_unread_and_closed_chats()
    {
        var word = Guid.NewGuid().ToString("N");
        await using var db = fixture.CreateContext();
        var guest = Guest();
        await Chats(db).StartAsync(guest, Start($"About {word}"));
        var id = (await Chats(db).FindOwnIdAsync(guest))!.Value;

        Assert.Equal((1, 1, 0), await FoundAsync());
        Assert.True(await Chats(db).CountUnreadAsync() >= 1);

        // A mark beyond the chat's own messages stops at the newest one.
        Assert.True(await Chats(db).MarkReadAsync(id, int.MaxValue));
        Assert.Equal((1, 0, 0), await FoundAsync());

        Assert.True(await Chats(db).SetClosedAsync(id, true));
        Assert.Equal((0, 0, 1), await FoundAsync());

        // The customer writes again: open, and unread, because the mark did not run ahead.
        await Chats(db).SendAsync(guest, new SendChatMessageRequest { Text = "One more thing", ClientId = "more", Language = "ar" });
        Assert.Equal("ar", (await Chats(db).GetAsync(id, null))!.Conversation.Language);
        Assert.Equal((1, 1, 0), await FoundAsync());

        Assert.False(await Chats(db).SetClosedAsync(int.MaxValue, true));
        Assert.Null(await Chats(db).ReplyAsync(int.MaxValue, "x", Send("Hi")));

        async Task<(int, int, int)> FoundAsync()
        {
            async Task<int> In(string filter) => (await Chats(db).ListAsync(new ChatListQuery { Filter = filter, Search = word })).TotalCount;
            return (await In("open"), await In("unread"), await In("closed"));
        }
    }

    [Fact]
    public async Task Long_chats_come_in_parts()
    {
        var guest = Guest();
        await using var db = fixture.CreateContext();
        await Chats(db).StartAsync(guest, Start("0"));
        for (var i = 1; i <= ChatService.MessagesPerPage; i++)
            await Chats(db).SendAsync(guest, Send($"{i}"));

        var newest = await Chats(db).GetOwnAsync(guest, null);
        Assert.True(newest.HasOlder);
        Assert.Equal(("1", "50"), (newest.Messages[0].Text, newest.Messages[^1].Text));
        var older = await Chats(db).GetOwnAsync(guest, newest.Messages[0].Id);
        Assert.False(older.HasOlder);
        Assert.Equal("0", Assert.Single(older.Messages).Text);
    }

    [Fact]
    public async Task Someone_who_left_gets_one_email_until_they_come_back()
    {
        var guest = Guest();
        var address = $"{Guid.NewGuid():N}@example.test";
        await using var db = fixture.CreateContext();
        await Chats(db).StartAsync(guest, Start("Hello", email: address));
        var id = (await Chats(db).FindOwnIdAsync(guest))!.Value;
        var staff = await UserAsync("staff@example.test");
        var reply = await Chats(db).ReplyAsync(id, staff, Send("It costs < 100"));
        Assert.Null(reply!.StaffName);

        await EmailsAsync(0);
        _clock.UtcNow += TimeSpan.FromMinutes(3);
        _presence.Online.Add(id);
        await EmailsAsync(0);
        _presence.Online.Clear();
        await EmailsAsync(1);
        Assert.Contains("It costs &lt; 100", (string)Sent()[0].Args[2]!);

        await Chats(db).ReplyAsync(id, staff, Send("Anything else?"));
        _clock.UtcNow += TimeSpan.FromMinutes(3);
        await EmailsAsync(1);

        await Chats(db).MarkOwnReadAsync(guest, int.MaxValue);
        await Chats(db).ReplyAsync(id, staff, Send("Back again"));
        _clock.UtcNow += TimeSpan.FromMinutes(3);
        await EmailsAsync(2);

        List<(string Method, object?[] Args)> Sent() =>
            NoOp<IEmailService>.Calls(_mail).Where(c => (string)c.Args[0]! == address).ToList();

        async Task EmailsAsync(int expected)
        {
            await new ChatReplyEmails(db, _presence, _mail, _clock, MsOptions.Create(new AppUrlOptions())).SendAsync(default);
            Assert.Equal(expected, Sent().Count);
        }
    }

    [Theory]
    [InlineData("/shop?q=x", "/shop")]
    [InlineData("//evil.test", null)]
    [InlineData("/\\evil.test", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(null, null)]
    public void Only_pages_of_the_shop_are_shown_to_staff(string? page, string? shown) => Assert.Equal(shown, ChatPages.PageOf(page));

    /// <summary>The script that creates the tables on the live database fits the code, and may run twice.</summary>
    [Fact]
    public async Task The_script_creates_what_the_code_expects()
    {
        const string script = "backend/sql/2026-12-live-chat.sql";
        var own = new LocalDbFixture();
        await own.InitializeAsync();
        try
        {
            await using var db = own.CreateContext();
            await db.Database.ExecuteSqlRawAsync("DROP TABLE ChatMessages; DROP TABLE ChatConversations;");
            Assert.Contains(script, await Api.DatabaseInitializer.FindMissingScriptsAsync(db, default));
            await Api.DatabaseInitializer.EnsureLiveChatAsync(db, NullLogger.Instance);
            await Api.DatabaseInitializer.EnsureLiveChatAsync(db, NullLogger.Instance);
            Assert.DoesNotContain(script, await Api.DatabaseInitializer.FindMissingScriptsAsync(db, default));

            var request = Start("Hello");
            var guest = Guest();
            await Chats(db).StartAsync(guest, request);
            await Chats(db).StartAsync(guest, request);
            await Chats(db).StartAsync(Guest(), request);
            Assert.Equal(2, await db.ChatMessages.CountAsync());
            await db.ChatConversations.ExecuteDeleteAsync();
            Assert.Equal(0, await db.ChatMessages.CountAsync());
        }
        finally
        {
            await own.DisposeAsync();
        }
    }

    private ChatService Chats(AppDbContext db) => new(db, _presence, _realtime, _clock);

    private static ChatCustomer Guest() => new(null, (Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"))[..43]);

    private static StartChatRequest Start(string text, string? name = "Sam", string? email = null, string? page = null) =>
        new() { Name = name, Email = email, Text = text, ClientId = Guid.NewGuid().ToString(), Language = "en", Page = page };

    private static SendChatMessageRequest Send(string text) => new() { Text = text, ClientId = Guid.NewGuid().ToString() };

    private async Task<string> UserAsync(string name)
    {
        await using var db = fixture.CreateContext();
        var user = new ApplicationUser { UserName = Guid.NewGuid().ToString("N"), Name = name, Email = $"{Guid.NewGuid():N}@example.test" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private sealed class Presence : IChatPresence
    {
        public HashSet<int> Online { get; } = [];
        public bool StaffOnline => true;
        public bool CustomerOnline(int conversationId) => Online.Contains(conversationId);
        public string? CustomerPage(int conversationId) => null;
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => UtcNow.AddHours(4);
        public DateTime UtcNow { get; set; } = DateTime.UtcNow;
    }
}
