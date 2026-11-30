using Ems.Domain;
using Xunit;

namespace Ems.Domain.Tests;

public class EventTests
{
    readonly DateTimeOffset now = DateTimeOffset.UtcNow;

    Event Draft(int capacity = 2) =>
        new(
            "Engineering meetup",
            "organiser",
            1,
            now.AddDays(2),
            now.AddDays(3),
            now.AddDays(1),
            capacity
        );

    [Fact]
    public void OnlyDraftCanPublish()
    {
        var e = Draft();
        e.Publish(now);
        Assert.Throws<InvalidOperationException>(() => e.Publish(now));
    }

    [Fact]
    public void ClosedRegistrationCannotPublish() =>
        Assert.Throws<InvalidOperationException>(() => Draft().Publish(now.AddDays(1)));

    [Fact]
    public void CancelClosesReservations()
    {
        var e = Draft();
        e.Publish(now);
        e.Cancel();
        Assert.False(e.TryReserve(now));
    }

    [Fact]
    public void ConfirmationsBoundCapacity()
    {
        var e = Draft();
        e.Publish(now);
        Assert.True(e.TryReserve(now));
        Assert.True(e.TryReserve(now));
        Assert.False(e.TryReserve(now));
        Assert.Throws<ArgumentOutOfRangeException>(() => e.Resize(1));
    }

    [Fact]
    public void CapacityMustBePositive() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Draft(0));

    [Fact]
    public void BookingCancellationRecordsTime()
    {
        var b = new Booking { UserId = "p" };
        b.Cancel(now);
        Assert.Equal(now, b.CancelledAt);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
    }
}
