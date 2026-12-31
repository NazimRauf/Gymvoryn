using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record AppearanceSettingCommand(string? ThemeId, Dictionary<string,string>? BrandColors = null,
    bool Reset = false, int Version = 0, string? LogoId = null, string? AnimationMode = null);
internal sealed record AppearancePreferenceRow(string Scope,Guid? Branch,Guid? Account,string? ThemeId,
    string BrandColors,int Version,string? LogoId,string? AnimationMode);
internal sealed record PlatformAppearanceRow(string? ThemeId,string? AnimationMode,int Version);
internal sealed record AppearanceView(string EffectiveTheme,string ThemeSource,string? AccountTheme,
    string? BranchTheme,string? TenantTheme,Dictionary<string,string> BrandColors,string BrandSource,
    Dictionary<string,string> TenantColors,Dictionary<string,string> BranchColors,
    int AccountVersion,int? BranchVersion,int TenantVersion,string? LogoId,string AnimationMode);

internal static class AppearancePreferenceRules
{
    internal static readonly string[] Themes =
    ["midnight-gold","ocean-blue","emerald-fitness","crimson-power","royal-purple",
     "cyber-neon","arctic-white","luxury-rose","titanium-gray","sunset-orange","dark","light","system"];

    private static readonly HashSet<string> ColorNames = new(StringComparer.Ordinal)
        { "background","surface","text","muted","accent","brand","brandInk","success","warning","danger","info" };
    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$",RegexOptions.CultureInvariant|RegexOptions.Compiled);

    internal static string? Theme(string? value)
    {
        if(value is null) return null;
        if(!Themes.Contains(value,StringComparer.Ordinal)) throw new InvalidInput();
        return value;
    }

    internal static string? Logo(string? value)
    {
        if(value is null) return null;
        if(value is not ("monogram" or "mountain" or "strength")) throw new InvalidInput();
        return value;
    }

    internal static string? AnimationMode(string? value)
    {
        if(value is null) return null;
        if(value is not ("Disabled" or "Minimal" or "Smooth" or "Premium")) throw new InvalidInput();
        return value;
    }

    internal static Dictionary<string,string> Colors(Dictionary<string,string>? value)
    {
        if(value is null) return new(StringComparer.Ordinal);
        if(value.Count>11 || value.Any(x=>!ColorNames.Contains(x.Key)||x.Value is null||!HexColor.IsMatch(x.Value)))
            throw new InvalidInput();
        var normalized=value.OrderBy(x=>x.Key,StringComparer.Ordinal)
            .ToDictionary(x=>x.Key,x=>x.Value.ToUpperInvariant(),StringComparer.Ordinal);
        if(normalized.TryGetValue("text",out var text) &&
            (normalized.TryGetValue("background",out var background)&&Contrast(text,background)<4.5 ||
             normalized.TryGetValue("surface",out var surface)&&Contrast(text,surface)<4.5) ||
            normalized.TryGetValue("brand",out var brand)&&normalized.TryGetValue("brandInk",out var ink)&&Contrast(brand,ink)<4.5)
            throw new InvalidInput();
        return normalized;
    }

    private static double Contrast(string first,string second)
    {
        static double Linear(byte channel)
        {
            var value=channel/255d;
            return value<=0.04045?value/12.92:Math.Pow((value+0.055)/1.055,2.4);
        }
        static double Luminance(string color) =>
            0.2126*Linear(Convert.ToByte(color.Substring(1,2),16))+
            0.7152*Linear(Convert.ToByte(color.Substring(3,2),16))+
            0.0722*Linear(Convert.ToByte(color.Substring(5,2),16));
        var a=Luminance(first); var b=Luminance(second);
        return (Math.Max(a,b)+0.05)/(Math.Min(a,b)+0.05);
    }

    internal static (string Theme,string Source) Resolve(string? account,string? branch,string? tenant) =>
        account is not null ? (account,"account") : branch is not null ? (branch,"branch") :
        tenant is not null ? (tenant,"tenant") : ("system","system");

