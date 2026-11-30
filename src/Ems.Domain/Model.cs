namespace Ems.Domain;

public enum EventStatus
{
    Draft,
    Published,
    Cancelled,
    Completed,
}

public enum BookingStatus
{
    Confirmed,
    Waitlisted,
    Cancelled,
}

public sealed class Event
{
    private Event() { }

    public Event(
        string title,
        string organiserId,
        int categoryId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset deadline,
        int capacity
    )
    {
        if (string.IsNullOrWhiteSpace(title) || endsAt <= startsAt || deadline > startsAt)
            throw new ArgumentException("Check the title and registration dates.");
        Title = title.Trim();
        OrganiserId = organiserId;
        CategoryId = categoryId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        RegistrationDeadline = deadline;
        Resize(capacity);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Title { get; private set; } = "";
    public string Description { get; set; } = "";
    public string OrganiserId { get; private set; } = "";
    public int CategoryId { get; private set; }
    public string Venue { get; set; } = "";
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public DateTimeOffset RegistrationDeadline { get; private set; }
    public int Capacity { get; private set; }
    public int ConfirmedCount { get; private set; }
    public bool WaitlistEnabled { get; set; } = true;
    public bool IsDeleted { get; set; }
    public EventStatus Status { get; private set; }
    public byte[]? RowVersion { get; private set; }

    public void Publish(DateTimeOffset now)
    {
        if (Status != EventStatus.Draft || RegistrationDeadline <= now)
            throw new InvalidOperationException("Only open drafts can be published.");
        Status = EventStatus.Published;
    }

    public void Cancel()
    {
        if (Status is EventStatus.Completed or EventStatus.Cancelled)
            throw new InvalidOperationException("This event is closed.");
        Status = EventStatus.Cancelled;
    }

    public void Revise(string title, string description, string venue, int categoryId,
        DateTimeOffset start, DateTimeOffset end, DateTimeOffset deadline, int capacity, bool waitlist)
    {
        if (Status is EventStatus.Cancelled or EventStatus.Completed)
            throw new InvalidOperationException("This event is closed.");
        Resize(capacity);
        Title = title.Trim();
        Description = description.Trim();
        Venue = venue.Trim();
        CategoryId = categoryId;
        StartsAt = start;
        EndsAt = end;
        RegistrationDeadline = deadline;
        WaitlistEnabled = waitlist;
    }

    public void Release()
    {
        if (ConfirmedCount == 0) throw new InvalidOperationException("No reserved seats.");
        ConfirmedCount--;
    }

    public void Resize(int capacity)
    {
        if (capacity < 1 || capacity < ConfirmedCount)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
    }

    public bool TryReserve(DateTimeOffset now)
    {
        if (
            Status != EventStatus.Published
            || now >= RegistrationDeadline
            || ConfirmedCount >= Capacity
        )
            return false;
        ConfirmedCount++;
        return true;
    }
}

public sealed class Booking
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public required string UserId { get; set; }
    public BookingStatus Status { get; private set; }
    public int? WaitlistPosition { get; set; }
    public DateTimeOffset BookedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public bool? Attended { get; set; }
    public byte[]? RowVersion { get; private set; }

    public void Wait(int position)
    {
        Status = BookingStatus.Waitlisted;
        WaitlistPosition = position;
    }

    public void Promote()
    {
        Status = BookingStatus.Confirmed;
        WaitlistPosition = null;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status == BookingStatus.Cancelled)
            throw new InvalidOperationException("Already cancelled.");
        Status = BookingStatus.Cancelled;
        CancelledAt = now;
        WaitlistPosition = null;
    }
}

public sealed class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = "";
}

public sealed class AppSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public sealed class Notification
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public Guid? RelatedEventId { get; set; }
    public required string Type { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}
