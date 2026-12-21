#if WINDOWS && PROXY_FORWARD
using System.Runtime.InteropServices;
using System.Text;

namespace MelonLoader.Bootstrap.Proxy;

/// <summary>
/// Wine doesn't support the GLOBALROOT pathing we use for linking, so this rewrites it during runtime instead of having to hardcode C:\Windows
/// </summary>
internal static unsafe partial class WineForwardFixup
{
    private const string GlobalRootPrefix = @"\\?\GLOBALROOT\SystemRoot\System32\";
    private const uint PageReadWrite = 0x04;

    public static int ForwardersRewritten { get; private set; }
    public static int ImportsRebound { get; private set; }
    public static bool Ran { get; private set; }

    public static void Run(nint ourHandle)
    {
        var ntdll = GetModuleHandleW("ntdll.dll");
        if (ntdll == 0 || WindowsNative.GetProcAddress(ntdll, "wine_get_version") == 0)
            return;

        Ran = true;

        var sysDir = stackalloc char[260];
        var sysLen = GetSystemDirectoryW(sysDir, 260);
        if (sysLen == 0 || sysLen >= 260)
            return;

        // The new prefix is written over the old one in place, so it has to fit (Wine's is C:\windows\system32\).
        var newPrefix = Encoding.ASCII.GetBytes(new string(sysDir, 0, (int)sysLen) + "\\");
        var oldPrefix = Encoding.ASCII.GetBytes(GlobalRootPrefix);
        if (newPrefix.Length > oldPrefix.Length)
            return;

        var forwarded = RewriteForwarders((byte*)ourHandle, oldPrefix, newPrefix);
        if (forwarded.Count == 0)
            return;

        RebindImporters(ourHandle, forwarded);
    }

    // Returns the export-address-table indices of the forwarders that were rewritten.
    private static HashSet<uint> RewriteForwarders(byte* image, byte[] oldPrefix, byte[] newPrefix)
    {
        var result = new HashSet<uint>();
        if (!TryGetDirectory(image, 0, out var expRva, out var expSize))
            return result;

        var exports = image + expRva;
        var count = *(uint*)(exports + 20);
        var functions = (uint*)(image + *(uint*)(exports + 28));

        if (!VirtualProtect(exports, expSize, PageReadWrite, out var oldProtect))
            return result;

        for (uint i = 0; i < count; i++)
        {
            var rva = functions[i];
            if (rva < expRva || rva >= expRva + expSize)
                continue; // not a forwarder

            var str = image + rva;
            if (!StartsWith(str, oldPrefix))
                continue;

            var rest = str + oldPrefix.Length;
            var restLen = 0;
            while (rest[restLen] != 0)
                restLen++;

            // Shift the "<dll>.<export>" tail left over the shorter prefix, then the prefix itself.
            Buffer.MemoryCopy(rest, str + newPrefix.Length, restLen + 1, restLen + 1);
            fixed (byte* p = newPrefix)
                Buffer.MemoryCopy(p, str, newPrefix.Length, newPrefix.Length);

            result.Add(i);
        }

        VirtualProtect(exports, expSize, oldProtect, out _);
        ForwardersRewritten = result.Count;
        return result;
    }

