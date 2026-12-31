using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Tests.Reporting;

public sealed class AppearancePreferenceTests
{
    [Fact]
    public void ResolvesAccountBranchTenantThenSystemInOrder()
    {
        Assert.Equal(("royal-purple","account"),AppearancePreferenceRules.Resolve("royal-purple","ocean-blue","midnight-gold"));
        Assert.Equal(("ocean-blue","branch"),AppearancePreferenceRules.Resolve(null,"ocean-blue","midnight-gold"));
        Assert.Equal(("midnight-gold","tenant"),AppearancePreferenceRules.Resolve(null,null,"midnight-gold"));
        Assert.Equal(("system","system"),AppearancePreferenceRules.Resolve(null,null,null));
    }

    [Theory]
    [InlineData("midnight-gold")]
    [InlineData("ocean-blue")]
    [InlineData("emerald-fitness")]
    [InlineData("crimson-power")]
    [InlineData("royal-purple")]
    [InlineData("cyber-neon")]
    [InlineData("arctic-white")]
    [InlineData("luxury-rose")]
    [InlineData("titanium-gray")]
    [InlineData("sunset-orange")]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("system")]
    public void AcceptsSupportedThemeIds(string theme) => Assert.Equal(theme,AppearancePreferenceRules.Theme(theme));

    [Fact]
    public void RejectsUnrecognizedThemeIdsAndUnsafeBrandColors()
    {
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.Theme("tenant-owned-css"));
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.Colors(new Dictionary<string,string>{{"background","url(https://example.test)"}}));
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.Colors(new Dictionary<string,string>{{"custom-script","#FFFFFF"}}));
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.Colors(new Dictionary<string,string>{{"text","#FFFFFF"},{"background","#FFFFFF"}}));
    }

    [Fact]
    public void CanonicalizesBrandColorsAndAllowsReadablePairs()
    {
        var colors=AppearancePreferenceRules.Colors(new Dictionary<string,string>
        {
            ["background"]="#111111",["surface"]="#222222",["text"]="#FDFDFD",["brand"]="#222222",["brandInk"]="#FFFFFF"
        });
        Assert.Equal("#111111",colors["background"]);
        Assert.Equal("#FDFDFD",colors["text"]);
    }

    [Theory]
    [InlineData("monogram")]
    [InlineData("mountain")]
    [InlineData("strength")]
    public void AcceptsOnlyBuiltInGymLogoMarks(string logo) => Assert.Equal(logo,AppearancePreferenceRules.Logo(logo));

    [Fact]
    public void RejectsExternalOrUnexpectedGymLogoReferences() =>
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.Logo("https://untrusted.invalid/logo.svg"));

    [Theory]
    [InlineData("Disabled")]
    [InlineData("Minimal")]
    [InlineData("Smooth")]
    [InlineData("Premium")]
    public void AcceptsSupportedAnimationModes(string mode) =>
        Assert.Equal(mode,AppearancePreferenceRules.AnimationMode(mode));

    [Fact]
    public void RejectsUnboundedAnimationModeInput() =>
        Assert.Throws<InvalidInput>(()=>AppearancePreferenceRules.AnimationMode("continuous-background-loop"));
}
