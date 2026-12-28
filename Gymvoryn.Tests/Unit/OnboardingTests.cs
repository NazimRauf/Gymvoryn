using Gymvoryn.Domain.Common;
using Gymvoryn.Domain.Organizations;

namespace Gymvoryn.Tests.Unit;

public sealed class OnboardingTests
{
    private static Tenant Gym() => new("demo", new GymDetails("Demo", "office@example.org"));

    [Fact]
    public void EditPreservesScopeCodeAndIdentity()
    {
        var gym = Gym();
        var branch = gym.OpenBranch("First", "Old", "north");
        var id = branch.Id;
        branch.UpdateDetails(" New name ", " New address ");
        Assert.Equal((id, gym.Id, "NORTH"), (branch.Id, branch.TenantId, branch.Code));
        Assert.Equal(("New name", "New address", 2L), (branch.Name, branch.Address, branch.Version));
        Assert.NotNull(branch.UpdatedAtUtc);
    }

    [Fact]
    public void InvalidAddressCannotPartiallyRenameBranch()
    {
        var branch = Gym().OpenBranch("First", "Original");
        Assert.Throws<BusinessRuleException>(() => branch.UpdateDetails("Changed", " "));
        Assert.Equal(("First", "Original", 1L), (branch.Name, branch.Address, branch.Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NonOperationalBranchCannotBeEdited(bool parent)
    {
        var gym = Gym();
        var branch = gym.OpenBranch("First", "Original");
        if (parent) gym.Suspend();
        else branch.Close();
        var version = branch.Version;
        Assert.Throws<BusinessRuleException>(() => branch.UpdateDetails("Changed", "Second"));
        Assert.Equal(version, branch.Version);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("++923001234567")]
    [InlineData("0123456789123456")]
    [InlineData("1234567ext")]
    public void RejectsInvalidContact(string phone) =>
        Assert.Throws<BusinessRuleException>(() => new GymPreferences("Contact", phone, "Road", "City"));

    [Fact]
    public void RegionalPreferencesAreExplicitAndValidated()
    {
        var defaults = new GymPreferences("Contact", "+92 300 1234567", "Road", "City");
        Assert.Equal(("Pakistan", "en", "dd/MM/yyyy"), (defaults.Country, defaults.Language, defaults.DateFormat));
        var custom = new GymPreferences("Contact", "+1 202 555 0100", "Road", "City", "USA", dateFormat: "MM/dd/yyyy");
        Assert.Equal("USA", custom.Country);
        Assert.Throws<BusinessRuleException>(() =>
            new GymPreferences("Contact", "1234567", "Road", "City", dateFormat: "arbitrary"));
    }
}
