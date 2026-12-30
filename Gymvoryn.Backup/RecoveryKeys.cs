using System.Security.Cryptography;

namespace Gymvoryn.Backup;

// The two independent custodians receive different OAEP wrappings of the same random key.
public sealed record WrappedKey(Guid Id,byte[] Worker,byte[] Recovery)
{
    public static WrappedKey Create(RSA worker,RSA recovery)
    {
        if(worker.KeySize<3072 || recovery.KeySize<3072 ||
            worker.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(recovery.ExportSubjectPublicKeyInfo()))
            throw new CryptographicException();
        var secret=RandomNumberGenerator.GetBytes(32);
        try
        {
            return new(Guid.NewGuid(),worker.Encrypt(secret,RSAEncryptionPadding.OaepSHA256),
                recovery.Encrypt(secret,RSAEncryptionPadding.OaepSHA256));
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }
}

public sealed class WrappedKeyRing(Guid active,IReadOnlyDictionary<Guid,byte[]> wrapped,Func<RSA> openPrivateKey):IRecoveryKeys
{
    public Guid Active=>active;
    public byte[] Open(Guid id)
    {
        if(!wrapped.TryGetValue(id,out var bytes)) throw new CryptographicException();
        using var rsa=openPrivateKey();
        if(rsa.KeySize<3072) throw new CryptographicException();
        return rsa.Decrypt(bytes,RSAEncryptionPadding.OaepSHA256);
    }
}
