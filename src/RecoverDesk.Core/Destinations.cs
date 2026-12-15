using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RecoverDesk.Core;

internal static class Destinations
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle handle,uint code,IntPtr input,int size,
        [Out] byte[] result,int length,out int written,IntPtr overlapped);

    // IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS. Refuse ambiguous (including multi-extent) volumes.
    internal static int? Disk(string path)
    {
        if(!LocalPaths.IsLocal(path) || !Environment.Is64BitProcess) return null;
        using var volume=CreateFile(@"\\.\"+path[..2],0,7,IntPtr.Zero,3,0,IntPtr.Zero);
        byte[] bytes=new byte[32];
        if(volume.IsInvalid || !DeviceIoControl(volume,0x560000,IntPtr.Zero,0,bytes,bytes.Length,out int n,IntPtr.Zero)
            || n<32 || BitConverter.ToUInt32(bytes)!=1) return null;
        int disk=BitConverter.ToInt32(bytes,8);
        return disk<0?null:disk;
    }
    internal static void Validate(string directory,IEnumerable<Evidence> files)
    {
        Investigation.RequireWritable();
        if(!LocalPaths.IsLocal(directory) || !Directory.Exists(directory) || !SearchAccess.Safe(directory)
            || LocalPaths.Within(directory,LocalPaths.StateDirectory) || LocalPaths.Normalize(directory)!=Path.TrimEndingDirectorySeparator(directory))
            throw new IOException("Destination non sûre / unsafe destination");
        if (files.Any(item => item.CanCopy && !item.CanExport))
            throw new IOException("Analyse seule / image export disabled in public builds");
        foreach(var item in files.Where(f=>f.Hash!=null).DistinctBy(f=>Path.GetPathRoot(f.Path)))
            if(Disk(item.Path) is not int a || Disk(directory) is not int b || a==b)
                throw new IOException("Autre disque physique requis / separate physical disk required");
    }
}
