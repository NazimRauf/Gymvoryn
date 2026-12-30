using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Domain.Members;
using Gymvoryn.Sync;
using Gymvoryn.Devices.Core;
using Gymvoryn.Licensing;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using static Gymvoryn.Tests.Database.PostgresFixture;
using static Gymvoryn.Tests.Database.IdentityTestHost;
namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private static MemberEdit MemberRegistration(Guid branch) => new(Guid.NewGuid(), Guid.NewGuid(), branch, 0, "create",
    new("Synthetic Athlete", new("03000000000", null, null, null), AdultConfirmed: true), Status: MemberStatus.Active);
    [PostgresFact]
    public async Task MemberOfflineRoundtrip()
    {
        using var signer = new TemporarySigner();
        await using var admin = await Start(platformFixture: fixture, signer: signer);
        var (path, t, b) = await ActivationAdmin(admin);
        var desk = await admin.Post<Handoff>(path, new NewMachine(b, "Members desk"));
        admin.Bearer(null);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var proof = await admin.Post<Challenge>(MachineRoot + "challenge", new ChallengeRequest(t, desk.Id, CommercialSignature.Public(key), "activate", desk.Code!.Split('.')[2]));
        var snapshot = await admin.Post<Snapshot>(MachineRoot + "activate", Sign(proof, key));
        await LocalActivation.Bind(await SetupTarget(false, members: true), snapshot, "Synthetic", default);
        await admin.LoginAs(fixture.ConsoleRoot!);
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "OFFLINE", Features = ["members", "staff", "memberships", "finance", "devices", "attendance"], Members = 2, Devices = 4 });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "OFFLINE" }));
        var route = Platform + "/licenses/" + t;
        await admin.Post<object>(route, new LicenseControl(0, "policy", Policy: new(2, 10, 0, true, true, 4, ["members", "staff", "memberships", "finance", "devices", "attendance"])));
        await admin.Post<object>(route, new LicenseControl(1, "approve", desk.Id));
        admin.Bearer(null);
        var binding = new Binding(t, desk.Id, b, snapshot.Version);
        await using var machineHost = await Start(platformFixture: fixture, signer: signer);
        var cloud = new Transport(machineHost.Client, binding, key);
        var signed = await cloud.Refresh(default);
        using var pubKey = signer.Open();
        var pub = CommercialSignature.Public(pubKey);
        var pins = new Dictionary<string, string> { { CommercialSignature.Thumbprint(pub), pub } };
        var lease = CommercialSignature.Verify(signed.Token, pins, new(t, desk.Id, b, snapshot.Version, CommercialSignature.Thumbprint(snapshot.PublicKey)), admin.Clock.Value, 0, DateTimeOffset.MinValue);
        await using var h = await Start();
        var owner = await h.Owner(t);
        var session = await h.LoginAs(owner);
        var login = Credentials.Random();
        var invite = await h.Post<Invitation>(Gym + "/users", new Invite(login, "Test staff", "Manager"));
        var staff = await h.Activate(t, login, invite);
        h.Bearer(session.AccessToken);
        (await h.Client.PutAsync(Gym + "/users/" + staff.Id + "/branches/" + b + "?enabled=true", null)).EnsureSuccessStatusCode();
        const string url = Gym + "/gym/members";
        var enrollment = new MemberEnrollment(desk.Id, staff.Id, 45, true, FinanceReplica: true);
        await h.Post<object>(url + "/offline", enrollment);
        var runtime = new Npgsql.NpgsqlConnectionStringBuilder(Connection(true)) { Database = "gymvoryn_members_test" }.ConnectionString;
        var replica = new MemberReplica(runtime, lease, pins, admin.Clock);
        var first = await cloud.Members(new(lease.Id, 0), default);
        await replica.Tick((_, _) => Task.FromResult(first), default);
        Assert.Throws<LicenseDenied>(() => (first.Grant with { Signature = Convert.ToBase64String(new byte[64]) }).Verify(lease, pins, admin.Clock.Value));
        Assert.Throws<LicenseDenied>(() => first.Grant.Verify(lease with { Scope = lease.Scope with { Branch = Guid.NewGuid() } }, pins, admin.Clock.Value));
        await Assert.ThrowsAsync<LicenseDenied>(() => replica.Queue(Guid.NewGuid(), MemberRegistration(b), default));
        var id = Assert.Single(first.Slots);
        var create = MemberRegistration(b) with { Id = id };
        var local = await replica.Queue(staff.Id, create, default);
        Assert.Throws<LicenseDenied>(() => first.Grant.Verify(lease, pins, admin.Clock.Value.AddHours(1)));
        await Assert.ThrowsAsync<HttpRequestException>(() => replica.Tick(async (req, ct) => { await cloud.Members(req, ct); throw new HttpRequestException(); }, default));
        Assert.Single((await replica.Read(default)).Outbox);
        await replica.Tick(cloud.Members, default);
        Assert.Empty((await replica.Read(default)).Outbox);
        var reader = new ActivityInput(Guid.NewGuid(), b, "register", Installation: desk.Id, Code: "TEST",
            Configuration: new("Hikvision", "DS-K1T804", "Fixture", "192.168.1.20", 443, "ISAPI", "Asia/Karachi"));
        await h.Post<ActivityResult>(Gym + "/gym/devices", reader);
        await h.Post<ActivityResult>(Gym + "/gym/devices", new ActivityInput(Guid.NewGuid(), b, "map", id, desk.Id, reader.Operation, "100"));
        var dahua = new ActivityInput(Guid.NewGuid(), b, "register", Installation: desk.Id, Code: "DAHUA",
            Configuration: new("Dahua", "ASA1222G", "Independent fixture", "192.168.1.23", 443, "HTTP", "Asia/Karachi"));
        await h.Post<ActivityResult>(Gym + "/gym/devices", dahua);
        await h.Post<ActivityResult>(Gym + "/gym/devices", new ActivityInput(Guid.NewGuid(), b, "map", id, desk.Id, dahua.Operation, "100"));
        await using var deviceHost = await Start(platformFixture: fixture, signer: signer);
        var deviceTransport = new Transport(deviceHost.Client, binding, key);
        var devices = new DeviceExchange(runtime, lease, key, admin.Clock);
        await devices.Tick(deviceTransport.Send, default);
        var scan = new Gymvoryn.Devices.Core.Scan("1", "100", new(2026, 1, 1), Gymvoryn.Devices.Core.Direction.In);
        using var bad = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await Assert.ThrowsAsync<LicenseDenied>(() => new DeviceExchange(runtime, lease, bad, admin.Clock).Pending(default));
        await Assert.ThrowsAsync<LicenseDenied>(() => devices.Capture(Guid.NewGuid(), scan, default));
        Assert.Equal(id, (await devices.Capture(reader.Operation, scan, default)).Member);
        await devices.Capture(reader.Operation, scan, default);
        var interrupted = scan with { EventId = "rollback" };
        await Assert.ThrowsAsync<InvalidDataException>(() => devices.Commit(reader.Operation, 0,
            [interrupted, scan with { User = "conflict" }], true, default));
        Assert.Equal(0, await devices.Position(reader.Operation, default));
        Assert.Single((await devices.Pending(default)).Upload);
        await Assert.ThrowsAsync<InvalidDataException>(() => devices.Commit(reader.Operation, 0, [scan], false, default));
        var feed=new Gymvoryn.Devices.Core.Hikvision.SyntheticFeed(reader.Operation,SyntheticProfile.HikvisionTerminal);
        feed.Emit(scan);
        Assert.Equal(1,await feed.CatchUp(devices,default));
        Assert.Equal(0,await feed.CatchUp(devices,default));
        var wrongVendor = new Gymvoryn.Devices.Core.Dahua.SyntheticDahuaFeed(reader.Operation, SyntheticProfile.DahuaTerminal);
        wrongVendor.Emit(scan);
        await Assert.ThrowsAsync<LicenseDenied>(()=>wrongVendor.CatchUp(devices,default));
        var dahuaFeed = new Gymvoryn.Devices.Core.Dahua.SyntheticDahuaFeed(dahua.Operation, SyntheticProfile.DahuaTerminal);
        var dahuaScan = scan with { EventId = "1" };
        dahuaFeed.Emit(dahuaScan);
        Assert.Equal(1, await dahuaFeed.CatchUp(devices, default));
        Assert.Equal(0, await dahuaFeed.CatchUp(new DeviceExchange(runtime, lease, key, admin.Clock), default));
        Assert.Equal(2, (await devices.Pending(default)).Upload.Length);
        Assert.Equal(Gymvoryn.Devices.Core.Review.UnknownUser, (await devices.Capture(reader.Operation, scan with { EventId = "2", User = "99" }, default)).Status);
        await Assert.ThrowsAsync<HttpRequestException>(() => devices.Tick(async (req, ct) => { await deviceTransport.Send(req, ct); throw new HttpRequestException(); }, default));
        var restarted = new DeviceExchange(runtime, lease, key, admin.Clock);
        Assert.Equal(1, await restarted.Position(reader.Operation, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => restarted.Commit(reader.Operation, 0, [scan], true, default));
        Assert.Equal(1, await restarted.Position(dahua.Operation, default));
        var pendingScans = (await restarted.Pending(default)).Upload;
        Assert.Equal(3, pendingScans.Length);
        Assert.Equal(id, Assert.Single(pendingScans, x => x.Scope.Device == dahua.Operation).Member);
        Assert.Equal(2, pendingScans.Count(x => x.Scope.Device == reader.Operation));
        await Assert.ThrowsAsync<InvalidDataException>(() => restarted.Capture(dahua.Operation, scan with { User="99" }, default));
        await restarted.Tick(deviceTransport.Send, default);
        Assert.Empty((await restarted.Pending(default)).Upload);
        var review = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym/devices?branch=" + b);
        Assert.Equal("99", review.GetProperty("review")[0].GetProperty("code").GetString());
        var vault = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        var secret = RandomNumberGenerator.GetBytes(32);
        await devices.Rotate(vault, reader.Operation, secret, default);
        Assert.Equal(secret, await restarted.ReadSecret(vault, reader.Operation, default));
        var rotated = RandomNumberGenerator.GetBytes(32);
        await restarted.ReplaceHikvision(vault,reader.Operation,rotated,"fixture-operator",default);
        Assert.Equal(rotated, await devices.ReadSecret(vault, reader.Operation, default));
        await Assert.ThrowsAsync<LicenseDenied>(() => devices.Rotate(vault, Guid.NewGuid(), rotated, default));
        await Assert.ThrowsAsync<CryptographicException>(() => devices.ReadSecret(
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(), reader.Operation, default));
        var port = new Gymvoryn.Devices.Core.DeviceSimulator();
        await port.ExecuteAsync(new(Gymvoryn.Devices.Core.DeviceAction.Connect), default);
        var probe = new Probe(reader.Operation, Guid.NewGuid(), Gymvoryn.Devices.Core.DeviceAction.Health,
            admin.Clock.Value, admin.Clock.Value.AddMinutes(2));
        await devices.Schedule(probe, default);
        Assert.Equal(CommandState.Completed, (await restarted.Process(reader.Operation, port, default))!.State);
        Assert.False(await devices.CancelPending(reader.Operation, probe.Id, default));
        var cancelled = probe with { Id = Guid.NewGuid() };
        await devices.Schedule(cancelled, default);
        Assert.True(await restarted.CancelPending(reader.Operation, cancelled.Id, default));
        Assert.False(await devices.CancelPending(reader.Operation, cancelled.Id, default));
        Assert.Null(await restarted.Process(reader.Operation, port, default));
        await devices.Schedule(probe, default);
        Assert.Null(await restarted.Process(reader.Operation, port, default));
        await devices.Schedule(probe with { Id = Guid.NewGuid(), Created = admin.Clock.Value.AddMinutes(-3), Expires = admin.Clock.Value.AddMinutes(-1) }, default);
        Assert.Equal(CommandState.Expired, (await restarted.Process(reader.Operation, port, default))!.State);
        await Assert.ThrowsAsync<LicenseDenied>(() => devices.Schedule(probe with { Action = Gymvoryn.Devices.Core.DeviceAction.Remove }, default));
        await restarted.Tick(deviceTransport.Send, default);
        Assert.Empty((await restarted.Pending(default)).Reports);
        var pack = await h.Post<TermEvent>(url + "hips", new TermCommand(Guid.NewGuid(), b, "package", 0, Plan: MembershipTests.Plan(b)));
        var start = DateOnly.FromDateTime(admin.Clock.Value.UtcDateTime).AddDays(1);
        var term = new TermCommand(Guid.NewGuid(), b, "assign", 0, id, Package: pack.Operation, Start: start);
        await replica.QueueTerm(staff.Id, term, default);
        await Assert.ThrowsAsync<HttpRequestException>(() => replica.Tick(async (req, ct) => { await cloud.Members(req, ct); throw new HttpRequestException(); }, default));
        await replica.Tick(cloud.Members, default);
        Assert.Null((await replica.Read(default)).Term);
        Assert.True((await replica.Read(default)).TermPosition > 0);
        var account=new BranchCommand(Guid.NewGuid(),b,0,"account",Code:"SAFE",Name:"Safe",Kind:"Cash");
        await h.Post<FinancialEvent>(Gym+"/gym/finance/operations",account);
        var renewal = term with { Operation = Guid.NewGuid(), Expected = 1, Action = "renew", Start = start.AddMonths(1) };
        var responses = await Task.WhenAll(h.Client.PostAsJsonAsync(url + "hips", renewal), h.Client.PostAsJsonAsync(url + "hips", renewal with { Operation = Guid.NewGuid() }));
        Assert.Single(responses, x => x.IsSuccessStatusCode);
        Assert.Single(responses, x => x.StatusCode == System.Net.HttpStatusCode.Conflict);
        await replica.QueueTerm(staff.Id, term with { Operation = Guid.NewGuid() }, default);
        await replica.Tick(cloud.Members, default);
        var refused = (await replica.Read(default)).Term!;
        Assert.True(refused.Conflict);
        Assert.True(await replica.AcceptTermConflict(staff.Id, refused.Command.Operation, default));
        var imported = await Protocol.Run(runtime, binding, true, async (db, ct) => await MemberApi.Events(new IdentityWork(db, t, Guid.NewGuid(), ct), b).CountAsync(ct), default);
        Assert.Equal(3, imported);
        var importedFees = await Protocol.Run(runtime, binding, true, async (db, ct) => await MemberApi.Fees(new IdentityWork(db, t, Guid.NewGuid(), ct), b).ToArrayAsync(ct), default);
        Assert.Equal(3, importedFees.Length);
        Assert.Equal("SAFE",importedFees[1].Decode().Entry!.Code);
        Assert.Equal(110m, importedFees[0].Decode().Command.Amount);
        Assert.Equal(100m, importedFees[2].Decode().Command.Amount);
        var matched = new MemberEdit(Guid.NewGuid(), Guid.NewGuid(), b, 0, "create",
            new("Review Fixture", new("03100000000", null, null, null), AdultConfirmed: true), Status: MemberStatus.Active);
        await h.Post<object>(Gym + "/gym/members", matched);
        await h.Post<ActivityResult>(Gym + "/gym/devices",
            new ActivityInput(Guid.NewGuid(), b, "map", matched.Id, desk.Id, reader.Operation, "99"));
        var resolved = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym + "/gym/devices?branch=" + b);
        Assert.Equal(0, resolved.GetProperty("review").GetArrayLength());
        await restarted.Tick(deviceTransport.Send, default);
        var original = scan with { EventId = "2", User = "99" };
        Assert.Null((await restarted.Capture(reader.Operation, original, default)).Member);
        Assert.Equal(matched.Id, (await restarted.Capture(reader.Operation, original with { EventId = "3" }, default)).Member);
        var pushRegistration = await h.Post<ActivityResult>(Gym + "/gym/devices", new ActivityInput(Guid.NewGuid(), b, "edit",
            Installation: desk.Id, Device: reader.Operation, Expected: reader.Operation,
            Configuration: new("ZKTeco", "F22", "Synthetic Push", "192.168.1.20", 443, "TA Push", "Asia/Karachi", "FIX01", "test.1")));
        await restarted.Tick(deviceTransport.Send, default);
        await ExercisePush(restarted, () => new DeviceExchange(runtime, lease, key, admin.Clock),
            reader.Operation, vault, rotated, admin.Clock.Value);
        await restarted.Tick(deviceTransport.Send, default);
        Assert.Empty((await restarted.Pending(default)).Upload);
        var history = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(
            Gym + "/gym/devices?branch=" + b + "&reviewPage=1&reviewDevice=" + reader.Operation + "&reviewDay=2026-01-01");
        var receptions=history.GetProperty("receptions").EnumerateArray().ToArray();
        Assert.Equal(14, receptions.Count(x=>x.GetProperty("device").GetGuid()==reader.Operation));
        Assert.Single(receptions,x=>x.GetProperty("device").GetGuid()==dahua.Operation);
        Assert.Empty(history.GetProperty("review").EnumerateArray());
        await h.Post<ActivityResult>(Gym + "/gym/devices",new ActivityInput(Guid.NewGuid(),b,"edit",
            Installation:desk.Id,Device:reader.Operation,Expected:pushRegistration.Input.Operation,
            Configuration:new("ZKTeco","C3-100","Fixture panel","192.168.1.20",443,"Controller SDK","Asia/Karachi")));
        var accessPlan=ControllerTestsPolicy.Plan(b,desk.Id,reader.Operation,id);
        await h.Post<object>(Gym+"/gym/access",accessPlan);
        await restarted.Tick(deviceTransport.Send,default);
        var entry=new PanelEvent(reader.Operation,1,1,"first",new(2026,1,5,23,0,0),AccessSignal.Entry,"100");
        var panelFeed = new SyntheticPanel(1, reader.Operation);
        panelFeed.Emit(entry, admin.Clock.Value);
        Assert.Equal(1, await restarted.CatchUpPanel(reader.Operation, panelFeed, default));
        Assert.Equal(1, await restarted.Position(reader.Operation, default));
        var observed=await restarted.CaptureSynthetic(entry,default);
        Assert.True(observed.AttendanceCandidate);
        Assert.Equal(observed,await restarted.CaptureSynthetic(entry,default));
        await Assert.ThrowsAsync<InvalidDataException>(()=>restarted.CaptureSynthetic(entry with {User="99"},default));
        Assert.False((await restarted.CaptureSynthetic(entry with {EventId="second", Signal=AccessSignal.Granted},default)).AttendanceCandidate);
        Assert.Empty((await restarted.Pending(default)).Upload);
        foreach(var step in new[]{PermissionStep.Processing,PermissionStep.Delivered,PermissionStep.Acknowledged})
            await restarted.ReconcileSynthetic(reader.Operation,1,step,default);
        Assert.Equal(1,(await restarted.ReconcileSynthetic(reader.Operation,1,PermissionStep.Completed,default)).Verified);
        await Assert.ThrowsAsync<HttpRequestException>(()=>restarted.Tick(async (request,ct)=>{
            await deviceTransport.Send(request,ct);
            throw new HttpRequestException();
        },default));
        var recoveredPanel=new DeviceExchange(runtime,lease,key,admin.Clock);
        panelFeed.Emit(entry with {EventId="second", Signal=AccessSignal.Granted},admin.Clock.Value);
        Assert.Equal(2, await recoveredPanel.CatchUpPanel(reader.Operation,panelFeed,default));
        Assert.Equal(2, await recoveredPanel.CatchUpPanel(reader.Operation,panelFeed,default));
        Assert.Equal(1, await recoveredPanel.Position(reader.Operation,default));
        Assert.Equal(2,(await recoveredPanel.Pending(default)).Access!.Length);
        await recoveredPanel.Tick(deviceTransport.Send,default);
        Assert.Empty((await recoveredPanel.Pending(default)).Access!);
        var panelHistory=await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(Gym+"/gym/access?branch="+b);
        Assert.Equal(2,panelHistory.GetProperty("events").GetArrayLength());
        await Assert.ThrowsAsync<LicenseDenied>(()=>recoveredPanel.ReplaceHikvision(vault,reader.Operation,
            rotated,"fixture-operator",default));
        var master=new ActivityInput(Guid.NewGuid(),b,"register",Installation:desk.Id,Code:"MASTER",
            Configuration:new("Hikvision","DS-K2700","Master fixture","192.168.1.21",443,"ISAPI","Asia/Karachi"));
        var module=new ActivityInput(Guid.NewGuid(),b,"register",Installation:desk.Id,Code:"MODULE",
            Configuration:new("Hikvision","DS-K27M02","Module fixture","192.168.1.22",443,"ISAPI","Asia/Karachi",
                MasterController:master.Operation));
        Assert.False((await h.Client.PostAsJsonAsync(Gym+"/gym/devices",module)).IsSuccessStatusCode);
        await h.Post<ActivityResult>(Gym+"/gym/devices",master);
        await h.Post<ActivityResult>(Gym+"/gym/devices",module);
        var desired=ControllerTestsPolicy.Plan(b,desk.Id,module.Operation,id);
        await h.Post<object>(Gym+"/gym/access",desired);
        await recoveredPanel.Tick(deviceTransport.Send,default);
        var unknown=await recoveredPanel.CaptureSynthetic(entry with {Controller=module.Operation},default);
        Assert.Equal("unmapped",unknown.Review);
        Assert.False(unknown.AttendanceCandidate);
        await recoveredPanel.ReconcileSynthetic(module.Operation,1,PermissionStep.Processing,default);
        Assert.Equal(0,(await recoveredPanel.ReconcileSynthetic(module.Operation,1,PermissionStep.Rejected,default)).Verified);
        await recoveredPanel.Tick(deviceTransport.Send,default);
        Assert.Empty((await recoveredPanel.Pending(default)).Access!);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await h.Client.GetAsync(url + "hips?branch=" + Guid.NewGuid())).StatusCode);
        await using var unrelated = Create(await NewGym());
        await unrelated.ExecuteAsync(async ct => Assert.Empty(await unrelated.Database.SqlQueryRaw<Guid>("SELECT operation FROM public.membership_events").ToArrayAsync(ct)));
        var edit = create with { Operation = Guid.NewGuid(), Expected = 1, Action = "edit", Profile = local.Profile with { Name = "Offline" } };
        await replica.Queue(staff.Id, edit, default);
        await h.Post<object>(url, edit with { Operation = Guid.NewGuid(), Profile = local.Profile with { Name = "Cloud" } });
        await replica.Tick(cloud.Members, default);
        var pending = Assert.Single((await replica.Read(default)).Outbox);
        Assert.Equal("Cloud", pending.Conflict!.Profile.Name);
        Assert.True(await replica.AcceptCloud(staff.Id, edit.Operation, 2, default));
        await h.Post<object>(url, edit with { Operation = Guid.NewGuid(), Expected = 2, Action = "status", Status = MemberStatus.Inactive, Reason = "Requested" });
        await replica.Tick(cloud.Members, default);
        var stored = await Protocol.Run(runtime, binding, true, async (db, ct) => await MemberApi.Get(new IdentityWork(db, t, Guid.NewGuid(), ct), id, [b]), default);
        Assert.Equal(local.Number, stored.Number);
        Assert.Equal(MemberStatus.Inactive, stored.Status);
        await h.Post<object>(url + "/offline", enrollment with { Reserve = false, Revoke = true });
        var denial = await Assert.ThrowsAsync<HttpRequestException>(() => replica.Tick(cloud.Members, default));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, denial.StatusCode);
        Assert.Null((await replica.Read(default)).Grant);
        await Assert.ThrowsAsync<LicenseDenied>(() => replica.QueueTerm(staff.Id, term, default));
    }
    [Fact]
    public void MemberValidationAndHistory()
    {
        var today = new DateOnly(2026, 12, 31);
        var c = MemberRegistration(Guid.NewGuid());
        var m = new Member(Guid.NewGuid(), c.Id, c.Branch, today, MemberStatus.Active, 1, c.Profile!);
        m.Validate(today);
        Assert.NotEqual(m.Number, (m with { Id = Guid.NewGuid() }).Number);
        var minor = m.Profile with { Birth = today.AddYears(-15) };
        Assert.Throws<Domain.Common.BusinessRuleException>(() => minor.Validate(today, today));
        (minor with { Guardian = new("Guardian", "03001112222", today, "Consent-1") }).Validate(today, today);
        Assert.Throws<Domain.Common.BusinessRuleException>(() => (m.Profile with { Name = " " }).Validate(today, today));
        var archived = m.Change(MemberStatus.Archived, "Requested");
        Assert.Equal(m.Number, archived.Number);
        Assert.Throws<Domain.Common.BusinessRuleException>(() => archived.Change(MemberStatus.Active, "Retry"));
    }
    [PostgresFact]
    public async Task MemberDirectoryAndLimit()
    {
        await using var admin = await Start(platformFixture: fixture);
        var (_, t, b) = await ActivationAdmin(admin);
        await admin.Post<Gymvoryn.Billing.Plan>(Platform + "/billing/plans", ExamplePlan() with { Code = "PEOPLE", Features = ["members"], Members = 1 });
        await admin.Post<Gymvoryn.Billing.Statement>(Platform + "/billing/accounts/" + t, new Gymvoryn.Billing.Command("trial", Guid.NewGuid(), 0, Monthly() with { Code = "PEOPLE" }));
        await admin.Post<object>(Platform + "/licenses/" + t, new LicenseControl(0, "policy", Policy: new(2, 20, 0, true, true, 2, ["members"])));
        await using var h = await Start();
        await h.LoginAs(await h.Owner(t));
        const string url = Gym + "/gym/members";
        var first = MemberRegistration(b);
        var second = MemberRegistration(b) with { Reviewed = true };
        var calls = await Task.WhenAll(h.Client.PostAsJsonAsync(url, first), h.Client.PostAsJsonAsync(url, second));
        Assert.Single(calls, x => x.IsSuccessStatusCode);
        Assert.Single(calls, x => x.StatusCode == System.Net.HttpStatusCode.Forbidden);
        var chosen = calls[0].IsSuccessStatusCode ? first : second;
        await h.Post<object>(url, chosen);
        var page = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(url + "?search=03000");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        var item = url + "/" + chosen.Id;
        Assert.True((await h.Client.GetAsync(item)).IsSuccessStatusCode);
        Assert.False((await admin.Client.GetAsync(item)).IsSuccessStatusCode);
        await using var other = Create(await NewGym());
        await other.ExecuteAsync(async ct => Assert.Empty(await other.Database.SqlQueryRaw<Guid>("SELECT id FROM public.members").ToArrayAsync(ct)));
        var files = item + "/files";
        var file = new MemberUpload(Guid.NewGuid(), "consent", Convert.ToBase64String("Synthetic consent"u8));
        await h.Post<object>(files, file);
        var downloaded = await h.Client.GetFromJsonAsync<StoredMemberFile>(files + "/" + file.Id);
        Assert.Equal("Synthetic consent"u8.ToArray(), downloaded!.Content);
        Assert.False((await admin.Client.GetAsync(files + "/" + file.Id)).IsSuccessStatusCode);
        Assert.False((await h.Client.PostAsJsonAsync(files, file with { Data = Convert.ToBase64String("MZ executable"u8) })).IsSuccessStatusCode);
        await h.Post<object>(files, new MemberUpload(Guid.NewGuid(), "photo", Convert.ToBase64String(new byte[256 * 256 * 3])));
        var edit = chosen with { Operation = Guid.NewGuid(), Expected = 1, Action = "edit", Profile = chosen.Profile! with { Name = "Updated" } };
        await h.Post<object>(url, edit);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, edit with { Operation = Guid.NewGuid() })).StatusCode);
        await h.Post<object>(url, edit with { Operation = Guid.NewGuid(), Expected = 2, Action = "status", Status = MemberStatus.Archived, Reason = "Requested" });
        var details = await h.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(item);
        Assert.Equal(3, details.GetProperty("history").GetArrayLength());
    }
}
