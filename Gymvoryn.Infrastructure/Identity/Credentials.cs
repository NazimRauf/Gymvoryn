using System.Security.Cryptography;
using System.Text;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OtpNet;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed class Credentials(IDataProtectionProvider provider)
{
    private readonly PasswordHasher<Account> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        IterationCount = 220_000
    }));

    private static readonly Account Dummy = new() { Login = "", Name = "", Role = "" };
    private readonly string _dummyHash = new PasswordHasher<Account>(
        Options.Create(new PasswordHasherOptions { IterationCount = 220_000 })).HashPassword(Dummy, Random());

    internal static string Random() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static string Text(string? text, int limit = 100)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > limit || text.Any(char.IsControl))
            throw new InvalidInput();
        return text.Trim();
    }

    internal static string Normalize(string login)
    {
        var text = Text(login);
        if (text.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or '@' or '+')))
            throw new InvalidInput();
        return text.ToUpperInvariant();
    }

    internal string Hash(Account account, string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 15 or > 128 ||
            password.Distinct().Count() < 5 || password.Contains(account.Login, StringComparison.OrdinalIgnoreCase)
                && account.Login.Length >= 5)
            throw new InvalidInput();
        return _hasher.HashPassword(account, password);
    }

    internal bool Verify(Account? account, string password)
    {
        if (password is not { Length: > 0 and <= 128 }) return false;
        var result = _hasher.VerifyHashedPassword(account ?? Dummy, account?.PasswordHash ?? _dummyHash, password);
        if (account?.PasswordHash is null || result == PasswordVerificationResult.Failed) return false;
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            account.PasswordHash = _hasher.HashPassword(account, password);
        return true;
    }

    private IDataProtector Protector(Account account) =>
        provider.CreateProtector("Gymvoryn.Totp.v1", account.ScopeId.ToString(), account.Id.ToString());

    internal string Enroll(Account user)
    {
        if (user.ProtectedSeed is null)
        {
            var seed = Base32Encoding.ToString(RandomNumberGenerator.GetBytes(20));
            user.ProtectedSeed = Protector(user).Protect(seed);
            return seed;
        }
        return Protector(user).Unprotect(user.ProtectedSeed);
    }

    internal bool SecondFactor(Account user, string? code, DateTimeOffset now)
    {
        if (user.ProtectedSeed is null || code is not { Length: 6 or 64 }) return false;
        if (code.Length == 64)
        {
            var hash = Digest(code);
            if (!user.RecoveryHashes.Contains(hash)) return false;
            user.RecoveryHashes = user.RecoveryHashes.Where(x => x != hash).ToArray();
            user.Stamp = Guid.NewGuid();
            return true;
        }

        var totp = new Totp(Base32Encoding.ToBytes(Protector(user).Unprotect(user.ProtectedSeed)));
        if (!totp.VerifyTotp(now.UtcDateTime, code, out var step, new VerificationWindow(1, 1)) ||
            step <= user.LastStep) return false;
        user.LastStep = step;
        return true;
    }
}
