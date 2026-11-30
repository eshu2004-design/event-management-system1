using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.Api;
using Ems.Application;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace Ems.Api.IntegrationTests;
public class BookingJourney
{
    [Fact]
    public async Task ConcurrentBookingsRespectCapacityOwnershipAndWaitlist()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
        try
        {
            using var factory=new WebApplicationFactory<Program>().WithWebHostBuilder(builder=>{
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:Demo","Data Source="+path+";Pooling=False");
                if(Environment.GetEnvironmentVariable("EMS_TEST_SQL") is string sql)
                {
                    var cs=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql);
                    cs.InitialCatalog+="Bookings";builder.UseSetting("ConnectionStrings:SqlServer",cs.ToString());
                }
            });
            using var client=factory.CreateClient();
            var run=Guid.NewGuid().ToString("N");
            async Task<string> AccountToken(string role,int number)
            {
                using var scope=factory.Services.CreateScope();
                var users=scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
                var mail=$"{run}-{number}@example.test";
                var user=new Account{Email=mail,UserName=mail,FullName="Test "+number};
                Assert.True((await users.CreateAsync(user)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user,role)).Succeeded);
                var token=await scope.ServiceProvider.GetRequiredService<Tokens>().Issue(user);
                return JsonSerializer.SerializeToElement(token).GetProperty("accessToken").GetString()!;
            }
            async Task<HttpResponseMessage> Send(HttpMethod method,string path,string token,object? body=null)
            {
                using var req=new HttpRequestMessage(method,"/api/v1/"+path);
                req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                if(body!=null)req.Content=JsonContent.Create(body);
                return await client.SendAsync(req);
            }
            var owner=await AccountToken(Roles.Organiser,-1);
            var foreign=await AccountToken(Roles.Organiser,-2);
            var participants=new List<string>();
            for(int i=0;i<50;i++)participants.Add(await AccountToken(Roles.Participant,i));
            var start=DateTimeOffset.UtcNow.AddDays(7);
            var form=new EventForm("Concurrency","Test session","Studio",1,start,start.AddHours(1),start.AddDays(-1),10,true);
            var create=await Send(HttpMethod.Post,"manage/events",owner,form);
            Assert.Equal(HttpStatusCode.Created,create.StatusCode);
            var id=(await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var manage=$"manage/events/{id}";
            var book=$"participant/events/{id}/book";
            Assert.Equal(HttpStatusCode.NotFound,(await Send(HttpMethod.Post,book,participants[0])).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await Send(HttpMethod.Post,manage+"/publish",foreign)).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await Send(HttpMethod.Post,manage+"/publish",owner)).StatusCode);
            var receipts=await Task.WhenAll(participants.Select(async token=>{
                var res=await Send(HttpMethod.Post,book,token);res.EnsureSuccessStatusCode();
                var json=await res.Content.ReadFromJsonAsync<JsonElement>();
                return (token,id:json.GetProperty("id").GetGuid(),status:json.GetProperty("status").GetString());
            }));
            Assert.Equal(10,receipts.Count(r=>r.status=="Confirmed"));
            Assert.Equal(40,receipts.Count(r=>r.status=="Waitlisted"));
            Assert.Equal(HttpStatusCode.Conflict,(await Send(HttpMethod.Post,book,participants[0])).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await Send(HttpMethod.Put,manage,owner,form with{Capacity=9})).StatusCode);
            var seat=receipts.First(r=>r.status=="Confirmed");
            Assert.Equal(HttpStatusCode.NotFound,(await Send(HttpMethod.Post,$"participant/bookings/{seat.id}/cancel",receipts.First(r=>r.token!=seat.token).token)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent,(await Send(HttpMethod.Post,$"participant/bookings/{seat.id}/cancel",seat.token)).StatusCode);
            var report=await (await Send(HttpMethod.Get,"manage/reports",owner)).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(10,report[0].GetProperty("confirmedCount").GetInt32());
            Assert.Equal(39,report[0].GetProperty("waitlisted").GetInt32());
            var active=receipts.First(r=>r.status=="Confirmed" && r.id!=seat.id);
            Assert.Equal(HttpStatusCode.NoContent,(await Send(HttpMethod.Put,manage+"/attendance/"+active.id,owner,new{attended=true})).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await Send(HttpMethod.Put,manage,owner,form with{Capacity=11})).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await Send(HttpMethod.Post,manage+"/cancel",owner)).StatusCode);
            var history=await (await Send(HttpMethod.Get,"participant/bookings",active.token)).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Cancelled",history[0].GetProperty("status").GetString());
        }
        finally{File.Delete(path);}
    }
}
