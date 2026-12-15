using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ViperTray;

internal sealed record HidInterface(string Path, bool Wired)
{
    public bool IsInterfaceZero => !Path.Contains("&mi_", StringComparison.OrdinalIgnoreCase)
        || Path.Contains("&mi_00", StringComparison.OrdinalIgnoreCase);
}

internal sealed class WindowsHid : IDisposable
{
    private readonly SafeFileHandle handle;

    private WindowsHid(SafeFileHandle handle, int reportLength)
    {
        this.handle = handle;
        ReportLength = reportLength;
    }

    public int ReportLength { get; }

    public static IReadOnlyList<HidInterface> FindVipers()
    {
        const uint PresentDeviceInterfaces = 0x12;
        HidD_GetHidGuid(out Guid hidGuid);
        IntPtr deviceSet = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, PresentDeviceInterfaces);
        if (deviceSet == new IntPtr(-1))
            throw new System.ComponentModel.Win32Exception();

        var devices = new List<HidInterface>();
        try
        {
            for (uint index = 0; ; index++)
            {
                var info = new DeviceInterfaceData { Size = Marshal.SizeOf<DeviceInterfaceData>() };
                if (!SetupDiEnumDeviceInterfaces(deviceSet, IntPtr.Zero, ref hidGuid, index, ref info))
                {
                    const int NoMoreItems = 259;
                    int error = Marshal.GetLastPInvokeError();
                    if (error != NoMoreItems)
                        throw new System.ComponentModel.Win32Exception(error);
                    break;
                }

                string? path = ReadPath(deviceSet, ref info);
                if (path is null)
                    continue;
                if (path.Contains("vid_1532&pid_007a&", StringComparison.OrdinalIgnoreCase)
                    || path.Contains("vid_1532&pid_007a#", StringComparison.OrdinalIgnoreCase))
                    devices.Add(new HidInterface(path, Wired: true));
                else if (path.Contains("vid_1532&pid_007b&", StringComparison.OrdinalIgnoreCase)
                    || path.Contains("vid_1532&pid_007b#", StringComparison.OrdinalIgnoreCase))
                    devices.Add(new HidInterface(path, Wired: false));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceSet);
        }

        return devices.OrderByDescending(device => device.Wired)
            .ThenByDescending(device => device.IsInterfaceZero).ToArray();
    }

    private static string? ReadPath(IntPtr deviceSet, ref DeviceInterfaceData info)
    {
        SetupDiGetDeviceInterfaceDetail(deviceSet, ref info, IntPtr.Zero, 0, out uint size, IntPtr.Zero);
        if (size < 8)
            return null;

        IntPtr buffer = Marshal.AllocHGlobal(checked((int)size));
        try
        {
            // The Unicode structure's cbSize differs by ABI. DevicePath always starts after the DWORD.
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            bool found = SetupDiGetDeviceInterfaceDetail(deviceSet, ref info, buffer, size, out _, IntPtr.Zero);
            return found ? Marshal.PtrToStringUni(buffer + sizeof(int)) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static WindowsHid? Open(HidInterface device)
    {
        const uint ShareReadWrite = 3;
        const uint OpenExisting = 3;
        // A zero-access handle can issue feature reports without claiming the mouse input stream.
        SafeFileHandle handle = CreateFile(device.Path, 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        int length = ReadFeatureLength(handle);
        if (length >= RazerReport.Length)
            return new WindowsHid(handle, length);

        // Some firmware exposes the vendor report on interface zero without advertising its length.
        if (device.IsInterfaceZero)
            return new WindowsHid(handle, RazerReport.Length);

        handle.Dispose();
        return null;
    }

    private static int ReadFeatureLength(SafeFileHandle handle)
    {
        const int HidpSuccess = 0x00110000;
        if (!HidD_GetPreparsedData(handle, out IntPtr data))
            return 0;
        try
        {
            return HidP_GetCaps(data, out HidCaps caps) == HidpSuccess ? caps.FeatureReportByteLength : 0;
        }
        finally
        {
            HidD_FreePreparsedData(data);
        }
    }

    public bool Send(byte[] buffer) => HidD_SetFeature(handle, buffer, (uint)buffer.Length);
    public bool Receive(byte[] buffer) => HidD_GetFeature(handle, buffer, (uint)buffer.Length);
    public void Dispose() => handle.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterfaceData
    {
        public int Size;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    // HIDP_CAPS contains 32 USHORT values. Only the fifth is used here.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct HidCaps
    {
        [FieldOffset(8)] public ushort FeatureReportByteLength;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, [In] byte[] report, uint length);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, uint length);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid,
        uint index, ref DeviceInterfaceData data);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref DeviceInterfaceData data,
        IntPtr detail, uint size, out uint requiredSize, IntPtr device);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
}
