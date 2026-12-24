using System.Reflection;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Domain.Time;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Newsletter;

/// <summary>SEC-16: nobody learns who is subscribed, and nobody unsubscribes someone else.</summary>
[Trait("Category", "Database")]
public sealed class NewsletterDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    private readonly IDistributedCache _cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
    private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();
    private readonly IEmailService _email = DispatchProxy.Create<IEmailService, Mailbox>();
    private readonly string _address = $"{Guid.NewGuid():N}@example.test";

    private Mailbox Mail => (Mailbox)(object)_email;

    [Fact]
    public async Task A_stranger_gets_the_same_answers_for_any_address()
    {
        await using var db = fixture.CreateContext();
        var first = await Newsletter(db).SubscribeAsync(_address, null);
        var again = await Newsletter(db).SubscribeAsync(_address, null);
        Assert.Equal(first.Message, again.Message);

        var known = await Newsletter(db).SendUnsubscribeLinkAsync(_address);
        var unknown = await Newsletter(db).SendUnsubscribeLinkAsync("nobody@example.test");
        Assert.Equal((known.Message, known.ConfirmationSent), (unknown.Message, unknown.ConfirmationSent));
        Assert.Equal([_address], Mail.Sent.Select(m => m.To));
        Assert.True((await Newsletter(db).GetStatusAsync(_address)).IsSubscribed);
    }

    [Fact]
    public async Task The_link_in_the_email_unsubscribes_and_is_not_sent_twice_in_a_row()
    {
        await using var db = fixture.CreateContext();
        await Newsletter(db).SubscribeAsync(_address, null);
        await Newsletter(db).SendUnsubscribeLinkAsync(_address.ToUpperInvariant());
        await Newsletter(db).SendUnsubscribeLinkAsync(_address);
        var body = Assert.Single(Mail.Sent).Body;

        var token = Uri.UnescapeDataString(body.Split("https://store.test/newsletter/unsubscribe?token=")[1].Split('"')[0]);
        Assert.False((await Newsletter(db).UnsubscribeWithTokenAsync(token)).ConfirmationSent);
        Assert.False((await Newsletter(db).GetStatusAsync(_address)).IsSubscribed);
        await Newsletter(db).UnsubscribeWithTokenAsync(token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Newsletter(db).UnsubscribeWithTokenAsync("made-up"));
    }

    [Fact]
    public async Task A_failed_email_does_not_change_the_answer_and_can_be_asked_for_again()
    {
        await using var db = fixture.CreateContext();
        await Newsletter(db).SubscribeAsync(_address, null);
        Mail.Fails = true;
        Assert.True((await Newsletter(db).SendUnsubscribeLinkAsync(_address)).ConfirmationSent);
        Mail.Fails = false;
        await Newsletter(db).SendUnsubscribeLinkAsync(_address);
        Assert.Single(Mail.Sent);
    }

    private NewsletterService Newsletter(AppDbContext db) => new(
        db, new Clock(), _email, _protection, _cache,
        MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = "https://store.test/" }), NullLogger<NewsletterService>.Instance);

    public class Mailbox : DispatchProxy
    {
        public List<(string To, string Body)> Sent { get; } = [];
        public bool Fails { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (Fails)
                return Task.FromException(new IOException("mail server is away"));
            Sent.Add(((string)args![0]!, (string)args[2]!));
            return Task.CompletedTask;
        }
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => UaeDateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
