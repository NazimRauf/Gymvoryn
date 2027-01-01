using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Gymvoryn.Backup;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Gymvoryn.Infrastructure.Identity;

public sealed record WindowsServiceAccountState(string AccountName, bool AccountExists,
    string? LocalApiAccount, string? DeviceWorkerAccount, bool BothStoppedAndDisabled,
    bool LeastPrivilegeValidated, bool ProfileProtectionReady, string? ProtectedKeyRingPath);
public sealed record WindowsServiceConfigurationState(string AccountName, string ConfigurationPath,
    string ProtectedKeyRingPath, bool ProtectedConfigurationVerified, bool TrustedTlsVerified,
    bool DatabaseRolesConnected);
public sealed record WindowsServiceProfilePaths(string ProtectedConfigurationPath, string DataProtectionKeyRingPath);

/// <summary>Creates the dedicated local identity and binds the two preinstalled, stopped services to it.
/// A generated password is retained only in protected memory and passed directly to Windows APIs.</summary>
public static class LocalServiceIdentityProvisioner
{
    public const string AccountName = "GymvorynService";
    public const string LocalApiServiceName = "GymvorynLocalApi";
    public const string DeviceWorkerServiceName = "GymvorynDeviceWorker";
    private const string DataProtectionPurpose = "Gymvoryn.LocalDeploymentConfiguration.v1";
    private const string PendingPasswordSecret = "Gymvoryn.ServiceIdentityProvisioning.Pending.v1";
    private static readonly char[] PasswordAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!#$%&()*+,-./:;<=>?@[]^_{|}~".ToCharArray();

    /// <summary>Pure policy check used by source tests and externally provisioned-account validation.</summary>
    public static void ValidateSharedLocalIdentity(string localApiAccount, string deviceWorkerAccount,
        string expectedAccount = AccountName)
    {
        var expected = NormalizeLocal(expectedAccount);
        var api = NormalizeConfigured(localApiAccount);
        var worker = NormalizeConfigured(deviceWorkerAccount);
        if (api != expected || worker != expected)
            throw new InvalidOperationException("Local API and Device Worker must use the same dedicated local Gymvoryn service account.");
    }

    public static void ValidateRequiredServiceLogonRights(IEnumerable<string> rights)
    {
        ArgumentNullException.ThrowIfNull(rights);
        var present = new HashSet<string>(rights, StringComparer.OrdinalIgnoreCase);
        if (!present.Contains("SeServiceLogonRight") ||
            !present.Contains("SeDenyInteractiveLogonRight") ||
            !present.Contains("SeDenyRemoteInteractiveLogonRight"))
            throw new InvalidOperationException("The dedicated service account must have service logon and explicit interactive/remote-interactive deny rights.");
    }

