using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class DuplicateWindowTests
{
    [Fact(DisplayName = "Duplicate window: the FOM and FCM of a daily flight, identical a year later, open and close the flight again")]
    public async Task Fom_and_fcm_a_year_later_are_new_messages()
    {
        using var db = TestDbContextFactory.Create();
        var fom = BcmText("FOM", V, F);
        var fcm = BcmText("FCM", V, F);
        await SendAsync(db, fom, T0);
        await SendAsync(db, fcm, T0.AddHours(1));

        var nextFom = await SendAsync(db, fom, T0.AddYears(1));
        Check.True(!nextFom.IsDuplicate, "A year later the same FOM text is a new message.");
        // With a full flight date this is a second flight row, without one the same row again.
        var flight = await db.ParsedDepartureFlights.SingleAsync(f => f.LastTextMessageId == nextFom.Id, TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Open, flight.State, "Opened again.");

        var nextFcm = await SendAsync(db, fcm, T0.AddYears(1).AddHours(1));
        Check.True(!nextFcm.IsDuplicate, "A year later the same FCM text is a new message.");
        Check.Equal(FlightState.Closed, flight.State, "Closed again.");
    }

    private static readonly TimeSpan _window = new DuplicateDetectionOptions().Window;

    [Theory(DisplayName = "Duplicate window: for every message type a resend inside the window is a duplicate, after it a new message")]
    [InlineData("BSM", null)]
    [InlineData("BSM", "CHG")]
    [InlineData("BSM", "DEL")]
    [InlineData("BPM", null)]
    [InlineData("BUM", null)]
    [InlineData("BCM", "FOM")]
    [InlineData("BCM", "FCM")]
    [InlineData("BCM", "DBM")]
    public async Task Window_applies_to_every_message_type(string type, string? subType)
    {
        using var db = TestDbContextFactory.Create();
        var raw = type == "BCM"
            ? Build(type, subType, NativeNewLine, V, F)
            : Build(type, subType, NativeNewLine, V, F, N1, P);

        var first = await SendAsync(db, raw, T0);
        var atTheEdge = await SendAsync(db, raw, T0 + _window);
        var later = T0 + _window + _window + TimeSpan.FromSeconds(1);
        var after = await SendAsync(db, raw, later);

        Check.True(atTheEdge.IsDuplicate && atTheEdge.Id == first.Id, "Exactly one window later it is still a resend.");
        Check.True(!after.IsDuplicate && after.Id != first.Id, "Past the window it is a new message.");
        var rows = await db.TextMessages.OrderBy(m => m.DedupSequence).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([0, 1], rows.Select(m => m.DedupSequence), "One row per application.");
        Check.SequenceEqual([1, 0], rows.Select(m => m.DuplicateCount), "The resend is counted on the row it repeated.");
        var applied = await db.DepartureBaggageEvents.OrderBy(e => e.TextMessageId).Select(e => e.TextMessageId).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([first.Id, after.Id], applied, "Each row was applied once.");
    }

    [Fact(DisplayName = "Duplicate window: a retransmitted FOM after the FCM does not reopen the flight")]
    public async Task Retransmission_is_not_applied_twice()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BcmText("FOM", V, F), T0);
        await SendAsync(db, BcmText("FCM", V, F), T0.AddHours(1));

        var again = await SendAsync(db, BcmText("FOM", V, F), T0 + _window);

        Check.True(again.IsDuplicate, "Retransmission.");
        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Closed, flight.State, "Still closed.");
        Check.Equal(2, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "No third event.");
    }

    [Fact(DisplayName = "Duplicate window: every resend restarts the window, and later copies count on the newest row")]
    public async Task Window_is_measured_from_the_last_receipt()
    {
        using var db = TestDbContextFactory.Create();
        var raw = BsmText(V, F, N1, P);
        var day = TimeSpan.FromDays(1);
        var first = await SendAsync(db, raw, T0);
        Check.True((await SendAsync(db, raw, T0 + 6 * day)).IsDuplicate, "Day 6.");
        Check.True((await SendAsync(db, raw, T0 + 12 * day)).IsDuplicate, "Day 12: six days after the last copy.");

        var second = await SendAsync(db, raw, T0 + 30 * day);
        var third = await SendAsync(db, raw, T0 + 60 * day);
        var resend = await ReceiveAsync(db, raw, T0 + 61 * day);

        Check.True(!second.IsDuplicate && !third.IsDuplicate && second.Id != first.Id, "New after each silence.");
        Check.True(resend.IsDuplicate && resend.Id == third.Id, "A resend repeats the newest row.");
        var sequences = await db.TextMessages.OrderBy(m => m.Id).Select(m => m.DedupSequence).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([0, 1, 2], sequences, "The sequence counts the applications.");
    }

    [Fact(DisplayName = "Duplicate window: the configured length is used")]
    public async Task Window_is_configurable()
    {
        using var db = TestDbContextFactory.Create();
        var raw = BsmText(V, F, N1, P);
        var window = TimeSpan.FromHours(1);
        await ReceiveAsync(db, raw, T0, window: window);

        Check.True((await ReceiveAsync(db, raw, T0.AddMinutes(60), window: window)).IsDuplicate, "Within one hour.");
        Check.True(!(await ReceiveAsync(db, raw, T0.AddMinutes(121), window: window)).IsDuplicate, "After one hour.");
    }

    [Fact(DisplayName = "Duplicate window: the API reads DuplicateDetection:Window, defaulting to 7 days, and refuses a window that is not positive")]
    public void Api_binds_and_validates_the_window()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        Check.Equal(TimeSpan.FromDays(7), factory.Services.GetRequiredService<IOptions<DuplicateDetectionOptions>>().Value.Window, "appsettings.json.");

        using var configured = new ApiFactory(removeProcessingService: true).WithWebHostBuilder(b => b.UseSetting("DuplicateDetection:Window", "2.12:00:00"));
        Check.Equal(TimeSpan.FromHours(60), configured.Services.GetRequiredService<IOptions<DuplicateDetectionOptions>>().Value.Window, "Override.");

        using var invalid = new ApiFactory(removeProcessingService: true).WithWebHostBuilder(b => b.UseSetting("DuplicateDetection:Window", "00:00:00"));
        Assert.Throws<OptionsValidationException>(() => invalid.Services);
    }
}