    private static void RebindImporters(nint ourHandle, HashSet<uint> forwarded)
    {
        var image = (byte*)ourHandle;
        TryGetDirectory(image, 0, out var expRva, out _);
        var exports = image + expRva;
        var ordinalBase = *(uint*)(exports + 16);
        var nameCount = *(uint*)(exports + 24);
        var names = (uint*)(image + *(uint*)(exports + 32));
        var nameOrdinals = (ushort*)(image + *(uint*)(exports + 36));

        var forwardedNames = new HashSet<string>(StringComparer.Ordinal);
        for (uint i = 0; i < nameCount; i++)
        {
            if (forwarded.Contains(nameOrdinals[i]))
                forwardedNames.Add(Marshal.PtrToStringAnsi((nint)(image + names[i]))!);
        }

        var pathBuf = stackalloc char[1024];
        var pathLen = GetModuleFileNameW(ourHandle, pathBuf, 1024);
        if (pathLen == 0)
            return;
        var ourName = Path.GetFileNameWithoutExtension(new string(pathBuf, 0, (int)pathLen));

        nint[] modules = new nint[1024];
        uint needed;
        fixed (nint* m = modules)
        {
            if (!K32EnumProcessModules(GetCurrentProcess(), m, (uint)(modules.Length * sizeof(nint)), out needed))
                return;
        }

        var moduleCount = Math.Min((int)(needed / (uint)sizeof(nint)), modules.Length);
        for (var i = 0; i < moduleCount; i++)
        {
            if (modules[i] != ourHandle)
                RebindModule((byte*)modules[i], ourHandle, ourName, ordinalBase, forwarded, forwardedNames);
        }
    }

    private static void RebindModule(byte* image, nint ourHandle, string ourName, uint ordinalBase,
        HashSet<uint> forwarded, HashSet<string> forwardedNames)
    {
        if (!TryGetDirectory(image, 1, out var impRva, out _))
            return;

        for (var desc = image + impRva; *(uint*)(desc + 12) != 0; desc += 20)
        {
            var dllName = Marshal.PtrToStringAnsi((nint)(image + *(uint*)(desc + 12)))!;
            if (!Path.GetFileNameWithoutExtension(dllName).Equals(ourName, StringComparison.OrdinalIgnoreCase))
                continue;

            // Without the name table the bound IAT is all that is left, and it no longer says what was imported.
            var intRva = *(uint*)desc;
            if (intRva == 0)
                continue;

            var lookup = (nint*)(image + intRva);
            var iat = (nint*)(image + *(uint*)(desc + 16));
            for (; *lookup != 0; lookup++, iat++)
            {
                nint target;
                var entry = (ulong)*lookup;
                var ordinalFlag = 1UL << (sizeof(nint) * 8 - 1);
                if ((entry & ordinalFlag) != 0)
                {
                    var ordinal = (uint)(entry & 0xFFFF);
                    if (!forwarded.Contains(ordinal - ordinalBase))
                        continue;
                    target = GetProcAddressOrdinal(ourHandle, (nint)ordinal);
                }
                else
                {
                    var name = Marshal.PtrToStringAnsi((nint)(image + (uint)entry + 2))!;
                    if (!forwardedNames.Contains(name))
                        continue;
                    target = WindowsNative.GetProcAddress(ourHandle, name);
                }

                if (target == 0 || *iat == target)
                    continue;

                if (!VirtualProtect(iat, (nuint)sizeof(nint), PageReadWrite, out var oldProtect))
                    continue;
                *iat = target;
                VirtualProtect(iat, (nuint)sizeof(nint), oldProtect, out _);
                ImportsRebound++;
            }
        }
    }

    private static bool TryGetDirectory(byte* image, int index, out uint rva, out uint size)
    {
        var nt = image + *(int*)(image + 0x3C);
        var optional = nt + 24;
        var dataDirs = optional + (*(ushort*)optional == 0x20B ? 112 : 96);
        rva = *(uint*)(dataDirs + index * 8);
        size = *(uint*)(dataDirs + index * 8 + 4);
        return rva != 0 && size != 0;
    }

    private static bool StartsWith(byte* str, byte[] prefix)
    {
        for (var i = 0; i < prefix.Length; i++)
        {
            if (str[i] != prefix[i])
                return false;
        }
        return true;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string name);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetSystemDirectoryW(char* buffer, uint size);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetModuleFileNameW(nint module, char* filename, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "GetProcAddress")]
    private static partial nint GetProcAddressOrdinal(nint module, nint ordinal);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool K32EnumProcessModules(nint process, nint* modules, uint size, out uint needed);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool VirtualProtect(void* address, nuint size, uint newProtect, out uint oldProtect);
}
#endif
