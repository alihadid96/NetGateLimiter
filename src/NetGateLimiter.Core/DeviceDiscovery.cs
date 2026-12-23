using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace NetGateLimiter.Core;

public sealed record DiscoveredDevice(string Ip, string Mac);

/// <summary>
/// Lists devices currently visible on the LAN by reading the system ARP cache
/// ("arp -a"). This lets the UI show a client (with its MAC) before it has sent
/// any forwarded traffic. It is read-only and touches nothing on the devices.
/// </summary>
public static class DeviceDiscovery
{
    private static readonly Regex Row = new(
        @"(?<ip>\d{1,3}(?:\.\d{1,3}){3})\s+(?<mac>[0-9a-fA-F]{2}(?:[-:][0-9a-fA-F]{2}){5})",
        RegexOptions.Compiled);

    public static List<DiscoveredDevice> Scan(string lanCidr)
    {
        var result = new List<DiscoveredDevice>();
        (uint net, uint mask) = ParseCidr(lanCidr);

        try
        {
            var psi = new ProcessStartInfo("arp", "-a")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return result;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);

            foreach (Match m in Row.Matches(output))
            {
                string ip = m.Groups["ip"].Value;
                if (!IPAddress.TryParse(ip, out var addr)) continue;
                if (addr.AddressFamily != AddressFamily.InterNetwork) continue;
                uint v = ToHostUint(addr);
                if ((v & mask) != net) continue;            // outside the LAN scope
                if ((v & ~mask) == 0 || (v & ~mask) == ~mask) continue; // network / broadcast
                result.Add(new DiscoveredDevice(ip, m.Groups["mac"].Value.ToUpperInvariant()));
            }
        }
        catch
        {
            // Discovery is best-effort; shaping still works on live traffic.
        }

        return result;
    }

    private static uint ToHostUint(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    private static (uint, uint) ParseCidr(string cidr)
    {
        string[] parts = cidr.Split('/');
        uint ip = ToHostUint(IPAddress.Parse(parts[0]));
        int bits = parts.Length > 1 ? int.Parse(parts[1]) : 24;
        uint mask = bits == 0 ? 0 : 0xFFFFFFFF << (32 - bits);
        return (ip & mask, mask);
    }
}
