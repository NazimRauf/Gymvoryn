using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Installer;

public sealed class LocalServiceIdentityProvisionerTests
{
    [Theory]
    [InlineData("GymvorynService", "GymvorynService")]
    [InlineData(".\\GymvorynService", ".\\GymvorynService")]
    public void AcceptsOnlyTheSameDedicatedLocalServiceAccount(string apiAccount, string workerAccount)
    {
        LocalServiceIdentityProvisioner.ValidateSharedLocalIdentity(apiAccount, workerAccount);
    }

    [Theory]
    [InlineData(".\\GymvorynService", ".\\DifferentAccount")]
    [InlineData("NT AUTHORITY\\LocalService", "NT AUTHORITY\\LocalService")]
    [InlineData("NT SERVICE\\GymvorynService", "NT SERVICE\\GymvorynService")]
    [InlineData("OTHERDOMAIN\\GymvorynService", "OTHERDOMAIN\\GymvorynService")]
    public void RejectsMismatchedBuiltInVirtualOrDomainServiceIdentities(string apiAccount, string workerAccount)
    {
        Assert.Throws<InvalidOperationException>(() => LocalServiceIdentityProvisioner.ValidateSharedLocalIdentity(apiAccount, workerAccount));
    }

    [Theory]
    [InlineData("LocalSystem")]
    [InlineData("LocalService")]
    [InlineData("NetworkService")]
    [InlineData("NT SERVICE\\GymvorynService")]
    [InlineData("EXAMPLE\\GymvorynService")]
    [InlineData("GymvorynService$")]
    public void RejectsReservedVirtualDomainAndInvalidLocalAccountNames(string account)
    {
        Assert.Throws<ArgumentException>(() => LocalServiceIdentityProvisioner.NormalizeLocal(account));
    }

    [Fact]
    public void NormalizesLocalAccountWithoutAcceptingDomainIdentity()
    {
        Assert.Equal("GymvorynService", LocalServiceIdentityProvisioner.NormalizeLocal(".\\GymvorynService"));
        Assert.Equal("GymvorynService", LocalServiceIdentityProvisioner.NormalizeLocal("GymvorynService"));
        Assert.Throws<ArgumentException>(() => LocalServiceIdentityProvisioner.NormalizeLocal("EXAMPLE\\GymvorynService"));
    }

    [Fact]
    public void RequiresServiceOnlyLogonRightsForExternallyProvisionedIdentity()
    {
        LocalServiceIdentityProvisioner.ValidateRequiredServiceLogonRights(new[]
        {
            "SeServiceLogonRight", "SeDenyInteractiveLogonRight", "SeDenyRemoteInteractiveLogonRight"
        });
        Assert.Throws<InvalidOperationException>(() => LocalServiceIdentityProvisioner.ValidateRequiredServiceLogonRights(
            new[] { "SeServiceLogonRight", "SeDenyInteractiveLogonRight" }));
        Assert.Throws<InvalidOperationException>(() => LocalServiceIdentityProvisioner.ValidateRequiredServiceLogonRights(
            new[] { "SeDenyInteractiveLogonRight", "SeDenyRemoteInteractiveLogonRight" }));
    }
}
