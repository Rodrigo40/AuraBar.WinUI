using System.Runtime.InteropServices;

namespace AuraBar.WinUI.Interop;

/// <summary>
/// Interop COM Shell32 para enumerar TODOS os aplicativos instalados no Windows
/// (Menu Iniciar + Microsoft Store / MSIX / UWP via shell:AppsFolder) e extrair seus ícones nativos.
/// </summary>
public static class ShellAppsInterop
{
    private static readonly Guid IID_IShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private static readonly Guid IID_IEnumShellItems = new("70629033-E363-4A28-A567-0DB78006E6D7");
    private static readonly Guid IID_IShellItemImageFactory = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");
    private static readonly Guid BHID_EnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");

    private const uint SIGDN_NORMALDISPLAY = 0x00000000;
    private const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;
    private const int SIIGBF_ICONONLY = 0x00000004;
    private const int SIIGBF_BIGGERSIZEOK = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr pbc, [In] ref Guid bhid, [In] ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int GetParent(out IShellItem ppsi);

        [PreserveSig]
        int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string? ppszName);

        [PreserveSig]
        int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

        [PreserveSig]
        int Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint celt, [MarshalAs(UnmanagedType.Interface)] out IShellItem? rgelt, out uint pceltFetched);

        [PreserveSig]
        int Skip(uint celt);

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int Clone(out IEnumShellItems ppenum);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object? ppv);

    /// <summary>
    /// Enumera todos os aplicativos de shell:AppsFolder (Desktop + Microsoft Store / UWP).
    /// Retorna (Nome, TargetPath = "shell:AppsFolder\\<AUMID>").
    /// </summary>
    public static List<(string Name, string TargetPath)> EnumerateShellApps()
    {
        var list = new List<(string Name, string TargetPath)>();
        try
        {
            Guid iidItem = IID_IShellItem;
            int hr = SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iidItem, out object? folderObj);
            if (hr != 0 || folderObj is not IShellItem folder)
                return list;

            try
            {
                Guid bhid = BHID_EnumItems;
                Guid iidEnum = IID_IEnumShellItems;
                if (folder.BindToHandler(IntPtr.Zero, ref bhid, ref iidEnum, out IntPtr enumPtr) != 0 || enumPtr == IntPtr.Zero)
                    return list;

                var enumerator = (IEnumShellItems)Marshal.GetObjectForIUnknown(enumPtr);
                Marshal.Release(enumPtr);

                try
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    while (enumerator.Next(1, out IShellItem? item, out uint fetched) == 0 && fetched == 1 && item != null)
                    {
                        try
                        {
                            item.GetDisplayName(SIGDN_NORMALDISPLAY, out string? name);
                            item.GetDisplayName(SIGDN_DESKTOPABSOLUTEPARSING, out string? parsing);

                            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(parsing))
                                continue;

                            string cleanName = name.Trim();
                            if (cleanName.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                                cleanName.Contains("Desinstalar", StringComparison.OrdinalIgnoreCase))
                                continue;

                            // Extrai o AUMID/identificador final após o último '\' caso o parsing venha com GUID do AppsFolder
                            string aumid = parsing;
                            int lastSlash = parsing.LastIndexOf('\\');
                            if (lastSlash >= 0 && lastSlash < parsing.Length - 1)
                                aumid = parsing[(lastSlash + 1)..];

                            if (seen.Add(cleanName))
                            {
                                string target = parsing.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                                    ? parsing
                                    : $"shell:AppsFolder\\{aumid}";
                                list.Add((cleanName, target));
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(item);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(enumerator);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(folder);
            }
        }
        catch
        {
            // Fallback seguro caso o ambiente restrinja COM
        }

        return list;
    }

    /// <summary>
    /// Extrai um HBITMAP (32bpp) para qualquer item Shell (incluindo shell:AppsFolder\...).
    /// O chamador deve liberar o HBITMAP com NativeMethods.DeleteObject.
    /// </summary>
    public static IntPtr TryGetShellIconBitmap(string parsingPath, int sizePx = 48)
    {
        try
        {
            Guid iidFactory = IID_IShellItemImageFactory;
            int hr = SHCreateItemFromParsingName(parsingPath, IntPtr.Zero, ref iidFactory, out object? obj);
            if (hr != 0 || obj is not IShellItemImageFactory factory)
                return IntPtr.Zero;

            try
            {
                var sz = new SIZE { cx = sizePx, cy = sizePx };
                int hrImg = factory.GetImage(sz, SIIGBF_BIGGERSIZEOK | SIIGBF_ICONONLY, out IntPtr hbm);
                if (hrImg != 0 || hbm == IntPtr.Zero)
                    hrImg = factory.GetImage(sz, SIIGBF_BIGGERSIZEOK, out hbm);
                return hrImg == 0 ? hbm : IntPtr.Zero;
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}