    internal static Dictionary<string,string> ReadColors(string json)
    {
        try
        {
            var value=JsonSerializer.Deserialize<Dictionary<string,string>>(json,JsonSerializerOptions.Web);
            return Colors(value);
        }
        catch(JsonException) { throw new InvalidDataException("Appearance color settings are malformed."); }
    }
}

/// <summary>Account-owned appearance and tenant/branch branding preferences.</summary>
internal static class AppearanceApi
{
    internal static void Map(WebApplication app)
    {
        var root=app.MapGroup("/api/v1/gym/appearance").WithMetadata(new Realm(false));
        root.MapGet("",(Guid? branch,IdentityStore store,RequestIdentity user,TimeProvider clock,CancellationToken ct)=>
            MemberApi.Run<AppearanceView>(store,user,clock,false,async(w,p,allowed)=>
            {
                if(branch is { } id && (!allowed.Contains(id) || !await ActiveBranch(w,id))) throw new AccessDenied();
                var rows=await w.Db.Database.SqlQuery<AppearancePreferenceRow>($"""
                    SELECT scope AS "Scope",branch AS "Branch",account AS "Account",theme_id AS "ThemeId",
                        brand_colors::text AS "BrandColors",version AS "Version",logo_id AS "LogoId",
                        motion_mode AS "AnimationMode"
                    FROM public.appearance_preferences WHERE tenant={w.Scope}
                        AND (scope='tenant' OR (scope='account' AND account={p.UserId}) OR
                            ({branch.HasValue} AND scope='branch' AND branch={branch}))
                    """).ToArrayAsync(ct);
                var account=rows.SingleOrDefault(x=>x.Scope=="account"&&x.Account==p.UserId);
                var tenant=rows.SingleOrDefault(x=>x.Scope=="tenant");
                var branchSetting=branch.HasValue?rows.SingleOrDefault(x=>x.Scope=="branch"&&x.Branch==branch):null;
                var (theme,source)=AppearancePreferenceRules.Resolve(account?.ThemeId,branchSetting?.ThemeId,tenant?.ThemeId);
                var tenantColors=tenant is { BrandColors:"{}" }?new(StringComparer.Ordinal):AppearancePreferenceRules.ReadColors(tenant?.BrandColors??"{}");
                var branchColors=branchSetting is { BrandColors:"{}" }?new(StringComparer.Ordinal):AppearancePreferenceRules.ReadColors(branchSetting?.BrandColors??"{}");
                var mergedColors=new Dictionary<string,string>(tenantColors,StringComparer.Ordinal);
                foreach(var color in branchColors) mergedColors[color.Key]=color.Value;
                return new AppearanceView(theme,source,account?.ThemeId,branchSetting?.ThemeId,tenant?.ThemeId,
                    mergedColors,branchColors.Count>0?"branch":tenantColors.Count>0?"tenant":"system",tenantColors,branchColors,
                    account?.Version??0,branchSetting?.Version,tenant?.Version??0,tenant?.LogoId,
                    account?.AnimationMode??"Smooth");
            },ct,"settings"));

        root.MapPost("/account",(AppearanceSettingCommand input,IdentityStore store,RequestIdentity user,
            TimeProvider clock,CancellationToken ct)=>MemberApi.Run<IResult>(store,user,clock,true,async(w,p,allowed)=>
            {
                if(input.Version<0) throw new InvalidInput();
                var theme=AppearancePreferenceRules.Theme(input.Reset?null:input.ThemeId);
                if(input.BrandColors is { Count:>0 } || input.LogoId is not null) throw new InvalidInput();
                var motion=AppearancePreferenceRules.AnimationMode(input.Reset?null:input.AnimationMode);
                var changed=await Write(w,"account",null,p.UserId,theme,new(StringComparer.Ordinal),null,motion,input.Reset,input.Version,ct);
                w.Record(input.Reset?"appearance.account.reset":"appearance.account.update",p.UserId);
                return Results.Ok(new { version=changed });
            },ct,"settings"));

        root.MapPost("/tenant",(AppearanceSettingCommand input,IdentityStore store,RequestIdentity user,
            TimeProvider clock,CancellationToken ct)=>MemberApi.Run<IResult>(store,user,clock,true,async(w,p,allowed)=>
            {
                if(!p.Permissions.Contains("settings.configure")) throw new AccessDenied();
                var theme=AppearancePreferenceRules.Theme(input.Reset?null:input.ThemeId);
                var colors=input.Reset?new(StringComparer.Ordinal):AppearancePreferenceRules.Colors(input.BrandColors);
                if(input.AnimationMode is not null) throw new InvalidInput();
                var logo=AppearancePreferenceRules.Logo(input.Reset?null:input.LogoId);
                var changed=await Write(w,"tenant",null,null,theme,colors,logo,null,input.Reset,input.Version,ct);
                w.Record(input.Reset?"appearance.tenant.reset":"appearance.tenant.update",w.Scope);
                return Results.Ok(new { version=changed });
            },ct,"settings")).RequireAuthorization("settings.configure");

        root.MapPost("/branches/{branch:guid}",(Guid branch,AppearanceSettingCommand input,IdentityStore store,
            RequestIdentity user,TimeProvider clock,CancellationToken ct)=>MemberApi.Run<IResult>(store,user,clock,true,async(w,p,allowed)=>
            {
                if(!allowed.Contains(branch) || p.Role!="GymOwner" || !await ActiveBranch(w,branch)) throw new AccessDenied();
                if(input.LogoId is not null || input.AnimationMode is not null) throw new InvalidInput();
                var theme=AppearancePreferenceRules.Theme(input.Reset?null:input.ThemeId);
                var colors=input.Reset?new(StringComparer.Ordinal):AppearancePreferenceRules.Colors(input.BrandColors);
                var changed=await Write(w,"branch",branch,null,theme,colors,null,null,input.Reset,input.Version,ct);
                w.Record(input.Reset?"appearance.branch.reset":"appearance.branch.update",branch);
                return Results.Ok(new { version=changed });
            },ct,"settings")).RequireAuthorization("branches.configure");
    }

