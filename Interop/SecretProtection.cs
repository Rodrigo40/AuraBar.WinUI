using System.Runtime.InteropServices;
using System.Text;

namespace AuraBar.WinUI.Interop;

/// <summary>
/// Proteção de chaves de API em repouso via Windows DPAPI (escopo do usuário atual).
/// </summary>
public static class SecretProtection
{
    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(plainText);
            var inBlob = CreateBlob(bytes);
            try
            {
                if (NativeMethods.CryptProtectData(ref inBlob, "AuraBarWinUIKey", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob))
                {
                    try
                    {
                        byte[] encrypted = new byte[outBlob.cbData];
                        Marshal.Copy(outBlob.pbData, encrypted, 0, outBlob.cbData);
                        return Convert.ToBase64String(encrypted);
                    }
                    finally
                    {
                        NativeMethods.LocalFree(outBlob.pbData);
                    }
                }
            }
            finally
            {
                FreeBlob(inBlob);
            }
        }
        catch { }
        return string.Empty;
    }

    public static string Unprotect(string base64Cipher)
    {
        if (string.IsNullOrWhiteSpace(base64Cipher)) return string.Empty;
        try
        {
            byte[] encrypted = Convert.FromBase64String(base64Cipher);
            var inBlob = CreateBlob(encrypted);
            try
            {
                if (NativeMethods.CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob))
                {
                    try
                    {
                        byte[] decrypted = new byte[outBlob.cbData];
                        Marshal.Copy(outBlob.pbData, decrypted, 0, outBlob.cbData);
                        return Encoding.UTF8.GetString(decrypted);
                    }
                    finally
                    {
                        NativeMethods.LocalFree(outBlob.pbData);
                    }
                }
            }
            finally
            {
                FreeBlob(inBlob);
            }
        }
        catch { }
        return string.Empty;
    }

    private static NativeMethods.DATA_BLOB CreateBlob(byte[] data)
    {
        var blob = new NativeMethods.DATA_BLOB
        {
            cbData = data.Length,
            pbData = Marshal.AllocHGlobal(data.Length)
        };
        Marshal.Copy(data, 0, blob.pbData, data.Length);
        return blob;
    }

    private static void FreeBlob(NativeMethods.DATA_BLOB blob)
    {
        if (blob.pbData != IntPtr.Zero)
        {
            for (int i = 0; i < blob.cbData; i++)
                Marshal.WriteByte(blob.pbData, i, 0);
            Marshal.FreeHGlobal(blob.pbData);
        }
    }
}

