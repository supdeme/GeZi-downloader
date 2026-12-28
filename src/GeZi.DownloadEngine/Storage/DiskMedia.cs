// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GeZi.DownloadEngine.Storage;

/// <summary>物理磁盘介质类型。</summary>
public enum DiskMediaKind
{
    /// <summary>探测失败或无法判断。</summary>
    Unknown = 0,

    /// <summary>机械硬盘（寻道有代价）。</summary>
    Hdd = 1,

    /// <summary>固态硬盘（无寻道代价）。</summary>
    Ssd = 2,
}

/// <summary>探测目标磁盘是机械盘还是固态盘，用来给下载任务自动挑选落盘策略。</summary>
public static class DiskMedia
{
    /// <summary>诊断用：把盘型判定强制成指定值（命令行 --force-hdd / --force-ssd）。</summary>
    public static DiskMediaKind? Forced { get; set; }
    private const uint IoctlStorageQueryProperty = 0x2D1400;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    // STORAGE_PROPERTY_ID：0 = StorageDeviceProperty（厂商/总线类型），7 = 寻道惩罚。
    private const int StorageDeviceProperty = 0;
    private const int PropertyStandardQuery = 0;
    // STORAGE_BUS_TYPE：7 = BusTypeUsb。USB 硬盘盒/U 盘都在这一类。
    private const int BusTypeUsb = 7;

    /// <summary>从卷设备问出它落在哪块物理盘上（VOLUME_DISK_EXTENTS）。</summary>
    private const uint IoctlVolumeGetDiskExtents = 0x00560000;

    // 打开卷 / 物理盘只需读取属性权限，不要用 GENERIC_READ（会 err=5）。
    private const uint FileReadAttributes = 0x80;
    private const uint FileShareRead = 0x1;
    private const uint FileShareWrite = 0x2;
    private const uint OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId;
        public int QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceSeekPenaltyDescriptor
    {
        public uint Version;
        public uint Size;
        [MarshalAs(UnmanagedType.U1)] public bool IncursSeekPenalty;
    }

    /// <summary>STORAGE_DEVICE_DESCRIPTOR 的定长头部（后面的 VendorId/ProductId 字符串不取）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct StorageDeviceDescriptor
    {
        public uint Version;
        public uint Size;
        public byte DeviceType;
        public byte DeviceTypeModifier;
        [MarshalAs(UnmanagedType.U1)] public bool RemovableMedia;
        [MarshalAs(UnmanagedType.U1)] public bool CommandQueueing;
        public uint VendorIdOffset;
        public uint ProductIdOffset;
        public uint ProductRevisionOffset;
        public uint SerialNumberOffset;
        public int BusType;
        public uint RawPropertiesLength;
    }

