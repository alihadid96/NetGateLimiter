using System.Runtime.InteropServices;

namespace NetGateLimiter.Core;

/// <summary>
/// Minimal P/Invoke bindings for WinDivert 2.2 (https://reqrypt.org/windivert.html).
///
/// We open the driver on the NETWORK_FORWARD layer. That layer ONLY delivers
/// packets that this machine is ROUTING between interfaces (i.e. packets for
/// which this PC is the gateway). It never sees another host's local traffic,
/// which is exactly why this approach is a legitimate gateway shaper and not an
/// interception tool: if the clients are not routing through this PC, there is
/// nothing to shape.
///
/// windivert.dll / WinDivert64.sys / WinDivert.lib must sit next to the exe.
/// </summary>
internal static class WinDivert
{
    private const string Dll = "windivert.dll";

    // Layers
    public const short WINDIVERT_LAYER_NETWORK = 0;
    public const short WINDIVERT_LAYER_NETWORK_FORWARD = 1;

    // Open flags
    [Flags]
    public enum Flag : ulong
    {
        None = 0,
        Sniff = 0x0001,   // copy, do not drop (we do NOT use this: we want to shape)
        Drop = 0x0002,
        RecvOnly = 0x0004,
        SendOnly = 0x0008,
        NoInstall = 0x0010,
        Fragments = 0x0020,
    }

    /// <summary>
    /// WINDIVERT_ADDRESS, 64 bytes on WinDivert 2.2. We only need the flag
    /// bitfield and the Network sub-structure (IfIdx / SubIfIdx), but we must
    /// keep the exact size/offsets so the struct round-trips through the driver.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    public struct Address
    {
        [FieldOffset(0)] public long Timestamp;

        // Packed 32-bit field:
        //   bits  0-7  Layer
        //   bits  8-15 Event
        //   bit   16   Sniffed
        //   bit   17   Outbound
        //   bit   18   Loopback
        //   bit   19   Impostor
        //   bit   20   IPv6
        //   bit   21   IPChecksum
        //   bit   22   TCPChecksum
        //   bit   23   UDPChecksum
        //   bits 24-31 Reserved1
        [FieldOffset(8)] public uint Flags;

        [FieldOffset(12)] public uint Reserved2;

        // Union starts at offset 16 (40 bytes). For the FORWARD/NETWORK layer the
        // union holds WINDIVERT_DATA_NETWORK { UINT32 IfIdx; UINT32 SubIfIdx; }.
        [FieldOffset(16)] public uint IfIdx;
        [FieldOffset(20)] public uint SubIfIdx;

        public bool Outbound
        {
            get => (Flags & (1u << 17)) != 0;
            set
            {
                if (value) Flags |= 1u << 17;
                else Flags &= ~(1u << 17);
            }
        }

        public bool IPv6 => (Flags & (1u << 20)) != 0;
    }

    [DllImport(Dll, SetLastError = true, CharSet = CharSet.Ansi)]
    public static extern IntPtr WinDivertOpen(string filter, short layer, short priority, ulong flags);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WinDivertRecv(
        IntPtr handle, byte[] pPacket, uint packetLen, out uint recvLen, ref Address addr);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WinDivertSend(
        IntPtr handle, byte[] pPacket, uint packetLen, out uint sendLen, ref Address addr);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WinDivertClose(IntPtr handle);

    public static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);
}
