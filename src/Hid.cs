using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace KeychronDpi
{
    /// <summary>One HID top-level collection exposed by Windows.</summary>
    internal sealed class HidInterface
    {
        public string Path;
        public ushort VendorId;
        public ushort ProductId;
        public ushort Version;
        public string Product;
        public ushort UsagePage;
        public ushort Usage;
        public int InLen;
        public int OutLen;
        public int FeatureLen;

        public override string ToString()
        {
            return string.Format("{0} ({1:x4}:{2:x4}) page {3:x4} usage {4:x2} in {5} out {6} feat {7}",
                Product, VendorId, ProductId, UsagePage, Usage, InLen, OutLen, FeatureLen);
        }
    }

    internal static class HidNative
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int ERROR_IO_PENDING = 997;
        public const int DIGCF_PRESENT = 0x02;
        public const int DIGCF_DEVICEINTERFACE = 0x10;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public int Offset;
            public int OffsetHigh;
            public IntPtr hEvent;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(IntPtr handle, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(IntPtr handle, out IntPtr data);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS caps);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetProductString(IntPtr handle, StringBuilder buffer, int bufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetFeature(IntPtr handle, byte[] buffer, int bufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetFeature(IntPtr handle, byte[] buffer, int bufferLength);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData,
            ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
            int deviceInterfaceDetailDataSize, ref int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr file, IntPtr buffer, int bytesToRead, out uint bytesRead,
            ref OVERLAPPED overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr file, IntPtr buffer, int bytesToWrite, out uint bytesWritten,
            ref OVERLAPPED overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr attributes, bool manualReset, bool initialState, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr handle, int milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr file, ref OVERLAPPED overlapped,
            out uint bytesTransferred, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIo(IntPtr file);
    }

    internal static class HidEnum
    {
        public static List<HidInterface> Find(ushort vendorId)
        {
            List<HidInterface> found = new List<HidInterface>();
            Guid hidGuid;
            HidNative.HidD_GetHidGuid(out hidGuid);

            IntPtr set = HidNative.SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero,
                HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1))
                return found;

            try
            {
                for (int index = 0; ; index++)
                {
                    HidNative.SP_DEVICE_INTERFACE_DATA did = new HidNative.SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = Marshal.SizeOf(typeof(HidNative.SP_DEVICE_INTERFACE_DATA));
                    if (!HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref did))
                        break;

                    int required = 0;
                    HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, ref required, IntPtr.Zero);
                    if (required <= 0)
                        continue;

                    IntPtr detail = Marshal.AllocHGlobal(required);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, detail, required, ref required, IntPtr.Zero))
                            continue;

                        string path = Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path))
                            continue;

                        HidInterface info = Probe(path, vendorId);
                        if (info != null)
                            found.Add(info);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                HidNative.SetupDiDestroyDeviceInfoList(set);
            }

            return found;
        }

        private static HidInterface Probe(string path, ushort vendorId)
        {
            IntPtr handle = HidNative.CreateFile(path,
                HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
                HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1))
                return null;

            try
            {
                HidNative.HIDD_ATTRIBUTES attributes = new HidNative.HIDD_ATTRIBUTES();
                attributes.Size = Marshal.SizeOf(typeof(HidNative.HIDD_ATTRIBUTES));
                if (!HidNative.HidD_GetAttributes(handle, ref attributes))
                    return null;
                if (attributes.VendorID != vendorId)
                    return null;

                HidNative.HIDP_CAPS caps = new HidNative.HIDP_CAPS();
                caps.Reserved = new ushort[17];
                if (!GetCaps(handle, ref caps))
                    return null;

                HidInterface info = new HidInterface();
                info.Path = path;
                info.VendorId = attributes.VendorID;
                info.ProductId = attributes.ProductID;
                info.Version = attributes.VersionNumber;
                info.Product = GetProduct(handle);
                info.UsagePage = caps.UsagePage;
                info.Usage = caps.Usage;
                info.InLen = caps.InputReportByteLength;
                info.OutLen = caps.OutputReportByteLength;
                info.FeatureLen = caps.FeatureReportByteLength;
                return info;
            }
            finally
            {
                HidNative.CloseHandle(handle);
            }
        }

        private static bool GetCaps(IntPtr handle, ref HidNative.HIDP_CAPS caps)
        {
            IntPtr preparsed = IntPtr.Zero;
            if (!HidNative.HidD_GetPreparsedData(handle, out preparsed))
                return false;
            try
            {
                return HidNative.HidP_GetCaps(preparsed, ref caps) == HidNative.HIDP_STATUS_SUCCESS;
            }
            finally
            {
                HidNative.HidD_FreePreparsedData(preparsed);
            }
        }

        private static string GetProduct(IntPtr handle)
        {
            StringBuilder buffer = new StringBuilder(256);
            if (!HidNative.HidD_GetProductString(handle, buffer, 256))
                return "";
            return buffer.ToString().Trim();
        }
    }

    /// <summary>An open HID handle with overlapped reads/writes and feature-report helpers.</summary>
    internal sealed class HidConnection : IDisposable
    {
        private IntPtr _handle = IntPtr.Zero;
        private readonly int _inLen;
        private readonly int _outLen;

        public HidConnection(string path, int inLen, int outLen)
        {
            _handle = HidNative.CreateFile(path,
                HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
                HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                IntPtr.Zero, HidNative.OPEN_EXISTING, HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_handle == new IntPtr(-1))
                throw new InvalidOperationException("Could not open the mouse (" + Marshal.GetLastWin32Error() + ").");
            _inLen = Math.Max(inLen, 1);
            _outLen = Math.Max(outLen, 1);
        }

        public bool IsOpen { get { return _handle != IntPtr.Zero; } }
        public int InputLength { get { return _inLen; } }
        public int OutputLength { get { return _outLen; } }

        public bool Write(byte[] buffer)
        {
            if (_handle == IntPtr.Zero) return false;
            GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            IntPtr ev = HidNative.CreateEvent(IntPtr.Zero, true, false, null);
            HidNative.OVERLAPPED ov = new HidNative.OVERLAPPED();
            ov.hEvent = ev;
            try
            {
                uint written;
                if (HidNative.WriteFile(_handle, pin.AddrOfPinnedObject(), buffer.Length, out written, ref ov))
                    return true;

                int error = Marshal.GetLastWin32Error();
                if (error != HidNative.ERROR_IO_PENDING)
                    return false;

                if (HidNative.WaitForSingleObject(ev, 1000) != 0)
                {
                    HidNative.CancelIo(_handle);
                    return false;
                }
                return HidNative.GetOverlappedResult(_handle, ref ov, out written, false);
            }
            finally
            {
                HidNative.CloseHandle(ev);
                pin.Free();
            }
        }

        /// <summary>Reads one input report. Returns false on timeout or device error.</summary>
        public bool Read(int timeoutMs, out byte[] data)
        {
            data = new byte[_inLen];
            if (_handle == IntPtr.Zero) return false;

            GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            IntPtr ev = HidNative.CreateEvent(IntPtr.Zero, true, false, null);
            HidNative.OVERLAPPED ov = new HidNative.OVERLAPPED();
            ov.hEvent = ev;
            try
            {
                uint read;
                if (!HidNative.ReadFile(_handle, pin.AddrOfPinnedObject(), _inLen, out read, ref ov))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != HidNative.ERROR_IO_PENDING)
                        return false;
                    if (HidNative.WaitForSingleObject(ev, timeoutMs) != 0)
                    {
                        HidNative.CancelIo(_handle);
                        return false;
                    }
                    if (!HidNative.GetOverlappedResult(_handle, ref ov, out read, false))
                        return false;
                }
                if (read > 0 && read < data.Length)
                    Array.Resize(ref data, (int)read);
                return read > 0;
            }
            finally
            {
                HidNative.CloseHandle(ev);
                pin.Free();
            }
        }

        public bool SetFeature(byte[] buffer)
        {
            return _handle != IntPtr.Zero && HidNative.HidD_SetFeature(_handle, buffer, buffer.Length);
        }

        public bool GetFeature(byte[] buffer)
        {
            return _handle != IntPtr.Zero && HidNative.HidD_GetFeature(_handle, buffer, buffer.Length);
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                HidNative.CloseHandle(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}
