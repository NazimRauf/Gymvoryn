using System.Net;

namespace Gymvoryn.Devices.Core;

public static class DeviceNetwork
{
    public static bool IsPrivateHost(IPAddress address) => address.GetAddressBytes() is
        [10, _, _, > 0 and < 255] or [172, >= 16 and <= 31, _, > 0 and < 255] or [192, 168, _, > 0 and < 255];
}
