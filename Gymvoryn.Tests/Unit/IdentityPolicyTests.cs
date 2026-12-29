using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;

namespace Gymvoryn.Tests.Unit;

public sealed class IdentityPolicyTests
{
    [Theory]
    [InlineData("SuperAdmin","members.view")]
    [InlineData("SupportOperator","users.update")]
    [InlineData("PlatformAdministrator","finance.view")]
    [InlineData("GymOwner","installations.configure")]
    [InlineData("PlatformAdministrator","installations.configure")]
    [InlineData("GymOwner","tenants.view")]
    [InlineData("Trainer","expenses.view")]
    [InlineData("Receptionist","roles.create")]
    [InlineData("Accountant","finance.approve")]
    [InlineData("Manager","users.create")]
    public void ProtectedPermissionsAreNotImplicit(string role, string denied)
    {
        Assert.NotEmpty(AccessRules.Grants(role));
        Assert.DoesNotContain(denied, AccessRules.Grants(role));
        Assert.All(AccessRules.Grants(role), grant => Assert.Contains(grant, AccessRules.Permissions));
    }

    [Fact]
    public void PasswordsAreSaltedAndInvalidInputsRejected()
    {
        var store = new Credentials(new EphemeralDataProtectionProvider());
        var user = new Account { Login = "USER", Name = "Example", Role = "Manager" };
        var password = Credentials.Random();
        user.PasswordHash = store.Hash(user, password);
        Assert.NotEqual(password, user.PasswordHash);
        Assert.NotEqual(user.PasswordHash, store.Hash(user, password));
        Assert.True(store.Verify(user, password));
        Assert.False(store.Verify(user, Credentials.Random()));
        Assert.Throws<InvalidInput>(() => store.Hash(user, "short"));
    }

    [Fact]
    public void InstallationProofIsBoundAndInvalidatedOnRotationAndRevocation()
    {
        var gym = new Tenant("ABC", new GymDetails("Gym", "test@example.org"));
        var device = gym.OpenBranch("A", "B").RegisterInstallation("Front");
        var now = DateTimeOffset.UtcNow;
        var proof = new InstallationProof(device.Id, gym.Id, device.BranchId, device.Version, now.AddHours(1));
        Assert.True(proof.Matches(device, now));
        Assert.False(proof.Matches(device, now.AddHours(1)));
        Assert.False((proof with { BranchId = Guid.NewGuid() }).Matches(device, now));
        device.RotateCredential();
        Assert.False(proof.Matches(device, now));
        device.Revoke();
        Assert.False((proof with { CredentialVersion = device.Version }).Matches(device, now));
    }
}
