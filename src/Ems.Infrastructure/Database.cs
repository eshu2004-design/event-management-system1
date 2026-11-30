using Ems.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Ems.Infrastructure;

public sealed class Account : IdentityUser
{
    public required string FullName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Session
{
    public required string Hash { get; set; }
    public required string UserId { get; set; }
    public required string SecurityStamp { get; set; }
    public DateTime ExpiresUtc { get; set; }
}

public sealed class Database(DbContextOptions<Database> options)
    : IdentityDbContext<Account>(options)
{
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Session>().HasKey(x => x.Hash);
        b.Entity<Session>().Property(x => x.Hash).HasMaxLength(64);
        b.Entity<Session>().HasOne<Account>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Category>().HasIndex(x => x.Name).IsUnique();
        string[] names = ["Conference", "Training", "Workshop", "Webinar", "Hackathon", "Cultural"];
        b.Entity<Category>()
            .HasData(names.Select((name, i) => new Category { Id = i + 1, Name = name }));
        var events = b.Entity<Event>();
        events.ToTable("Events", t =>
            t.HasCheckConstraint(
                "CK_Events_Seats",
                "Capacity > 0 AND ConfirmedCount >= 0 AND ConfirmedCount <= Capacity"
            )
        );
        events.HasIndex(x => new { x.Status, x.StartsAt });
        events.Property(x => x.RowVersion).IsRowVersion();
        events
            .HasOne<Account>()
            .WithMany()
            .HasForeignKey(x => x.OrganiserId)
            .OnDelete(DeleteBehavior.Restrict);
        events.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
        var bookings = b.Entity<Booking>();
        bookings.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        bookings
            .HasIndex(x => new { x.EventId, x.UserId })
            .IsUnique()
            .HasFilter("[Status] <> 'Cancelled'");
        bookings.HasIndex(x => new { x.UserId, x.Status });
        bookings.Property(x => x.RowVersion).IsRowVersion();
        bookings.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId);
        bookings
            .HasOne<Account>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<Notification>().HasOne<Account>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Notification>()
            .HasOne<Event>()
            .WithMany()
            .HasForeignKey(x => x.RelatedEventId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<AppSetting>().HasKey(x => x.Key);
        b.Entity<AppSetting>()
            .HasData(new AppSetting { Key = "CancellationCutoffHours", Value = "24" });
    }
}