    internal static void MapPlatform(WebApplication app)
    {
        var root=app.MapGroup("/api/v1/platform/appearance").WithMetadata(new Realm(true));
        root.MapGet("",(IdentityStore store,RequestIdentity identity,CancellationToken ct)=>
            PlatformRun(store,identity,async(w,p)=>
            {
                var row=await w.Db.Database.SqlQuery<PlatformAppearanceRow>($"""
                    SELECT theme_id AS "ThemeId",motion_mode AS "AnimationMode",version AS "Version"
                    FROM public.platform_appearance_preferences WHERE account={p.UserId}
                    """).SingleOrDefaultAsync(ct);
                return new { effectiveTheme=row?.ThemeId??"system",themeSource=row is null?"system":"account",
                    accountTheme=row?.ThemeId,animationMode=row?.AnimationMode??"Smooth",accountVersion=row?.Version??0 };
            },ct));
        root.MapPost("/account",(AppearanceSettingCommand input,IdentityStore store,RequestIdentity identity,CancellationToken ct)=>
            PlatformRun(store,identity,async(w,p)=>
            {
                if(input.Version<0 || input.BrandColors is { Count:>0 } || input.LogoId is not null) throw new InvalidInput();
                var theme=AppearancePreferenceRules.Theme(input.Reset?null:input.ThemeId);
                var motion=AppearancePreferenceRules.AnimationMode(input.Reset?null:input.AnimationMode);
                if(theme is null && motion is null)
                {
                    if(input.Version==0)
                    {
                        var exists=await w.Db.Database.SqlQuery<bool>($"""
                            SELECT EXISTS(SELECT FROM public.platform_appearance_preferences WHERE account={p.UserId}) AS "Value"
                            """).SingleAsync(ct);
                        if(exists) throw new DbUpdateConcurrencyException();
                    }
                    else
                    {
                        var deleted=await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            DELETE FROM public.platform_appearance_preferences WHERE account={p.UserId} AND version={input.Version}
                            """,ct);
                        if(deleted!=1) throw new DbUpdateConcurrencyException();
                    }
                    w.Record("appearance.platform.reset",p.UserId);
                    return Results.Ok(new { version=0 });
                }
                var changed=await w.Db.Database.SqlQuery<int>($"""
                    INSERT INTO public.platform_appearance_preferences(account,theme_id,motion_mode,version)
                    VALUES({p.UserId},{theme},{motion},1)
                    ON CONFLICT(account) DO UPDATE SET theme_id=EXCLUDED.theme_id,
                        motion_mode=COALESCE(EXCLUDED.motion_mode,platform_appearance_preferences.motion_mode),
                        version=platform_appearance_preferences.version+1,updated_at=clock_timestamp()
                    WHERE platform_appearance_preferences.version={input.Version}
                    RETURNING version AS "Value"
                    """).SingleOrDefaultAsync(ct);
                if(changed==0)
                    throw new DbUpdateConcurrencyException();
                w.Record("appearance.platform.update",p.UserId);
                return Results.Ok(new { version=changed });
            },ct));
    }

    private static Task<T> PlatformRun<T>(IdentityStore store,RequestIdentity identity,
        Func<IdentityWork,Principal,Task<T>> body,CancellationToken ct)
    {
        if(identity.Principal is not { TenantId:Guid tenant } principal || tenant!=Guid.Empty || store.Local)
            throw new AccessDenied();
        return store.Run(Guid.Empty,identity.OperationId,async w=>
        {
            w.Actor=principal.UserId;
            if(!await w.Accounts.AnyAsync(x=>x.Id==principal.UserId&&x.Active,w.Ct)) throw new AccessDenied();
            await w.Db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('gym.account_id',{principal.UserId.ToString("D")},true)",w.Ct);
            return await body(w,principal);
        },ct);
    }

    private static async Task<bool> ActiveBranch(IdentityWork work,Guid branch) =>
        await work.Db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public."Branches" WHERE "TenantId"={work.Scope} AND "Id"={branch} AND "Status"=1)
            AS "Value"
            """).SingleAsync(work.Ct);

    private static async Task<int> Write(IdentityWork work,string scope,Guid? branch,Guid? account,string? theme,
        Dictionary<string,string> colors,string? logo,string? motion,bool reset,int version,CancellationToken ct)
    {
        if(version<0 || scope is not ("tenant" or "branch" or "account")) throw new InvalidInput();
        var json=JsonSerializer.Serialize(colors,JsonSerializerOptions.Web);
        if(reset || theme is null && colors.Count==0 && logo is null && motion is null)
        {
            if(version==0)
            {
                var exists=await work.Db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT FROM public.appearance_preferences WHERE tenant={work.Scope}
                        AND scope={scope} AND branch IS NOT DISTINCT FROM {branch} AND account IS NOT DISTINCT FROM {account}) AS "Value"
                    """).SingleAsync(ct);
                if(exists) throw new DbUpdateConcurrencyException();
                return 0;
            }
            var removed=await work.Db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM public.appearance_preferences WHERE tenant={work.Scope} AND scope={scope}
                    AND branch IS NOT DISTINCT FROM {branch} AND account IS NOT DISTINCT FROM {account} AND version={version}
                """,ct);
            if(removed!=1) throw new DbUpdateConcurrencyException();
            return 0;
        }
        var newVersion=await work.Db.Database.SqlQuery<int>($"""
            INSERT INTO public.appearance_preferences(tenant,scope,branch,account,theme_id,brand_colors,version,logo_id,motion_mode)
            VALUES({work.Scope},{scope},{branch},{account},{theme},{json}::jsonb,1,{logo},{motion})
            ON CONFLICT ON CONSTRAINT appearance_preferences_identity DO UPDATE
              SET theme_id=EXCLUDED.theme_id,brand_colors=EXCLUDED.brand_colors,logo_id=EXCLUDED.logo_id,
                  motion_mode=COALESCE(EXCLUDED.motion_mode,appearance_preferences.motion_mode),
                  version=appearance_preferences.version+1,
                  updated_at=clock_timestamp()
              WHERE appearance_preferences.version={version}
            RETURNING version AS "Value"
            """).SingleOrDefaultAsync(ct);
        if(newVersion==0) throw new DbUpdateConcurrencyException();
        return newVersion;
    }
}
