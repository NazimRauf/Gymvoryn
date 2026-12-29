namespace Gymvoryn.Application.Security;

public static class AccessRules
{
    private static readonly Dictionary<string, string> Actions = new()
    {
        ["dashboard"] = "view",
        ["tenants"] = "view create update configure",
        ["branches"] = "view create update configure",
        ["users"] = "view create update",
        ["roles"] = "view create configure",
        ["members"] = "view create update delete export",
        ["memberships"] = "view create update approve export",
        ["attendance"] = "view create update export",
        ["installations"] = "view configure",
        ["devices"] = "view configure",
        ["finance"] = "view create approve export collect verify discount refund reverse statement reconcile accounts configure income transfer open close variance period reopen reports",
        ["expenses"] = "view create update approve export post reverse",
        ["reports"] = "view export",
        ["billing"] = "view configure approve",
        ["licensing"] = "view configure",
        ["sync"] = "view configure",
        ["backup"] = "view create configure",
        ["restore"] = "approve",
        ["settings"] = "view configure",
        ["audit"] = "view export"
    };

    public static IEnumerable<string> Permissions =>
        Actions.SelectMany(x => x.Value.Split(' ').Select(action => x.Key + "." + action));

    public static bool PlatformRole(string role) =>
        role is "SuperAdmin" or "PlatformAdministrator" or "SupportOperator";

    public static bool GymRole(string role) =>
        role is "GymOwner" or "Manager" or "Receptionist" or "Trainer" or "Accountant";

    public static bool CanDelegate(string permission) =>
        Permissions.Contains(permission) && permission.Split('.')[0] is
            "dashboard" or "members" or "memberships" or "attendance" or "reports" or "branches" or "expenses"
            && permission != "branches.configure";

    public static string[] Grants(string role) => role switch
    {
        "SuperAdmin" => Permissions.Where(p => p.Split('.')[0] is "tenants" or "installations" or "billing" or "licensing"
            or "users" or "audit" or "settings" or "dashboard" || p == "roles.view").ToArray(),
        "PlatformAdministrator" => ["dashboard.view","tenants.view","tenants.update","installations.view","billing.view","licensing.view","audit.view"],
        "SupportOperator" => ["dashboard.view","tenants.view"],
        "GymOwner" => Permissions.Where(p => p.Split('.')[0] is not ("tenants" or "installations" or "billing" or "licensing")).ToArray(),
        "Manager" => ["dashboard.view","branches.view","members.view","members.create","members.update",
            "memberships.view","memberships.create","attendance.view","attendance.create","reports.view","expenses.view"],
        "Receptionist" => ["finance.open","finance.close","finance.view","finance.collect","dashboard.view","branches.view","members.view","members.create","attendance.view","attendance.create"],
        "Trainer" => ["dashboard.view","branches.view","attendance.view","members.view"],
        "Accountant" => ["finance.accounts","finance.reports","finance.variance","expenses.approve","expenses.post","dashboard.view","branches.view","finance.view","finance.verify","finance.statement","finance.reconcile","finance.export","expenses.view","expenses.create","reports.view"],
        _ => []
    };
}
