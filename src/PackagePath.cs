using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

// A Store app moved to another volume can have a LocalCache junction. Never
// follow arbitrary reparse points. Validate the NT substitute name, not the label.
internal static class PackagePath
{
    const string Package = @"Packages\OpenAI.Codex_2p2nqsd0c76g0";
    const uint MountPoint = 0xA0000003;
    const uint ReadReparsePoint = 0x900A8;
    const uint OpenDirectoryLink = 0x02000000 | 0x00200000;

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr input,
        int inputLength, [Out] byte[] output, int outputLength, out int returned, IntPtr overlapped);

    static InvalidOperationException Unsupported()
    {
        return new InvalidOperationException(Lang.Pick("无法验证商店版应用目录的链接目标，已停止。",
            "The Store app folder link could not be verified."));
    }

    internal static string Decode(byte[] data, int length, string sid)
    {
        if (length < 16 || length > data.Length || BitConverter.ToUInt32(data,0)!=MountPoint ||
            BitConverter.ToUInt16(data,4)+8!=length || String.IsNullOrEmpty(sid)) throw Unsupported();
        int pos=16+BitConverter.ToUInt16(data,8);
        int count=BitConverter.ToUInt16(data,10);
        if (pos+count>length || pos%2!=0 || count%2!=0 || count<14) throw Unsupported();
        string name=Encoding.Unicode.GetString(data,pos,count);
        char drive=Char.ToUpperInvariant(name[4]);
        if (drive<'A' || drive>'Z') throw Unsupported();
        string target=drive+@":\WpSystem\"+sid+@"\AppData\Local\"+Package+@"\LocalCache";
        if (!String.Equals(name,@"\??\"+target,StringComparison.OrdinalIgnoreCase)) throw Unsupported();
        return target;
    }

    internal static string Preferences(string local)
    {
        string package=Path.Combine(local,Package);
        Configuration.CheckPath(package,true);
        string cache=Path.Combine(package,"LocalCache");
        bool link;
        try { link=(File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0; }
        catch (FileNotFoundException) { link=false; }
        catch (DirectoryNotFoundException) { link=false; }
        if (link) {
            using (var h=CreateFile(cache,0,7,IntPtr.Zero,3,OpenDirectoryLink,IntPtr.Zero))
            using (var user=WindowsIdentity.GetCurrent()) {
                int n;
                byte[] data=new byte[16384];
                if (h.IsInvalid || !DeviceIoControl(h,ReadReparsePoint,IntPtr.Zero,0,data,data.Length,out n,IntPtr.Zero))
                    throw Unsupported();
                cache=Decode(data,n,user.User.Value);
                if (new DriveInfo(Path.GetPathRoot(cache)).DriveType!=DriveType.Fixed) throw Unsupported();
            }
        }
        string profile=Path.Combine(cache,@"Roaming\Codex\web\Codex\Default\Preferences");
        Configuration.CheckPath(profile);
        return profile;
    }
}
