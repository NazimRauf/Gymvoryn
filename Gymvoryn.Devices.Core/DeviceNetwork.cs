using System.Net;
using System.Security.Authentication;

namespace Gymvoryn.Devices.Core;

public static class DeviceNetwork
{
    public static bool IsPrivateHost(IPAddress address) => address.GetAddressBytes() is
        [10, _, _, > 0 and < 255] or [172, >= 16 and <= 31, _, > 0 and < 255] or [192, 168, _, > 0 and < 255];
    internal const int ResponseLimit = 65_536;
    internal static Uri AuthorizedOrigin(DeviceScope requested, DeviceScope authorized, string address, int port,
        IPEndPoint endpoint)
    {
        if (!requested.Valid || requested != authorized || address != endpoint.Address.ToString() ||
            port != endpoint.Port || port is < 1 or > 65535 || !IsPrivateHost(endpoint.Address))
            throw new InvalidDataException();
        return new UriBuilder("https", address, port).Uri;
    }

    internal static SocketsHttpHandler RestrictedHandler(CredentialCache cache, TimeSpan timeout)
    {
        return new SocketsHttpHandler{
            Credentials=cache,AllowAutoRedirect=false,UseProxy=false,UseCookies=false,PreAuthenticate=false,
            ConnectTimeout=timeout,MaxConnectionsPerServer=1,MaxResponseHeadersLength=16,
            PooledConnectionLifetime=TimeSpan.FromMinutes(2),AutomaticDecompression=DecompressionMethods.None,
            SslOptions=new(){EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
                CertificateRevocationCheckMode=System.Security.Cryptography.X509Certificates.X509RevocationMode.Online}
        };
    }

    internal static async Task<byte[]> ReadBounded(HttpResponseMessage response, CancellationToken token)
    {
        if (response.Headers.Location != null || response.Content.Headers.ContentEncoding.Count != 0 ||
            response.Content.Headers.ContentLength > ResponseLimit) throw new InvalidDataException();
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var bytes = new byte[ResponseLimit + 1];
        int length = 0, read;
        while ((read = await stream.ReadAsync(bytes.AsMemory(length), token)) != 0)
        {
            length += read;
            if (length > ResponseLimit) throw new InvalidDataException();
        }
        return bytes[..length];
    }
}
