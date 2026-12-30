using System.Reflection;
using System.Security.Claims;
using IdealWeightNutrition.Api.Hubs;
using IdealWeightNutrition.Api.Services;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace IdealWeightNutrition.Application.Tests.Chat;

/// <summary>Who may listen to what on the live connection.</summary>
public sealed class ChatHubTests
{
    private readonly ChatPresence _presence = new();
    private readonly List<string> _sent = [];
    private readonly List<string> _joined = [];

    [Theory]
    [InlineData(null, false)]
    [InlineData("Customer", false)]
    [InlineData("Company", false)]
    [InlineData("Employee", true)]
    [InlineData("Admin", true)]
    public async Task Only_staff_hear_all_chats(string? role, bool allowed)
    {
        var hub = Hub("a", role);
        Assert.Equal(allowed, await hub.JoinAsStaff());
        Assert.Equal(allowed, _joined.Contains($"a>{ChatHub.StaffGroup}"));
        Assert.Equal(allowed, _presence.StaffOnline);

        await hub.OnDisconnectedAsync(null);
        Assert.False(_presence.StaffOnline);
    }

    [Fact]
    public async Task A_customer_hears_only_the_chat_of_their_key()
    {
        var hub = Hub("a", null);
        Assert.False(await hub.JoinAsCustomer("wrong", "/shop"));
        Assert.Empty(_joined);
        Assert.True(await hub.JoinAsCustomer("right", "/shop?x=1"));
        Assert.Equal([$"a>{ChatHub.ChatGroup(7)}"], _joined);
        Assert.True(_presence.CustomerOnline(7));
        Assert.Equal("/shop", _presence.CustomerPage(7));

        // Another chat's number is of no use: staff are told about the customer's own.
        _sent.Clear();
        await hub.Typing(99);
        Assert.Equal([$"{ChatHub.StaffGroup}:typing:7"], _sent);

        await hub.OnDisconnectedAsync(null);
        Assert.False(_presence.CustomerOnline(7));
    }

    [Fact]
    public async Task One_connection_can_not_ask_for_chats_without_end()
    {
        var hub = Hub("a", null);
        for (var i = 0; i < 30; i++)
            await hub.JoinAsCustomer("wrong", null);
        Assert.False(await hub.JoinAsCustomer("right", null));
    }

    private ChatHub Hub(string connection, string? role)
    {
        var chats = Proxy<IChatService>((method, args) => method switch
        {
            nameof(IChatService.FindOwnIdAsync) => Task.FromResult(((ChatCustomer)args[0]!).GuestKey == "right" ? (int?)7 : null),
            nameof(IChatService.StaffNameAsync) => Task.FromResult<string?>("Sara"),
            _ => null
        });
        return new ChatHub(chats, _presence)
        {
            Context = new Caller(connection, role),
            Groups = Proxy<IGroupManager>((method, args) =>
            {
                if (method == nameof(IGroupManager.AddToGroupAsync))
                    _joined.Add($"{args[0]}>{args[1]}");
                return Task.CompletedTask;
            }),
            Clients = Proxy<IHubCallerClients>((method, args) => Proxy<IClientProxy>((_, message) =>
            {
                _sent.Add($"{(args.Length > 0 ? args[0] : method)}:{message[0]}:{((object?[])message[1]!)[0]}");
                return Task.CompletedTask;
            }))
        };
    }

    private static T Proxy<T>(Func<string, object?[], object?> answer) where T : class
    {
        var proxy = DispatchProxy.Create<T, Answers>();
        ((Answers)(object)proxy).Answer = answer;
        return proxy;
    }

    public class Answers : DispatchProxy
    {
        internal Func<string, object?[], object?> Answer { get; set; } = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Answer(method!.Name, args ?? []);
    }

    private sealed class Caller(string connection, string? role) : HubCallerContext
    {
        public override string ConnectionId => connection;
        public override string? UserIdentifier => null;
        public override ClaimsPrincipal? User { get; } = role is null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, "u"), new(ClaimTypes.Role, role)], "test"));
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => default;
        public override void Abort() { }
    }
}
