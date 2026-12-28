using Gymvoryn.Domain.Common;
using Gymvoryn.Domain.Organizations;

namespace Gymvoryn.Tests.Unit;

public sealed class OrganizationTests
{
    private static Tenant Create() => new(" gym-01 ", new GymDetails(" Gym ", "office@example.org"));

    [Fact]
    public void OwnershipAndDefaultsComeFromTheParentGraph()
    {
        var tenant = Create();
        var branch = tenant.OpenBranch("North", "1 Main Street");
        var device = branch.RegisterInstallation("Desk");
        Assert.Equal("GYM-01", tenant.Code);
        Assert.Equal("Gym", tenant.Details.Name);
        Assert.Equal("PKR", tenant.Details.Currency);
        Assert.Equal("Asia/Karachi", tenant.Details.TimeZoneId);
        Assert.Equal(tenant.Id, branch.TenantId);
        Assert.Equal(tenant.Id, device.TenantId);
        Assert.Equal(branch.Id, device.BranchId);
        Assert.True(device.IsOperational);
        BaseEntity[] entities = [tenant, branch, device, Create()];
        Assert.Distinct(entities.Select(e => e.Id));
        Assert.All(entities, e =>
        {
            Assert.NotEqual(Guid.Empty, e.Id);
            Assert.Equal(TimeSpan.Zero, e.CreatedAtUtc.Offset);
            Assert.Null(e.UpdatedAtUtc);
            Assert.Equal(1, e.Version);
        });
    }

    [Fact]
    public void UpdatingProfilePreservesIdentityAndAdvancesVersion()
    {
        var tenant = Create();
        var id = tenant.Id;
        tenant.UpdateDetails(new GymDetails("Paris", "gym@example.fr", "eur", "Europe/Paris"));
        Assert.Equal("EUR", tenant.Details.Currency);
        Assert.Equal("Europe/Paris", tenant.Details.TimeZoneId);
        Assert.Equal(id, tenant.Id);
        Assert.Equal(2, tenant.Version);
        Assert.Equal(TimeSpan.Zero, tenant.UpdatedAtUtc!.Value.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("gym space")]
    [InlineData("-bad")]
    [InlineData("gym/1")]
    [InlineData("123456789012345678901234567890123")]
    public void InvalidCodeIsRejected(string code) =>
        Assert.Throws<BusinessRuleException>(() => new Tenant(code, Create().Details));

    [Theory]
    [InlineData(" ", "a@example.org", "PKR", "UTC")]
    [InlineData("gym", "invalid", "PKR", "UTC")]
    [InlineData("gym", "a@example.org", "US", "UTC")]
    [InlineData("gym", "a@example.org", "U2D", "UTC")]
    [InlineData("gym", "a@example.org", "USD", "Invalid/Zone")]
    [InlineData("gym", "a@example.org", "USD", "")]
    public void InvalidDetailsAreRejected(string name, string email, string currency, string zone) =>
        Assert.Throws<BusinessRuleException>(() => new GymDetails(name, email, currency, zone));

    [Fact]
    public void ChildFieldsCannotBeBlankOrContainControlCharacters()
    {
        var tenant = Create();
        Assert.Throws<BusinessRuleException>(() => tenant.OpenBranch("", "Address"));
        Assert.Throws<BusinessRuleException>(() => tenant.OpenBranch("Main", " "));
        var branch = tenant.OpenBranch("Main", "Address");
        Assert.Throws<BusinessRuleException>(() => branch.RegisterInstallation("Kiosk\n"));
        Assert.Throws<BusinessRuleException>(() => branch.RegisterInstallation(new string('x', 101)));
    }

    [Fact]
    public void SuspensionBlocksChildOperationsWithoutChangingChildState()
    {
        var tenant = Create();
        var branch = tenant.OpenBranch("Main", "Address");
        var device = branch.RegisterInstallation("Kiosk");
        Assert.Throws<BusinessRuleException>(tenant.Reactivate);
        tenant.Suspend();
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.False(device.IsOperational);
        Assert.Throws<BusinessRuleException>(tenant.Suspend);
        Assert.Equal(2, tenant.Version);
        Assert.Throws<BusinessRuleException>(() => branch.RegisterInstallation("Other"));
        Assert.Throws<BusinessRuleException>(branch.Suspend);
        tenant.Reactivate();
        Assert.True(device.IsOperational);
        Assert.Equal(1, device.Version);
        Assert.Equal(3, tenant.Version);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosureIsTerminalButRevocationRemainsPossible(bool suspend)
    {
        var tenant = Create();
        var branch = tenant.OpenBranch("Main", "Address");
        var device = branch.RegisterInstallation("Kiosk");
        if (suspend) tenant.Suspend();
        tenant.Close();
        var version = tenant.Version;
        Assert.Equal(TenantStatus.Closed, tenant.Status);
        Assert.False(branch.IsOperational);
        Assert.False(device.IsOperational);
        Assert.Throws<BusinessRuleException>(tenant.Close);
        Assert.Throws<BusinessRuleException>(tenant.Suspend);
        Assert.Throws<BusinessRuleException>(tenant.Reactivate);
        Assert.Throws<BusinessRuleException>(() => tenant.UpdateDetails(Create().Details));
        Assert.Throws<BusinessRuleException>(() => tenant.OpenBranch("Other", "Address"));
        Assert.Throws<BusinessRuleException>(() => branch.RegisterInstallation("Other"));
        Assert.Equal(version, tenant.Version);
        device.Revoke();
        Assert.Equal(InstallationStatus.Revoked, device.Status);
    }

    [Fact]
    public void BranchSuspensionDoesNotAffectSiblingAndClosureIsFinal()
    {
        var tenant = Create();
        var branch = tenant.OpenBranch("North", "Address");
        var other = tenant.OpenBranch("South", "Address");
        var device = branch.RegisterInstallation("Desk");
        branch.Suspend();
        Assert.False(device.IsOperational);
        Assert.True(other.IsOperational);
        Assert.Throws<BusinessRuleException>(branch.Suspend);
        branch.Reactivate();
        Assert.True(device.IsOperational);
        branch.Close();
        Assert.Equal(BranchStatus.Closed, branch.Status);
        Assert.Throws<BusinessRuleException>(branch.Reactivate);
        Assert.Throws<BusinessRuleException>(branch.Close);
        Assert.Throws<BusinessRuleException>(() => branch.RegisterInstallation("New"));
    }

    [Fact]
    public void SuspendedInstallationCannotReactivateUnderAnInactiveParentOrAfterRevocation()
    {
        var branch = Create().OpenBranch("North", "Address");
        var device = branch.RegisterInstallation("Desk");
        device.Suspend();
        Assert.False(device.IsOperational);
        branch.Suspend();
        Assert.Throws<BusinessRuleException>(device.Reactivate);
        branch.Reactivate();
        device.Reactivate();
        Assert.True(device.IsOperational);
        device.Suspend();
        device.Revoke();
        Assert.Throws<BusinessRuleException>(device.Reactivate);
        Assert.Throws<BusinessRuleException>(device.Revoke);
        Assert.False(device.IsOperational);
    }
}
