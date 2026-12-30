using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Licensing;
using System.Security.Cryptography;
using System.Net.Http.Json;
using static Gymvoryn.Tests.Database.IdentityTestHost;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    [PostgresFact]
    public async Task ScopedDeviceQuotaAndAttendance()
    {
        await using var admin = await Start(platformFixture: fixture);
        var (path, t, b) = await ActivationAdmin(admin);
        var desk = await admin.Post<Handoff>(path, new NewMachine(b, "Check-in desk"));
        admin.Bearer(null);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var proof = await admin.Post<Challenge>(MachineRoot + "challenge", new ChallengeRequest(t, desk.Id, CommercialSignature.Public(key), "activate", desk.Code!.Split('.')[2]));
        await admin.Post<Snapshot>(MachineRoot + "activate", Sign(proof, key));
        await admin.LoginAs(fixture.ConsoleRoot!);
        string[] features = ["devices", "attendance", "members"];
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "DESK", Features = features, Devices = 1 });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "DESK" }));
        await admin.Post<object>(Platform + "/licenses/" + t, new LicenseControl(0, "policy", Policy: new(2, 20, 0, true, true, 2, features)));
        await using var h = await Start(platformFixture: fixture);
        await h.LoginAs(await h.Owner(t));
        const string devices = Gym + "/gym/devices", attendance = Gym + "/gym/attendance";
        var terminal = new Terminal("Dahua", "ASA1222E", "Example", "192.168.1.25", 443, "HTTP", "Asia/Karachi");
        var input = new ActivityInput(Guid.NewGuid(), b, "register", Installation: desk.Id, Code: "A", Configuration: terminal);
        var race = await Task.WhenAll(h.Client.PostAsJsonAsync(devices, input),
            h.Client.PostAsJsonAsync(devices, input with { Operation = Guid.NewGuid(), Code = "B" }));
        Assert.Single(race, r => r.StatusCode == System.Net.HttpStatusCode.Forbidden);
        var registered = (await race.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<ActivityResult>())!;
        await h.Post<ActivityResult>(devices, registered.Input);
        var edit = new ActivityInput(Guid.NewGuid(), b, "edit", Installation: desk.Id, Device: registered.Input.Operation,
            Expected: registered.Input.Operation, Configuration: terminal with { Name = "Updated" });
        await h.Post<ActivityResult>(devices, edit);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(devices, edit with { Operation = Guid.NewGuid() })).StatusCode);
        var inventory = await admin.Client.GetStringAsync(path + "/inventory");
        Assert.Contains("ASA1222E", inventory);
        Assert.DoesNotContain("192.168", inventory);
        var member = MemberRegistration(b);
        await h.Post<object>(Gym + "/gym/members", member);
        var map = new ActivityInput(Guid.NewGuid(), b, "map", member.Id, desk.Id, registered.Input.Operation, "123");
        await h.Post<ActivityResult>(devices, map);
        Assert.Equal(System.Net.HttpStatusCode.Conflict,
            (await h.Client.PostAsJsonAsync(devices, map with { Operation = Guid.NewGuid() })).StatusCode);
        var check = new ActivityInput(Guid.NewGuid(), b, "in", member.Id, Reason: "Desk");
        Assert.Equal("Denied", (await h.Post<ActivityResult>(attendance, check)).Status);
        await h.Post<ActivityResult>(attendance, check);
        var history = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(attendance + "?branch=" + b);
        Assert.Equal(1, history.GetProperty("total").GetInt32());
        var approved = check with { Operation = Guid.NewGuid(), Override = true, Reason = "Approved synthetic exception" };
        Assert.Equal("Overridden", (await h.Post<ActivityResult>(attendance, approved)).Status);
        var totals = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(attendance + "?branch=" + b + "&member=" + member.Id);
        Assert.Equal(1, totals.GetProperty("summary").GetProperty("unique").GetInt32());
        var correction = new ActivityInput(Guid.NewGuid(), b, "correct", member.Id, Target: approved.Operation, Reason: "Synthetic correction");
        Assert.Equal("Voided", (await h.Post<ActivityResult>(attendance, correction)).Status);
        Assert.Equal(System.Net.HttpStatusCode.Conflict,
            (await h.Client.PostAsJsonAsync(attendance, correction with { Operation = Guid.NewGuid() })).StatusCode);
        Assert.False((await h.Client.GetAsync(attendance + "?branch=" + Guid.NewGuid())).IsSuccessStatusCode);
        Assert.False((await admin.Client.GetAsync(attendance + "?branch=" + b)).IsSuccessStatusCode);
        var rule=new VisitChange(b,Guid.NewGuid(),member.Id,0,new(1));
        await h.Post<object>(Gym+"/gym/access/visits",rule);
        await h.Post<object>(Gym+"/gym/access/visits",rule);
        var concurrent=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>
            h.Post<ActivityResult>(attendance,approved with {Operation=Guid.NewGuid()})));
        Assert.Single(concurrent,x=>x.Status=="Overridden");
        Assert.Single(concurrent,x=>x.Status=="Denied" && x.Decision=="daily_limit");
        const string access = Gym + "/gym/access";
        await h.Post<ActivityResult>(devices, edit with { Operation=Guid.NewGuid(), Expected=edit.Operation,
            Configuration=new("ZKTeco","C3-100","Synthetic panel","192.168.1.25",443,"Controller SDK","Asia/Karachi") });
        var enroll=new Gymvoryn.Devices.Core.EnrollmentRequest(Guid.NewGuid(),b,map.Operation,0,
            "request",Gymvoryn.Devices.Core.Factors.Fingerprint);
        var enrollment=Gym+"/gym/access/enrollment";
        await h.Post<object>(enrollment,enroll);
        await h.Post<object>(enrollment,enroll);
        Assert.False((await h.Client.PostAsJsonAsync(enrollment,enroll with {Branch=Guid.NewGuid()})).IsSuccessStatusCode);
        Assert.False((await admin.Client.PostAsJsonAsync(enrollment,enroll)).IsSuccessStatusCode);
        var policy = ControllerTestsPolicy.Plan(b,desk.Id,registered.Input.Operation,member.Id);
        await h.Post<object>(access,policy);
        await h.Post<object>(access,policy);
        Assert.Equal(System.Net.HttpStatusCode.Conflict,(await h.Client.PostAsJsonAsync(access,
            policy with {Operation=Guid.NewGuid()})).StatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(access,policy with {Branch=Guid.NewGuid()})).IsSuccessStatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(access,policy with {Installation=Guid.NewGuid()})).IsSuccessStatusCode);
        var directory = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(access+"?branch="+b);
        Assert.Equal(1,directory.GetProperty("panels")[0].GetProperty("plan").GetProperty("version").GetInt32());
        var result = await h.Post<System.Text.Json.JsonElement>(access+"/preview",
            new AccessPreview(b,registered.Input.Operation,member.Id,1,"Main",new(2026,1,5,23,0,0)));
        Assert.Equal("no_membership",result.GetProperty("reason").GetString());
        Assert.Equal("eligible",result.GetProperty("access").GetString());
        var totalsByPanel = await admin.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(path+"/inventory");
        Assert.Equal(1,totalsByPanel[0].GetProperty("controllers").GetInt32());
        Assert.Equal(1,totalsByPanel[0].GetProperty("doors").GetInt32());
        Assert.DoesNotContain(member.Id.ToString(),totalsByPanel.ToString());
        Assert.DoesNotContain("Morning",totalsByPanel.ToString());
        Assert.False((await admin.Client.GetAsync(access+"?branch="+b)).IsSuccessStatusCode);
    }
}
