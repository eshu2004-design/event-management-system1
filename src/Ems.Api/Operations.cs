using System.Security.Claims;
using Ems.Application;
using Ems.Domain;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Ems.Api;

public record EventForm(string Title, string Description, string Venue, int CategoryId,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset RegistrationDeadline, int Capacity, bool WaitlistEnabled);
public record RoleForm(string Role);
public record AttendanceForm(bool Attended);

public static class Operations
{
    static string UserId(ClaimsPrincipal p) => p.FindFirstValue("sub")!;
    static bool Own(Event e, ClaimsPrincipal p) => p.IsInRole(Roles.SuperAdmin) || e.OrganiserId == UserId(p);
    static IResult Error(string detail, int status = 409) => Results.Problem(detail: detail, statusCode: status);
    static IQueryable<Event> Managed(Database db, ClaimsPrincipal p) =>
        db.Set<Event>().Where(e=>!e.IsDeleted && (p.IsInRole(Roles.SuperAdmin) || e.OrganiserId==UserId(p)));
    static object View(Event e) => new {e.Id,e.Title,e.Description,e.Venue,e.CategoryId,e.StartsAt,e.EndsAt,e.RegistrationDeadline,
        e.Capacity,e.ConfirmedCount,e.WaitlistEnabled,status=e.Status==EventStatus.Published && e.EndsAt<=DateTimeOffset.UtcNow ? "Completed":e.Status.ToString()};
    static bool Valid(EventForm f) => !string.IsNullOrWhiteSpace(f.Title) && f.Title.Length<=160 &&
        !string.IsNullOrWhiteSpace(f.Venue) && f.Venue.Length<=300 && f.Description is {Length:<=4000}
        && f.EndsAt>f.StartsAt && f.RegistrationDeadline<=f.StartsAt && f.StartsAt>DateTimeOffset.UtcNow && f.Capacity is >=1 and <=100000;
    // Acquire the event write lock before reading the count, booking or queue.
    // SQL Server and SQLite hold this lock through the surrounding transaction.
    static async Task<Event?> Lock(Database db, Guid id)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Events SET Capacity=Capacity WHERE Id={id}");
        return await db.Set<Event>().SingleOrDefaultAsync(e=>e.Id==id && !e.IsDeleted);
    }
    static void Notice(Database db, Booking b, string subject)
    {
        db.Add(new Notification{UserId=b.UserId,RelatedEventId=b.EventId,Type="Booking",Subject=subject,Body=subject,CreatedAt=DateTimeOffset.UtcNow,Status="Delivered"});
    }
    static async Task Promote(Database db, Event e, DateTimeOffset now)
    {
        var seats=e.Capacity-e.ConfirmedCount;
        if(seats<=0 || now>=e.RegistrationDeadline || e.Status!=EventStatus.Published) return;
        var waiting=await db.Set<Booking>().Where(b=>b.EventId==e.Id && b.Status==BookingStatus.Waitlisted)
            .OrderBy(b=>b.WaitlistPosition).Take(seats).ToListAsync();
        foreach(var b in waiting)
        {
            if(!e.TryReserve(now)) break;
            b.Promote();
            Notice(db,b,"Your waitlisted booking is confirmed: "+e.Title);
        }
    }

    public static void MapOperations(this WebApplication app)
    {
        var api=app.MapGroup("/api/v1");
        var mg=api.MapGroup("/manage").RequireAuthorization("Manage");
        var participant=api.MapGroup("/participant").RequireAuthorization(Roles.Participant);
        api.MapGet("/categories",async(Database db)=>await db.Set<Category>().OrderBy(x=>x.Name).ToListAsync()).AllowAnonymous();
        api.MapGet("/events",async(Database db)=>{
            var rows=await db.Set<Event>().AsNoTracking().Where(e=>!e.IsDeleted && e.Status==EventStatus.Published).ToListAsync();
            return rows.Where(e=>e.EndsAt>DateTimeOffset.UtcNow).OrderBy(e=>e.StartsAt).Select(View);
        }).AllowAnonymous();
        mg.MapGet("/events",async(Database db,ClaimsPrincipal p)=>(await Managed(db,p).AsNoTracking().ToListAsync()).OrderBy(e=>e.StartsAt).Select(View));
        mg.MapPost("/events",async(EventForm f,Database db,ClaimsPrincipal p)=>{
            if(!Valid(f) || !await db.Set<Category>().AnyAsync(c=>c.Id==f.CategoryId)) return Error("Check the event details, dates and capacity.",400);
            var e=new Event(f.Title,UserId(p),f.CategoryId,f.StartsAt,f.EndsAt,f.RegistrationDeadline,f.Capacity)
                {Description=f.Description.Trim(),Venue=f.Venue.Trim(),WaitlistEnabled=f.WaitlistEnabled};
            db.Add(e); await db.SaveChangesAsync(); return Results.Created("/api/v1/manage/events/"+e.Id,View(e));
        });
        mg.MapPut("/events/{id:guid}",async(Guid id,EventForm f,Database db,ClaimsPrincipal p)=>{
            await using var tx=await db.Database.BeginTransactionAsync();
            var e=await Lock(db,id);
            if(e==null)return Results.NotFound();
            if(!Own(e,p))return Results.Forbid();
            if(!Valid(f) || !await db.Set<Category>().AnyAsync(c=>c.Id==f.CategoryId))return Error("Check event details and dates.",400);
            if(e.Status==EventStatus.Cancelled || e.StartsAt<=DateTimeOffset.UtcNow || f.Capacity<e.ConfirmedCount)return Error("Event is closed or capacity is below existing bookings.");
            e.Revise(f.Title,f.Description,f.Venue,f.CategoryId,f.StartsAt,f.EndsAt,f.RegistrationDeadline,f.Capacity,f.WaitlistEnabled);
            await Promote(db,e,DateTimeOffset.UtcNow); await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(View(e));
        });
        mg.MapPost("/events/{id:guid}/{action}",async(Guid id,string action,Database db,ClaimsPrincipal p)=>{
            await using var tx=await db.Database.BeginTransactionAsync();var e=await Lock(db,id);
            if(e==null)return Results.NotFound();if(!Own(e,p))return Results.Forbid();
            if(e.EndsAt<=DateTimeOffset.UtcNow)return Error("The event is over.");
            if(action=="publish"){
                if(e.Status!=EventStatus.Draft || e.RegistrationDeadline<=DateTimeOffset.UtcNow)return Error("Only an open draft can be published.");
                e.Publish(DateTimeOffset.UtcNow);
            }else if(action=="cancel"){
                if(e.Status==EventStatus.Cancelled)return Error("Event already cancelled.");
                e.Cancel();
                foreach(var b in await db.Set<Booking>().Where(b=>b.EventId==id && b.Status!=BookingStatus.Cancelled).ToListAsync()){
                    if(b.Status==BookingStatus.Confirmed)e.Release();b.Cancel(DateTimeOffset.UtcNow);Notice(db,b,"Event cancelled: "+e.Title);
                }
            }else return Results.NotFound();
            await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(View(e));
        });
        participant.MapPost("/events/{id:guid}/book",async(Guid id,Database db,ClaimsPrincipal p)=>{
            await using var tx=await db.Database.BeginTransactionAsync();var e=await Lock(db,id);var now=DateTimeOffset.UtcNow;var uid=UserId(p);
            if(e==null || e.Status!=EventStatus.Published)return Results.NotFound();
            if(now>=e.RegistrationDeadline)return Error("Registration has closed.");
            var roster=db.Set<Booking>().Where(b=>b.EventId==id && b.Status!=BookingStatus.Cancelled);
            if(await roster.AnyAsync(b=>b.UserId==uid))return Error("You already have an active booking.");
            var b=new Booking{Id=Guid.NewGuid(),EventId=id,UserId=uid,BookedAt=now};
            if(!e.TryReserve(now)){
                if(!e.WaitlistEnabled)return Error("This event is full.");
                b.Wait((await roster.MaxAsync(x=>x.WaitlistPosition)??0)+1);
            }
            db.Add(b);Notice(db,b,b.Status+": "+e.Title);await db.SaveChangesAsync();await tx.CommitAsync();
            return Results.Ok(new {b.Id,status=b.Status.ToString()});
        });
        participant.MapGet("/bookings",async(Database db,ClaimsPrincipal p)=>{
            var rows=await (from b in db.Set<Booking>() join e in db.Set<Event>() on b.EventId equals e.Id
                where b.UserId==UserId(p) select new{b.Id,b.EventId,e.Title,e.StartsAt,e.Venue,b.BookedAt,b.Status,b.Attended,b.WaitlistPosition}).ToListAsync();
            return rows.OrderByDescending(x=>x.BookedAt).Select(x=>new{x.Id,x.EventId,x.Title,x.StartsAt,x.Venue,x.BookedAt,status=x.Status.ToString(),x.Attended,x.WaitlistPosition});
        });
        participant.MapPost("/bookings/{id:guid}/cancel",async(Guid id,Database db,ClaimsPrincipal p)=>{
            var uid=UserId(p);
            var eid=await db.Set<Booking>().Where(b=>b.Id==id && b.UserId==uid).Select(b=>(Guid?)b.EventId).SingleOrDefaultAsync();
            if(eid==null)return Results.NotFound();
            await using var tx=await db.Database.BeginTransactionAsync();var e=(await Lock(db,eid.Value))!;
            var b=await db.Set<Booking>().SingleAsync(b=>b.Id==id);var now=DateTimeOffset.UtcNow;
            var cutoff=await db.Set<AppSetting>().Where(s=>s.Key=="CancellationCutoffHours").Select(s=>s.Value).SingleAsync();
            if(b.Status==BookingStatus.Cancelled || now>=e.StartsAt.AddHours(-int.Parse(cutoff)))return Error("The booking is cancelled or the cancellation window has closed.");
            if(b.Status==BookingStatus.Confirmed)e.Release();b.Cancel(now);Notice(db,b,"Booking cancelled: "+e.Title);
            await db.SaveChangesAsync();await Promote(db,e,now);await db.SaveChangesAsync();await tx.CommitAsync();return Results.NoContent();
        });
        participant.MapGet("/notifications",async(Database db,ClaimsPrincipal p)=>(await db.Set<Notification>().Where(n=>n.UserId==UserId(p)).Select(n=>new{n.Subject,n.CreatedAt}).ToListAsync()).OrderByDescending(n=>n.CreatedAt).Take(50));
        mg.MapGet("/events/{id:guid}/roster",async(Guid id,Database db,ClaimsPrincipal p)=>{
            if(!await Managed(db,p).AnyAsync(e=>e.Id==id))return Results.NotFound();
            var rows=await (from b in db.Set<Booking>() join u in db.Users on b.UserId equals u.Id where b.EventId==id
                select new{b.Id,u.FullName,u.Email,b.Status,b.Attended,b.BookedAt}).ToListAsync();
            return Results.Ok(rows.OrderBy(b=>b.BookedAt).Select(b=>new{b.Id,b.FullName,b.Email,status=b.Status.ToString(),b.Attended}));
        });
        mg.MapPut("/events/{id:guid}/attendance/{bid:guid}",async(Guid id,Guid bid,AttendanceForm f,Database db,ClaimsPrincipal p)=>{
            await using var tx=await db.Database.BeginTransactionAsync();var e=await Lock(db,id);
            if(e==null || !Own(e,p))return Results.NotFound();var b=await db.Set<Booking>().SingleOrDefaultAsync(x=>x.EventId==id && x.Id==bid);
            if(b==null)return Results.NotFound();if(b.Status!=BookingStatus.Confirmed)return Error("Attendance requires a confirmed booking.");
            b.Attended=f.Attended;await db.SaveChangesAsync();await tx.CommitAsync();return Results.NoContent();
        });
        mg.MapGet("/reports",async(Database db,ClaimsPrincipal p)=>await Managed(db,p).Select(e=>new{e.Id,e.Title,e.Capacity,e.ConfirmedCount,
            waitlisted=db.Set<Booking>().Count(b=>b.EventId==e.Id && b.Status==BookingStatus.Waitlisted),
            attended=db.Set<Booking>().Count(b=>b.EventId==e.Id && b.Status==BookingStatus.Confirmed && b.Attended==true)}).ToListAsync());
        var admin=api.MapGroup("/admin").RequireAuthorization(Roles.SuperAdmin);
        admin.MapGet("/users",async(Database db)=>await (from u in db.Users join ur in db.UserRoles on u.Id equals ur.UserId join r in db.Roles on ur.RoleId equals r.Id orderby u.FullName select new{u.Id,u.FullName,u.Email,role=r.Name}).ToListAsync());
        admin.MapPut("/users/{id}/role",async(string id,RoleForm f,Database db,UserManager<Account> users)=>{
            if(f.Role!=Roles.Organiser && f.Role!=Roles.Participant)return Error("Choose Organiser or Participant.",400);
            await using var tx=await db.Database.BeginTransactionAsync();var u=await users.FindByIdAsync(id);if(u==null)return Results.NotFound();
            var roles=await users.GetRolesAsync(u);if(roles.Contains(Roles.SuperAdmin))return Error("Super Admin roles are protected.");
            if(roles.Contains(f.Role))return Results.NoContent();
            if(!(await users.RemoveFromRolesAsync(u,roles)).Succeeded || !(await users.AddToRoleAsync(u,f.Role)).Succeeded || !(await users.UpdateSecurityStampAsync(u)).Succeeded)return Error("Account changed. Retry.");
            await tx.CommitAsync();return Results.NoContent();
        });
    }
}
