using System.Net;

namespace NetGateLimiter.Core;

/// <summary>
/// Just enough IPv4 header parsing to read source/destination addresses and
/// total length from a raw packet buffer. We never modify payloads.
/// </summary>
internal static class IpPacket
{
    public const byte Version4 = 4;

    public static bool TryParseV4(byte[] buf, int len, out IPAddress src, out IPAddress dst, out int totalLen)
    {
        src = IPAddress.None;
        dst = IPAddress.None;
        totalLen = 0;

        if (len < 20) return false;
        int version = buf[0] >> 4;
        if (version != Version4) return false;

        // Total length is a big-endian 16-bit field at offset 2.
        totalLen = (buf[2] << 8) | buf[3];
        if (totalLen < 20 || totalLen > len) totalLen = len;

        src = new IPAddress(new[] { buf[12], buf[13], buf[14], buf[15] });
        dst = new IPAddress(new[] { buf[16], buf[17], buf[18], buf[19] });
        return true;
    }
}
