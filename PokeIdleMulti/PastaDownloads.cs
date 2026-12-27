using System.Runtime.InteropServices;

namespace PokeIdleMulti;

internal static class PastaDownloads
{
    private static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr caminho);

    public static string Caminho()
    {
        if (SHGetKnownFolderPath(Downloads, 0, IntPtr.Zero, out var ptr) == 0)
        {
            try
            {
                if (Marshal.PtrToStringUni(ptr) is { Length: > 0 } caminho)
                    return caminho;
            }
            finally
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}