    /// <summary>StorageDeviceDescriptor.BusType 的字节偏移（4+4+1+1+1+1+4+4+4+4）。</summary>
    private const int BusTypeOffset = 28;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice, uint dwIoControlCode,
        ref StoragePropertyQuery lpInBuffer, int nInBufferSize,
        ref DeviceSeekPenaltyDescriptor lpOutBuffer, int nOutBufferSize,
        out int lpBytesReturned, IntPtr lpOverlapped);

    /// <summary>无输入缓冲区的重载，用于 IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS 这类查询。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControlRaw(
        SafeFileHandle hDevice, uint dwIoControlCode,
        IntPtr lpInBuffer, int nInBufferSize,
        IntPtr lpOutBuffer, int nOutBufferSize,
        out int lpBytesReturned, IntPtr lpOverlapped);

    /// <summary>按盘符缓存，避免每次下载都查一遍设备。</summary>
    private static readonly ConcurrentDictionary<char, DiskMediaKind> Cache =
        new ConcurrentDictionary<char, DiskMediaKind>();

    /// <summary>每个盘符的探测结论是否已经打过日志（避免每个任务刷一遍）。</summary>
    private static readonly ConcurrentDictionary<char, bool> LoggedDrives =
        new ConcurrentDictionary<char, bool>();

    /// <summary>按盘符缓存「是不是 USB 总线」，只缓存 true（确定走 USB 才记）。</summary>
    private static readonly ConcurrentDictionary<char, bool> UsbCache =
        new ConcurrentDictionary<char, bool>();

    /// <summary>探测指定文件路径所在的磁盘介质。</summary>
    public static DiskMediaKind DetectForPath(string path)
    {
        if (Forced.HasValue) return Forced.Value;
        return DetectAutoForPath(path);
    }

    /// <summary>忽略手动覆盖，只按硬件探测（弹窗里「软件自动检测：…」用）。</summary>
    public static DiskMediaKind DetectAutoForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return DiskMediaKind.Unknown;

        char drive;
        try
        {
            string root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':')
                return DiskMediaKind.Unknown;   // UNC \\server\share 之类，判断不了
            drive = char.ToUpperInvariant(root[0]);
            if (drive < 'A' || drive > 'Z') return DiskMediaKind.Unknown;
        }
        catch (ArgumentException)
        {
            return DiskMediaKind.Unknown;
        }

        return DetectCached(drive);
    }

    /// <summary>探测指定盘符。</summary>
    public static DiskMediaKind DetectForDrive(char drive)
    {
        if (Forced.HasValue) return Forced.Value;
        char d = char.ToUpperInvariant(drive);
        if (d < 'A' || d > 'Z') return DiskMediaKind.Unknown;
        return DetectCached(d);
    }

    /// <summary>只缓存**确定的**结论。</summary>
    private static DiskMediaKind DetectCached(char drive)
    {
        DiskMediaKind cached;
        if (Cache.TryGetValue(drive, out cached)) return cached;

        DiskMediaKind kind = ProbeDrive(drive);
        if (kind != DiskMediaKind.Unknown)
            Cache[drive] = kind;
        return kind;
    }

    /// <summary>这块盘该不该按机械盘对待。</summary>
    public static bool TreatsAsHdd(string path)
    {
        return DetectForPath(path) != DiskMediaKind.Ssd;
    }

    /// <summary>这块盘是不是挂在 USB 上（USB 移动硬盘盒、U 盘、读卡器）。</summary>
    public static bool IsUsbAttached(string path)
    {
        char drive = DriveOf(path);
        if (drive == '\0') return false;

        bool cached;
        if (UsbCache.TryGetValue(drive, out cached)) return cached;

        bool usb = ProbeUsbBus(drive);
        if (usb) UsbCache[drive] = true;   // 只缓存确定结论，与 DetectCached 同一策略
        return usb;
    }

    /// <summary>自动模式下该给这块盘选哪种落盘。</summary>
    /// <summary>这个任务实际该用的落盘方式。</summary>
    /// <remarks>
    /// 2026-11-22：**顺序写已下架**（用户拍板）。原因：分片落盘在机械盘上是上百个文件
    /// 的随机写（100 IOPS × 64KB ≈ 6 MB/s），而旧的内存窗口内核又会卡队头 ——
    /// 两边都不如共写 + 写合并批。所以产品里恒走共写。
    /// <para>
    /// 顺序写的实现全部保留（<see cref="SequentialFileStorage"/>、<c>FragmentMergeStorage</c>、
    /// 窗口公式、配置开关），以后要重新启用，只要把这个方法改回
    /// <c>return AutoModeForPath(path);</c>，再把设置页那两个单选加回来。
    /// </para>
    /// </remarks>
    public static StorageMode StorageModeForPath(string path)
    {
        return StorageMode.Shared;
    }

    /// <summary>按介质推荐落盘方式（2026-11-22 起产品不再调用，仅供以后重新启用顺序写时使用）。</summary>
    public static StorageMode AutoModeForPath(string path)
    {
        if (TreatsAsHdd(path)) return StorageMode.Sequential;
        if (IsUsbAttached(path)) return StorageMode.Sequential;
        return StorageMode.Shared;
    }

    /// <summary>给出该路径推荐的落盘策略（自动模式的唯一入口，2026-11-22 起不再恒返回共写）。</summary>
    public static StorageMode RecommendedModeForPath(string path)
    {
        return AutoModeForPath(path);
    }


    /// <summary>从任意路径里取出盘符（大写）；UNC、相对路径、无盘符一律返回 '\0'。</summary>
    private static char DriveOf(string path)
    {
        if (string.IsNullOrEmpty(path)) return '\0';

        try
        {
            string root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return '\0';
            char drive = char.ToUpperInvariant(root[0]);
            if (drive < 'A' || drive > 'Z') return '\0';
            return drive;
        }
        catch (ArgumentException)
        {
            return '\0';
        }
    }

    /// <summary>顺着卷找到物理盘，问它的总线类型是不是 USB。</summary>
    private static bool ProbeUsbBus(char drive)
    {
        string volumePath = "\\\\.\\" + drive + ":";
        SafeFileHandle volume = CreateFileW(
            volumePath, FileReadAttributes, FileShareRead | FileShareWrite,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

        if (volume.IsInvalid)
        {
            volume.Dispose();
            return false;
        }

        try
        {
            int diskNumber = QueryPhysicalDiskNumber(volume);
            if (diskNumber < 0) return false;
            return QueryBusType("\\\\.\\PhysicalDrive" + diskNumber) == BusTypeUsb;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            volume.Dispose();
        }
    }

    /// <summary>问设备的 STORAGE_BUS_TYPE；问不出来返回 -1。</summary>
    private static int QueryBusType(string devicePath)
    {
        SafeFileHandle handle = CreateFileW(
            devicePath, FileReadAttributes, FileShareRead | FileShareWrite,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

        if (handle.IsInvalid)
        {
            handle.Dispose();
            return -1;
        }

        int bufferSize = Marshal.SizeOf(typeof(StorageDeviceDescriptor)) + 512;
        IntPtr inBuffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(StoragePropertyQuery)));
        IntPtr outBuffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            var query = new StoragePropertyQuery
            {
                PropertyId = StorageDeviceProperty,
                QueryType = PropertyStandardQuery,
            };
            Marshal.StructureToPtr(query, inBuffer, false);

            int returned;
            bool ok = DeviceIoControlRaw(
                handle, IoctlStorageQueryProperty,
                inBuffer, Marshal.SizeOf(typeof(StoragePropertyQuery)),
                outBuffer, bufferSize,
                out returned, IntPtr.Zero);

            // 至少要拿到 BusType 那 4 个字节之前的内容，否则偏移不可信
            if (!ok || returned < BusTypeOffset + 4) return -1;
            return Marshal.ReadInt32(outBuffer, BusTypeOffset);
        }
        catch (Exception)
        {
            return -1;
        }
        finally
        {
            Marshal.FreeHGlobal(inBuffer);
            Marshal.FreeHGlobal(outBuffer);
            handle.Dispose();
        }
    }

    /// <summary>把介质类型翻译成给用户看的说明。</summary>
    public static string Describe(DiskMediaKind kind)
    {
        switch (kind)
        {
            case DiskMediaKind.Ssd: return "固态盘（无寻道代价）";
            case DiskMediaKind.Hdd: return "机械盘（有寻道代价）";
            default: return "未知介质（按机械盘处理，最保守）";
        }
    }

    /// <summary>取路径所在盘符，并判断这个盘是不是第一次被探测（调用方据此决定要不要打日志， 避免同一块盘上每个任务都刷一条同样的提示）。</summary>
    public static bool TryConsumeFirstProbeForPath(string path, out char drive)
    {
        drive = '\0';
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            string root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return false;
            drive = char.ToUpperInvariant(root[0]);
        }
        catch (ArgumentException)
        {
            return false;
        }
        return LoggedDrives.TryAdd(drive, true);
    }

    private static DiskMediaKind ProbeDrive(char drive)
    {
        // 卷设备名：\\.\C:
        string volumePath = "\\\\.\\" + drive + ":";

        // ① 直接问卷：NVMe / SATA 的常见情况，这一步就够。
        DiskMediaKind kind = QuerySeekPenalty(volumePath);
        if (kind != DiskMediaKind.Unknown) return kind;

        // 🚨 2026-11-21 补：这段原来是空的 —— 注释写着「卷查不到就试物理盘」，
        int diskNumber = -1;
        SafeFileHandle volume = CreateFileW(
            volumePath, FileReadAttributes, FileShareRead | FileShareWrite,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (!volume.IsInvalid)
        {
            try
            {
                diskNumber = QueryPhysicalDiskNumber(volume);
                if (diskNumber >= 0)
                {
                    DiskMediaKind viaPhysical = QuerySeekPenalty("\\\\.\\PhysicalDrive" + diskNumber);
                    if (viaPhysical != DiskMediaKind.Unknown) return viaPhysical;
                }
            }
            finally
            {
                volume.Dispose();
            }
        }

        // ③ 2026-12-26（用户反馈「明明是固态却检测为机械」）：
        // seek penalty 在 USB 硬盘盒 / 部分 NVMe 驱动 / RAID 虚拟盘上会返回 true 或失败，
        // 再用 WMI MSFT_PhysicalDisk.MediaType（3=HDD, 4=SSD, 5=SCM）兜底 —— 这是 Windows 自己认的盘型。
        if (diskNumber >= 0)
        {
            DiskMediaKind viaWmi = QueryWmiMediaType(diskNumber);
            if (viaWmi != DiskMediaKind.Unknown) return viaWmi;
        }

        // ④ 两条路都不通 → 交给调用方按机械盘保守处理（见 TreatsAsHdd）。
        return DiskMediaKind.Unknown;
    }

    /// <summary>WMI MSFT_PhysicalDisk.MediaType：3=HDD，4=SSD，5=SCM（存储级内存）。</summary>
    private static DiskMediaKind QueryWmiMediaType(int diskNumber)
    {
        try
        {
            var searcher = new System.Management.ManagementObjectSearcher(
                "root\\Microsoft\\Windows\\Storage",
                "SELECT MediaType FROM MSFT_PhysicalDisk WHERE DeviceId = '" + diskNumber + "'");
            foreach (System.Management.ManagementObject obj in searcher.Get())
            {
                object v = obj["MediaType"];
                if (v == null) continue;
                int mt = Convert.ToInt32(v);
                if (mt == 4 || mt == 5) return DiskMediaKind.Ssd;
                if (mt == 3) return DiskMediaKind.Hdd;
            }
        }
        catch
        {
            // WMI 不可用（精简系统/权限不足）→ 交给调用方保守处理
        }
        return DiskMediaKind.Unknown;
    }

    /// <summary>问出这个卷落在第几号物理盘。</summary>
    private static int QueryPhysicalDiskNumber(SafeFileHandle volume)
    {
        const int bufferSize = 1024;   // 够放 60+ 个 extent
        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            int returned;
            bool ok = DeviceIoControlRaw(
                volume, IoctlVolumeGetDiskExtents,
                IntPtr.Zero, 0,
                buffer, bufferSize,
                out returned, IntPtr.Zero);

            // VOLUME_DISK_EXTENTS 布局：NumberOfDiskExtents(DWORD) + DISK_EXTENT[]，
            // 每个 DISK_EXTENT = DiskNumber(DWORD) + StartingOffset(QWORD) + ExtentLength(QWORD)。
            if (!ok || returned < 24) return -1;
            int count = Marshal.ReadInt32(buffer, 0);
            if (count < 1) return -1;

            return Marshal.ReadInt32(buffer, 4);
        }
        catch (Exception)
        {
            return -1;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static DiskMediaKind QuerySeekPenalty(string devicePath)
    {
        SafeFileHandle handle = CreateFileW(
            devicePath, FileReadAttributes, FileShareRead | FileShareWrite,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

        if (handle.IsInvalid)
        {
            handle.Dispose();
            return DiskMediaKind.Unknown;
        }

        try
        {
            var query = new StoragePropertyQuery
            {
                PropertyId = StorageDeviceSeekPenaltyProperty,
                QueryType = PropertyStandardQuery,
            };

            var result = new DeviceSeekPenaltyDescriptor();
            bool ok = DeviceIoControl(
                handle, IoctlStorageQueryProperty,
                ref query, Marshal.SizeOf(typeof(StoragePropertyQuery)),
                ref result, Marshal.SizeOf(typeof(DeviceSeekPenaltyDescriptor)),
                out _, IntPtr.Zero);

            if (!ok) return DiskMediaKind.Unknown;

            // IncursSeekPenalty = true 表示「访问不同位置有额外代价」= 机械盘。
            // 固态盘（含 NVMe、部分 RAID 虚拟盘）返回 false。
            return result.IncursSeekPenalty ? DiskMediaKind.Hdd : DiskMediaKind.Ssd;
        }
        catch (Exception)
        {
            return DiskMediaKind.Unknown;
        }
        finally
        {
            handle.Dispose();
        }
    }
}