    /// <summary>Validates an account provisioned outside Gymvoryn. It never changes account or service state.</summary>
    [SupportedOSPlatform("windows")]
    public static WindowsServiceAccountState ValidateExternallyProvisioned(string accountName = AccountName)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var normalized = NormalizeLocal(accountName);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        ValidateSharedLocalIdentity(api.Account, worker.Account, normalized);
        if (!api.StoppedAndDisabled || !worker.StoppedAndDisabled)
            throw new InvalidOperationException("Service account validation requires both services to be stopped and disabled.");
        EnsureLocalUserExists(normalized);
        ValidateLeastPrivilegeGroups(normalized);
        ValidateServiceLogonRights(normalized);
        var profileReady = IsCurrentIdentity(normalized) && ValidateCurrentProfile();
        return new(normalized, true, api.Account, worker.Account, true, true, profileReady,
            profileReady ? GetCurrentProfileKeyRingPath() : null);
    }

    /// <summary>Provisioning is opt-in and requires an elevated local administrator. Services remain disabled.</summary>
    [SupportedOSPlatform("windows")]
    public static WindowsServiceAccountState Provision(string accountName = AccountName)
    {
        EnsureWindowsAdministrator();
        using var gate = new Mutex(false, @"Global\Gymvoryn.ServiceIdentity.Provisioning");
        var acquired = false;
        try
        {
            try { acquired = gate.WaitOne(TimeSpan.Zero); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new InvalidOperationException("Another service-identity provisioning operation is active.");
            return ProvisionCore(accountName);
        }
        finally { if (acquired) gate.ReleaseMutex(); }
    }

    [SupportedOSPlatform("windows")]
    private static WindowsServiceAccountState ProvisionCore(string accountName)
    {
        var normalized = NormalizeLocal(accountName);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        if (!api.StoppedAndDisabled || !worker.StoppedAndDisabled)
            throw new InvalidOperationException("Provisioning refuses to change a running or enabled service.");

        var apiAlreadyConfigured = IsLocalAccount(api.Account, normalized);
        var workerAlreadyConfigured = IsLocalAccount(worker.Account, normalized);
        if (apiAlreadyConfigured && workerAlreadyConfigured)
        {
            EnsureLocalUserExists(normalized);
            ValidateLeastPrivilegeGroups(normalized);
            ValidateServiceLogonRights(normalized);
            using var pendingPassword = ReadPendingPassword();
            var profileReady = IsCurrentIdentity(normalized) && ValidateCurrentProfile();
            if (pendingPassword is not null)
            {
                EnsureServiceProfileInitialized(normalized, pendingPassword);
                profileReady = true;
            }
            return new(normalized, true, api.Account, worker.Account, true, true, profileReady,
                profileReady ? GetCurrentProfileKeyRingPath() : null);
        }
        var apiIsInitial = StringComparer.OrdinalIgnoreCase.Equals(api.Account, "NT AUTHORITY\\LocalService");
        var workerIsInitial = StringComparer.OrdinalIgnoreCase.Equals(worker.Account, "NT AUTHORITY\\LocalService");
        if ((!apiIsInitial && !apiAlreadyConfigured) || (!workerIsInitial && !workerAlreadyConfigured))
            throw new InvalidOperationException("Provisioning only converts the two known disabled LocalService registrations or validates an already configured shared account.");

        using var existingPassword = ReadPendingPassword();
        var accountExists = LocalUserExists(normalized);
        if (accountExists && existingPassword is null)
            throw new InvalidOperationException("An account exists with incomplete service registration and no recoverable provisioning credential. Refusing to reset its password or disturb its DPAPI profile.");
        using var password = existingPassword ?? CreateRandomPassword();
        if (!accountExists)
        {
            StorePendingPassword(password);
            try { AddLocalUser(normalized, password); }
            catch { DeletePendingPassword(); throw; }
        }

        var changedApi = false;
        var changedWorker = false;
        try
        {
            AddServiceLogonRights(normalized);
            ValidateLeastPrivilegeGroups(normalized);
            ValidateServiceLogonRights(normalized);
            EnsureServiceProfileInitialized(normalized, password);
            if (apiIsInitial)
            {
                ConfigureServiceAccount(LocalApiServiceName, normalized, password);
                changedApi = true;
            }
            if (workerIsInitial)
            {
                ConfigureServiceAccount(DeviceWorkerServiceName, normalized, password);
                changedWorker = true;
            }

            var finalApi = ReadService(LocalApiServiceName);
            var finalWorker = ReadService(DeviceWorkerServiceName);
            ValidateSharedLocalIdentity(finalApi.Account, finalWorker.Account, normalized);
            if (!finalApi.StoppedAndDisabled || !finalWorker.StoppedAndDisabled)
                throw new InvalidOperationException("Provisioned services must remain stopped and disabled until protected deployment readiness is complete.");
            return new(normalized, true, finalApi.Account, finalWorker.Account, true, true, true,
                GetServiceProfileKeyRingPath(normalized));
        }
        catch
        {
            // Restore only the exact initial MSI state. Never delete an existing account or profile.
            if (changedWorker) _ = TryRestoreBuiltInServiceAccount(DeviceWorkerServiceName);
            if (changedApi) _ = TryRestoreBuiltInServiceAccount(LocalApiServiceName);
            // Keep the user/profile and the LSA-protected pending credential so an authorized
            // retry can complete or roll back without resetting the DPAPI master-key password.
            throw;
        }
    }

    /// <summary>Protects DB roles and trusted TLS metadata under the final account's DPAPI
    /// profile. When invoked by the elevated post-MSI bootstrap, it uses only the short-lived
    /// LSA-protected provisioning credential; no password is returned or logged.</summary>
    [SupportedOSPlatform("windows")]
    public static async Task<WindowsServiceConfigurationState> ProvisionProtectedConfigurationAsync(
        LocalDeploymentConfiguration configuration)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentNullException.ThrowIfNull(configuration);
        var normalized = NormalizeLocal(AccountName);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        ValidateSharedLocalIdentity(api.Account, worker.Account, normalized);
        if (!api.StoppedAndDisabled || !worker.StoppedAndDisabled)
            throw new InvalidOperationException("Protected configuration can only be provisioned while both services are stopped and disabled.");
        EnsureLocalUserExists(normalized);
        ValidateLeastPrivilegeGroups(normalized);
        ValidateServiceLogonRights(normalized);

        string? path = null;
        using var pendingPassword = IsCurrentIdentity(normalized) ? null : ReadPendingPassword();
        if (!IsCurrentIdentity(normalized) && pendingPassword is null)
            throw new InvalidOperationException("Protected configuration must be provisioned under the final service identity or during the authorized post-MSI provisioning session.");

        async Task SaveUnderServiceIdentity()
        {
            var keyRingPath = GetServiceProfileKeyRingPath(normalized);
            if (!Directory.Exists(keyRingPath)) throw new InvalidOperationException("Service profile key ring is not initialized.");
            EnsureNoReparseTraversal(keyRingPath);
            var root = Directory.GetParent(keyRingPath)?.FullName ?? throw new InvalidOperationException("Service profile path is invalid.");
            var provider = DataProtectionProvider.Create(new DirectoryInfo(keyRingPath), options => options.ProtectKeysWithDpapi());
            var protector = provider.CreateProtector(DataProtectionPurpose);
            var backupKeyProtector = provider.CreateProtector("Gymvoryn.InstallationBackupRecoveryKeys.v1");
            var backupKeyPath = Path.Combine(root, "installation-backup-recovery.gvk");
            using (ProtectedLocalBackupRecoveryKeys.InitializeOrOpen(backupKeyPath, backupKeyProtector)) { }
            var validated = ProtectedLocalDeploymentConfigurationProvider.Protect(configuration, protector);
            CryptographicOperations.ZeroMemory(validated);
            await VerifyDatabaseRoleAsync(configuration.LocalDatabase, "gym_local").ConfigureAwait(false);
            await VerifyDatabaseRoleAsync(configuration.LocalSetup, "gym_local_setup").ConfigureAwait(false);
            if (configuration.BackupDatabase is not null)
                await VerifyDatabaseRoleAsync(configuration.BackupDatabase, "gym_backup_reader").ConfigureAwait(false);
            if (configuration.RecoveryStageDatabase is not null)
                await VerifyDatabaseRoleAsync(configuration.RecoveryStageDatabase, "gym_recovery_stage").ConfigureAwait(false);
            path = Path.Combine(root, "deployment.gvc");
            ProtectedLocalDeploymentConfigurationProvider.ProvisionTrustedAndSave(path, configuration, protector);
        }

        if (pendingPassword is null) await SaveUnderServiceIdentity().ConfigureAwait(false);
        else
        {
            var pointer = Marshal.SecureStringToGlobalAllocUnicode(pendingPassword);
            try
            {
                if (!LogonUser(normalized, Environment.MachineName, pointer, 5, 0, out var token))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the dedicated service profile for configuration provisioning.");
                using (token) await WindowsIdentity.RunImpersonated(token, SaveUnderServiceIdentity).ConfigureAwait(false);
            }
            finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
        }
        if (path is null) throw new InvalidOperationException("Protected configuration publication did not complete.");
        // Keep the machine-LSA-protected retry credential until first-run migration,
        // activation and service readiness all succeed. Bootstrap explicitly clears it
        // only after the running service proves those initialization gates.
        return new(normalized, path, GetServiceProfileKeyRingPath(normalized), true, true, true);
    }

    /// <summary>Runs one explicitly authorized post-MSI operation under the final local
    /// service profile. The credential is read only from LSA private data and never returned.</summary>
    [SupportedOSPlatform("windows")]
    public static async Task RunAuthorizedUnderServiceIdentityAsync(Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var expected = NormalizeLocal(AccountName);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        ValidateSharedLocalIdentity(api.Account, worker.Account, expected);
        if (!api.StoppedAndDisabled || !worker.StoppedAndDisabled)
            throw new InvalidOperationException("Offline migration requires both services stopped and disabled; no operation was started.");
        ValidateLeastPrivilegeGroups(expected);
        ValidateServiceLogonRights(expected);

        if (IsCurrentIdentity(expected))
        {
            await operation().ConfigureAwait(false);
            return;
        }

        EnsureWindowsAdministrator();
        using var password = ReadPendingPassword();
        if (password is null)
            throw new InvalidOperationException("Protected service identity retry credential is unavailable. Run this command directly under the authorized GymvorynService identity; no credential was requested or reset.");
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            if (!LogonUser(expected, Environment.MachineName, pointer, 5, 0, out var token))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the protected service identity for the authorized migration operation.");
            using (token) await WindowsIdentity.RunImpersonated(token, operation).ConfigureAwait(false);
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }

    /// <summary>Erases the LSA retry credential only after both configured services are
    /// running under the dedicated identity and the Local API proves trusted HTTPS readiness
    /// plus an initialized license state.</summary>
    [SupportedOSPlatform("windows")]
    public static async Task CompleteInitializationAndClearRetryCredentialAsync(int httpsPort,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        EnsureWindowsAdministrator();
        if (httpsPort is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(httpsPort));
        var expected = NormalizeLocal(AccountName);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        ValidateSharedLocalIdentity(api.Account, worker.Account, expected);
        if (api.StartType != 2 || worker.StartType != 2 || api.State != 4 || worker.State != 4)
            throw new InvalidOperationException("Both Gymvoryn services must be configured automatic and running before retry-secret cleanup.");

        using var handler = new System.Net.Http.HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            CheckCertificateRevocationList = true
        };
        using var client = new System.Net.Http.HttpClient(handler)
        {
            BaseAddress = new Uri($"https://127.0.0.1:{httpsPort}/", UriKind.Absolute),
            Timeout = TimeSpan.FromSeconds(4)
        };
        using (var ready = await client.GetAsync("health/ready", cancellationToken).ConfigureAwait(false))
            if (!ready.IsSuccessStatusCode) throw new InvalidOperationException("Local API database readiness was not verified; retry credential was retained.");
        using (var licenseResponse = await client.GetAsync("health/license", cancellationToken).ConfigureAwait(false))
        {
            if (!licenseResponse.IsSuccessStatusCode) throw new InvalidOperationException("Local API license readiness was not verified; retry credential was retained.");
            var status = await licenseResponse.Content.ReadFromJsonAsync<LocalLicenseReadiness>(cancellationToken).ConfigureAwait(false);
            if (status?.State is not ("Verified" or "Grace" or "Refresh pending"))
                throw new InvalidOperationException("A valid installation license was not verified; retry credential was retained.");
        }

        using var pending = ReadPendingPassword();
        if (pending is not null) DeletePendingPassword();
    }

    private static async Task VerifyDatabaseRoleAsync(string connectionString, string expectedRole)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = new Npgsql.NpgsqlCommand("""
            SELECT current_user, r.rolcanlogin AND NOT r.rolsuper AND NOT r.rolbypassrls
                AND NOT r.rolcreaterole AND NOT r.rolcreatedb
                AND NOT EXISTS(SELECT FROM pg_auth_members m WHERE m.member=r.oid)
            FROM pg_roles r WHERE r.rolname=current_user
            """, connection) { CommandTimeout = 10 };
        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        if (!await reader.ReadAsync().ConfigureAwait(false) ||
            !StringComparer.Ordinal.Equals(reader.GetString(0), expectedRole) || !reader.GetBoolean(1))
            throw new InvalidOperationException("Database credentials did not authenticate as the expected restricted Gymvoryn role.");
    }

    [SupportedOSPlatform("windows")]
    public static void ValidateCurrentSharedServiceIdentity(string expectedAccount = AccountName)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var expected = NormalizeLocal(expectedAccount);
        var current = NormalizeConfigured(WindowsIdentity.GetCurrent().Name ?? string.Empty);
        var api = ReadService(LocalApiServiceName);
        var worker = ReadService(DeviceWorkerServiceName);
        ValidateSharedLocalIdentity(api.Account, worker.Account, expected);
        if (current != expected)
            throw new InvalidOperationException("The running service process is not using the configured dedicated local service identity.");
    }

    [SupportedOSPlatform("windows")]
    public static WindowsServiceProfilePaths GetCurrentServiceProfilePaths(string expectedAccount = AccountName)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var expected = NormalizeLocal(expectedAccount);
        if (!IsCurrentIdentity(expected))
            throw new UnauthorizedAccessException("Deployment profile paths are available only under the final service identity.");
        var keyRing = GetCurrentProfileKeyRingPath();
        EnsureNoReparseTraversal(keyRing);
        var root = Directory.GetParent(keyRing)?.FullName ?? throw new InvalidOperationException("Service profile path is invalid.");
        return new(Path.Combine(root, "deployment.gvc"), keyRing);
    }

    public static string NormalizeLocal(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Local account name is required.", nameof(value));
        var name = value.Trim();
        if (name.StartsWith(".\\", StringComparison.Ordinal)) name = name[2..];
        if (name.Contains('\\') || name.Contains('@') || name.Length is < 1 or > 20 ||
            !char.IsAsciiLetter(name[0]) || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not '_' and not '-' and not '.'))
            throw new ArgumentException("A simple local Windows account name is required; domain and virtual-service identities are rejected.", nameof(value));
        if (new[] { "LocalSystem", "LocalService", "NetworkService", "Guest", "Administrator" }
            .Any(reserved => StringComparer.OrdinalIgnoreCase.Equals(name, reserved)))
            throw new ArgumentException("A dedicated named local account is required; built-in Windows identities are rejected.", nameof(value));
        return name;
    }

    private static string NormalizeConfigured(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("Windows service identity is unavailable.");
        var text = value.Trim();
        var separator = text.IndexOf('\\');
        if (separator < 0) return NormalizeLocal(text);
        var domain = text[..separator];
        var account = NormalizeLocal(text[(separator + 1)..]);
        if (domain != "." && !StringComparer.OrdinalIgnoreCase.Equals(domain, Environment.MachineName))
            throw new InvalidOperationException("Domain service identities are not accepted for this local installation.");
        return account;
    }

    private static SecureString CreateRandomPassword()
    {
        var chars = new char[64];
        try
        {
            for (var i = 0; i < chars.Length; i++) chars[i] = PasswordAlphabet[RandomNumberGenerator.GetInt32(PasswordAlphabet.Length)];
            var value = new SecureString();
            foreach (var ch in chars) value.AppendChar(ch);
            value.MakeReadOnly();
            return value;
        }
        finally { Array.Clear(chars); }
    }

    private static bool IsLocalAccount(string value, string accountName)
    {
        try { return StringComparer.OrdinalIgnoreCase.Equals(NormalizeConfigured(value), accountName); }
        catch (InvalidOperationException) { return false; }
        catch (ArgumentException) { return false; }
    }

    private static void EnsureWindowsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Local service provisioning requires Windows.");
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException("Run the explicit provisioning command from an elevated local administrator session.");
    }

    [SupportedOSPlatform("windows")]
    private static void AddLocalUser(string name, SecureString password)
    {
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            var info = new UserInfo1 { Name = name, Password = pointer, Privilege = 1,
                Comment = "Gymvoryn local service identity", Flags = 0x00010241 };
            var status = NetUserAdd(null, 1, ref info, out _);
            if (status != 0) throw new Win32Exception((int)status, "Could not create the dedicated local service account.");
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }

    [SupportedOSPlatform("windows")]
    private static void EnsureLocalUserExists(string name)
    {
        var status = NetUserGetInfo(null, name, 1, out var buffer);
        if (status != 0) throw new Win32Exception((int)status, "Dedicated local service account does not exist.");
        try
        {
            var account = Marshal.PtrToStructure<UserInfo1>(buffer);
            if ((account.Flags & 0x00000002) != 0)
                throw new InvalidOperationException("Dedicated local service account is disabled.");
        }
        finally { if (buffer != IntPtr.Zero) NetApiBufferFree(buffer); }
    }

    [SupportedOSPlatform("windows")]
    private static bool LocalUserExists(string name)
    {
        var status = NetUserGetInfo(null, name, 0, out var buffer);
        if (buffer != IntPtr.Zero) NetApiBufferFree(buffer);
        return status == 0;
    }

    [SupportedOSPlatform("windows")]
    private static void ValidateLeastPrivilegeGroups(string name)
    {
        var status = NetUserGetLocalGroups(null, name, 0, 1, out var buffer, uint.MaxValue, out var read, out _);
        if (status != 0) throw new Win32Exception((int)status, "Could not validate local service-account group membership.");
        try
        {
            var blocked = new[]
            {
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinRemoteDesktopUsersSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinBackupOperatorsSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinPowerUsersSid, null)
            };
            for (var i = 0; i < read; i++)
            {
                var groupName = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, checked((int)i * IntPtr.Size)));
                if (string.IsNullOrWhiteSpace(groupName)) throw new InvalidOperationException("Local service group membership could not be read.");
                var group = (SecurityIdentifier)new NTAccount(Environment.MachineName, groupName).Translate(typeof(SecurityIdentifier));
                if (blocked.Any(denied => group.Equals(denied)))
                    throw new InvalidOperationException("The Gymvoryn service identity must not belong to an administrative or interactive privileged group.");
            }
        }
        finally { if (buffer != IntPtr.Zero) NetApiBufferFree(buffer); }
    }

    [SupportedOSPlatform("windows")]
    private static void AddServiceLogonRights(string name)
    {
        ChangeLsaRight(name, add: true, "SeServiceLogonRight", "SeDenyInteractiveLogonRight", "SeDenyRemoteInteractiveLogonRight");
    }

    [SupportedOSPlatform("windows")]
    private static void ValidateServiceLogonRights(string name)
    {
        var sid = (SecurityIdentifier)new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier));
        var sidBytes = new byte[sid.BinaryLength]; sid.GetBinaryForm(sidBytes, 0);
        var sidPointer = Marshal.AllocHGlobal(sidBytes.Length);
        try
        {
            Marshal.Copy(sidBytes, 0, sidPointer, sidBytes.Length);
            using var policy = OpenLsaPolicy(0x00000004);
            var status = LsaEnumerateAccountRights(policy, sidPointer, out var rightsPointer, out var count);
            if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not validate service-account logon rights.");
            try
            {
                var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var stride = Marshal.SizeOf<LsaUnicodeString>();
                for (var i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<LsaUnicodeString>(IntPtr.Add(rightsPointer, checked((int)i * stride)));
                    if (item.Buffer != IntPtr.Zero && item.Length > 0) required.Add(Marshal.PtrToStringUni(item.Buffer, item.Length / 2) ?? string.Empty);
                }
                ValidateRequiredServiceLogonRights(required);
            }
            finally { if (rightsPointer != IntPtr.Zero) _ = LsaFreeMemory(rightsPointer); }
        }
        finally { Marshal.FreeHGlobal(sidPointer); }
    }

    [SupportedOSPlatform("windows")]
    private static void ChangeLsaRight(string name, bool add, params string[] rights)
    {
        var sid = (SecurityIdentifier)new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier));
        var sidBytes = new byte[sid.BinaryLength]; sid.GetBinaryForm(sidBytes, 0);
        var sidPointer = Marshal.AllocHGlobal(sidBytes.Length);
        var attributes = IntPtr.Zero;
        try
        {
            Marshal.Copy(sidBytes, 0, sidPointer, sidBytes.Length);
            var status = LsaOpenPolicy(IntPtr.Zero, IntPtr.Zero, 0x00000800 | 0x00000010, out var policy);
            if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not open local security policy.");
            try
            {
            var nativeRights = new LsaUnicodeString[rights.Length];
                attributes = Marshal.AllocHGlobal(Marshal.SizeOf<LsaUnicodeString>() * rights.Length);
            try
            {
                for (var i = 0; i < rights.Length; i++)
                {
                    nativeRights[i] = new LsaUnicodeString(rights[i]);
                    Marshal.StructureToPtr(nativeRights[i], IntPtr.Add(attributes, i * Marshal.SizeOf<LsaUnicodeString>()), false);
                }
                status = add
                    ? LsaAddAccountRights(policy, sidPointer, attributes, rights.Length)
                    : LsaRemoveAccountRights(policy, sidPointer, false, attributes, rights.Length);
                if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not assign the minimum service logon rights.");
            }
            finally
            {
                foreach (var right in nativeRights)
                    if (right.Buffer != IntPtr.Zero) Marshal.FreeHGlobal(right.Buffer);
            }
            }
            finally { _ = LsaClose(policy.DangerousGetHandle()); }
        }
        finally
        {
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(sidPointer);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void StorePendingPassword(SecureString password)
    {
        using var policy = OpenLsaPolicy(0x00000020);
        var key = new LsaUnicodeString(PendingPasswordSecret);
        var secretPointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        var secretStructPointer = Marshal.AllocHGlobal(Marshal.SizeOf<LsaUnicodeString>());
        try
        {
            var secret = new LsaUnicodeString(password.Length * 2, password.Length * 2, secretPointer);
            Marshal.StructureToPtr(secret, secretStructPointer, false);
            var status = LsaStorePrivateData(policy.DangerousGetHandle(), ref key, secretStructPointer);
            if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not protect the short-lived provisioning recovery credential in LSA.");
        }
        finally
        {
            Marshal.FreeHGlobal(key.Buffer);
            Marshal.FreeHGlobal(secretStructPointer);
            Marshal.ZeroFreeGlobalAllocUnicode(secretPointer);
        }
    }

    [SupportedOSPlatform("windows")]
    private static SecureString? ReadPendingPassword()
    {
        using var policy = OpenLsaPolicy(0x00000004);
        var key = new LsaUnicodeString(PendingPasswordSecret);
        try
        {
            var status = LsaRetrievePrivateData(policy.DangerousGetHandle(), ref key, out var secretPointer);
            if (status == 0xC0000034) return null; // STATUS_OBJECT_NAME_NOT_FOUND
            if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not read the protected provisioning recovery state.");
            if (secretPointer == IntPtr.Zero) throw new CryptographicException("Protected provisioning recovery state is invalid.");
            try
            {
                var secret = Marshal.PtrToStructure<LsaUnicodeString>(secretPointer);
                if (secret.Length is < 64 or > 512 || secret.Length % 2 != 0 || secret.Buffer == IntPtr.Zero)
                    throw new CryptographicException("Protected provisioning recovery state is outside bounds.");
                var password = new SecureString();
                for (var offset = 0; offset < secret.Length; offset += 2)
                    password.AppendChar((char)Marshal.ReadInt16(secret.Buffer, offset));
                password.MakeReadOnly();
                return password;
            }
            finally { _ = LsaFreeMemory(secretPointer); }
        }
        finally { Marshal.FreeHGlobal(key.Buffer); }
    }

    [SupportedOSPlatform("windows")]
    private static void DeletePendingPassword()
    {
        using var policy = OpenLsaPolicy(0x00000020);
        var key = new LsaUnicodeString(PendingPasswordSecret);
        try
        {
            var status = LsaStorePrivateData(policy.DangerousGetHandle(), ref key, IntPtr.Zero);
            if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not remove the completed provisioning recovery credential from LSA.");
        }
        finally { Marshal.FreeHGlobal(key.Buffer); }
    }

    [SupportedOSPlatform("windows")]
    private static SafeLsaPolicyHandle OpenLsaPolicy(uint access)
    {
        var status = LsaOpenPolicy(IntPtr.Zero, IntPtr.Zero, access, out var policy);
        if (status != 0) throw new Win32Exception((int)LsaNtStatusToWinError(status), "Could not access the protected local provisioning state.");
        return policy;
    }

    private sealed record ServiceConfig(string Account, uint StartType, uint State)
    {
        internal bool StoppedAndDisabled => StartType == 4 && State == 1;
    }

    private sealed record LocalLicenseReadiness(string State, DateTimeOffset? Verified, DateTimeOffset? Expires);

    [SupportedOSPlatform("windows")]
    private static ServiceConfig ReadService(string serviceName)
    {
        using var scm = OpenSCManager(null, null, 0x0001);
        if (scm.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Service Control Manager is unavailable.");
        using var service = OpenService(scm, serviceName, 0x0001 | 0x0004);
        if (service.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), $"Required installed service is unavailable: {serviceName}.");
        _ = QueryServiceConfig(service, IntPtr.Zero, 0, out var required);
        if (required == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect service configuration.");
        var buffer = Marshal.AllocHGlobal((int)required);
        try
        {
            if (!QueryServiceConfig(service, buffer, required, out _)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var config = Marshal.PtrToStructure<QueryServiceConfigNative>(buffer);
            if (!QueryServiceStatus(service, out var status)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var account = Marshal.PtrToStringUni(config.StartName) ?? string.Empty;
            return new(account, config.StartType, status.CurrentState);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [SupportedOSPlatform("windows")]
    private static void ConfigureServiceAccount(string serviceName, string accountName, SecureString password)
    {
        using var scm = OpenSCManager(null, null, 0x0001);
        if (scm.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        using var service = OpenService(scm, serviceName, 0x0001 | 0x0002 | 0x0004);
        if (service.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!QueryServiceStatus(service, out var status) || status.CurrentState != 1)
            throw new InvalidOperationException("Only stopped services may receive the provisioned service identity.");
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            if (!ChangeServiceConfig(service, uint.MaxValue, uint.MaxValue, uint.MaxValue,
                    null, null, IntPtr.Zero, null, string.Concat(".\\", accountName), pointer, null))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not configure service identity for {serviceName}.");
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }

    [SupportedOSPlatform("windows")]
    private static bool TryRestoreBuiltInServiceAccount(string serviceName)
    {
        try
        {
            using var scm = OpenSCManager(null, null, 0x0001);
            if (scm.IsInvalid) return false;
            using var service = OpenService(scm, serviceName, 0x0001 | 0x0002 | 0x0004);
            if (service.IsInvalid || !QueryServiceStatus(service, out var status) || status.CurrentState != 1) return false;
            return ChangeServiceConfig(service, uint.MaxValue, uint.MaxValue, uint.MaxValue, null, null,
                IntPtr.Zero, null, "NT AUTHORITY\\LocalService", IntPtr.Zero, null);
        }
        catch { return false; }
    }

    [SupportedOSPlatform("windows")]
    private static void EnsureServiceProfileInitialized(string accountName, SecureString? password)
    {
        if (password is null)
        {
            if (!StringComparer.OrdinalIgnoreCase.Equals(Environment.UserName, accountName))
                throw new InvalidOperationException("Externally provisioned identity must be validated by running this check under that service account.");
            InitializeCurrentProfile();
            return;
        }

        var pointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            if (!LogonUser(accountName, Environment.MachineName, pointer, 5, 0, out var token))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the service identity profile token.");
            using (token)
            {
                var profile = new ProfileInfo { Size = Marshal.SizeOf<ProfileInfo>(), Flags = 0x00000001, UserName = accountName };
                if (!LoadUserProfile(token, ref profile)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not initialize the service identity profile.");
                try
                {
                    var keyRingPath = GetServiceProfileKeyRingPath(accountName);
                    WindowsIdentity.RunImpersonated(token, () => InitializeProfile(keyRingPath));
                }
                finally { _ = UnloadUserProfile(token, profile.Profile); }
            }
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }

    [SupportedOSPlatform("windows")]
    private static void InitializeCurrentProfile()
    {
        InitializeProfile(GetCurrentProfileKeyRingPath());
    }

    [SupportedOSPlatform("windows")]
    private static void InitializeProfile(string keyRing)
    {
        EnsureNoReparseTraversal(keyRing);
        Directory.CreateDirectory(keyRing);
        EnsureNoReparseTraversal(keyRing);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(keyRing), options => options.ProtectKeysWithDpapi());
        var protector = provider.CreateProtector(DataProtectionPurpose);
        var challenge = RandomNumberGenerator.GetBytes(32);
        try
        {
            var encrypted = protector.Protect(challenge);
            var clear = protector.Unprotect(encrypted);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(challenge, clear))
                    throw new CryptographicException("Service profile protection self-test failed.");
            }
            finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(clear); }
        }
        finally { CryptographicOperations.ZeroMemory(challenge); }
    }

    [SupportedOSPlatform("windows")]
    private static bool ValidateCurrentProfile()
    {
        var keyRing = GetCurrentProfileKeyRingPath();
        if (!Directory.Exists(keyRing)) return false;
        EnsureNoReparseTraversal(keyRing);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(keyRing), options => options.ProtectKeysWithDpapi());
        var protector = provider.CreateProtector(DataProtectionPurpose);
        var challenge = RandomNumberGenerator.GetBytes(32);
        try
        {
            var encrypted = protector.Protect(challenge);
            var clear = protector.Unprotect(encrypted);
            try { return CryptographicOperations.FixedTimeEquals(challenge, clear); }
            finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(clear); }
        }
        finally { CryptographicOperations.ZeroMemory(challenge); }
    }

    private static string GetCurrentProfileKeyRingPath()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(profile) || !Path.IsPathFullyQualified(profile))
            throw new InvalidOperationException("Service identity profile is unavailable.");
        return Path.Combine(profile, "Gymvoryn", "DataProtection");
    }

    private static void EnsureNoReparseTraversal(string path)
    {
        for (var current = new DirectoryInfo(Path.GetFullPath(path)); current is not null; current = current.Parent)
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Service profile reparse traversal is rejected.");
    }

    [SupportedOSPlatform("windows")]
    private static string GetServiceProfileKeyRingPath(string name)
    {
        var sid = (SecurityIdentifier)new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier));
        using var profile = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid.Value}", writable: false)
            ?? throw new InvalidOperationException("Windows has not registered the dedicated service profile.");
        var profilePath = profile.GetValue("ProfileImagePath") as string;
        if (string.IsNullOrWhiteSpace(profilePath)) throw new InvalidOperationException("Dedicated service profile path is unavailable.");
        var keyRing = Path.Combine(Environment.ExpandEnvironmentVariables(profilePath), "AppData", "Local", "Gymvoryn", "DataProtection");
        if (!Path.IsPathFullyQualified(keyRing)) throw new InvalidOperationException("Dedicated service profile path is invalid.");
        return keyRing;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsCurrentIdentity(string name) =>
        StringComparer.OrdinalIgnoreCase.Equals(NormalizeConfigured(WindowsIdentity.GetCurrent().Name ?? string.Empty), name);

    private sealed class SafeScHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafeScHandle() : base(true) { }
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct UserInfo1 { public string Name; public IntPtr Password; public uint PasswordAge; public uint Privilege; public string? HomeDirectory; public string? Comment; public uint Flags; public string? ScriptPath; }
    [StructLayout(LayoutKind.Sequential)]
    private struct QueryServiceConfigNative { public uint ServiceType; public uint StartType; public uint ErrorControl; public IntPtr BinaryPathName; public IntPtr LoadOrderGroup; public uint TagId; public IntPtr Dependencies; public IntPtr StartName; public IntPtr DisplayName; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus { public uint ServiceType; public uint CurrentState; public uint ControlsAccepted; public uint Win32ExitCode; public uint ServiceSpecificExitCode; public uint CheckPoint; public uint WaitHint; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProfileInfo { public int Size; public int Flags; public string UserName; public string? ProfilePath; public string? DefaultPath; public string? ServerName; public string? PolicyPath; public IntPtr Profile; }
    [StructLayout(LayoutKind.Sequential)]
    private struct LsaUnicodeString
    {
        public ushort Length; public ushort MaximumLength; public IntPtr Buffer;
        public LsaUnicodeString(string value) { Length = checked((ushort)(value.Length * 2)); MaximumLength = checked((ushort)(Length + 2)); Buffer = Marshal.StringToHGlobalUni(value); }
        public LsaUnicodeString(int length, int maximumLength, IntPtr buffer) { Length = checked((ushort)length); MaximumLength = checked((ushort)maximumLength); Buffer = buffer; }
    }

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)] private static extern uint NetUserAdd(string? server, uint level, ref UserInfo1 buffer, out uint parameterError);
    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)] private static extern uint NetUserGetInfo(string? server, string user, uint level, out IntPtr buffer);
    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)] private static extern uint NetUserGetLocalGroups(string? server, string user, uint level, uint flags, out IntPtr buffer, uint preferredMaximumLength, out uint entriesRead, out uint totalEntries);
    [DllImport("Netapi32.dll")] private static extern uint NetApiBufferFree(IntPtr buffer);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeScHandle OpenSCManager(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeScHandle OpenService(SafeScHandle scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool CloseServiceHandle(IntPtr handle);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "QueryServiceConfigW")] private static extern bool QueryServiceConfig(SafeScHandle service, IntPtr config, uint size, out uint required);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool QueryServiceStatus(SafeScHandle service, out ServiceStatus status);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "ChangeServiceConfigW")] private static extern bool ChangeServiceConfig(SafeScHandle service, uint type, uint start, uint error, string? binary, string? group, IntPtr tag, string? dependencies, string? account, IntPtr password, string? display);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaOpenPolicy(IntPtr systemName, IntPtr attributes, uint access, out SafeLsaPolicyHandle policy);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaAddAccountRights(SafeLsaPolicyHandle policy, IntPtr sid, IntPtr rights, int count);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaRemoveAccountRights(SafeLsaPolicyHandle policy, IntPtr sid, bool allRights, IntPtr rights, int count);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaEnumerateAccountRights(SafeLsaPolicyHandle policy, IntPtr sid, out IntPtr userRights, out uint countOfRights);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaStorePrivateData(IntPtr policy, ref LsaUnicodeString keyName, IntPtr privateData);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern uint LsaRetrievePrivateData(IntPtr policy, ref LsaUnicodeString keyName, out IntPtr privateData);
    [DllImport("advapi32.dll")] private static extern uint LsaFreeMemory(IntPtr buffer);
    [DllImport("advapi32.dll")] private static extern uint LsaNtStatusToWinError(uint status);
    [DllImport("advapi32.dll")] private static extern uint LsaClose(IntPtr policy);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "LogonUserW")] private static extern bool LogonUser(string user, string domain, IntPtr password, int logonType, int provider, out SafeAccessTokenHandle token);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "LoadUserProfileW")] private static extern bool LoadUserProfile(SafeAccessTokenHandle token, ref ProfileInfo profile);
    [DllImport("userenv.dll", SetLastError = true, EntryPoint = "UnloadUserProfile")] private static extern bool UnloadUserProfile(SafeAccessTokenHandle token, IntPtr profile);

    private sealed class SafeLsaPolicyHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafeLsaPolicyHandle() : base(true) { }
        protected override bool ReleaseHandle() => LsaClose(handle) == 0;
    }
}
