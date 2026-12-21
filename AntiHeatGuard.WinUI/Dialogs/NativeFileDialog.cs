using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AntiHeatGuard.WinUI;

/// <summary>Win32-диалоги файлов: работают и в unpackaged WinUI, и при повышенных правах.</summary>
internal static class NativeFileDialog
{
    private const int MaxPathBuffer = 32768;
    private const int OfnPathMustExist = 0x00000800;
    private const int OfnFileMustExist = 0x00001000;
    private const int OfnOverwritePrompt = 0x00000002;
    private const int OfnNoChangeDir = 0x00000008;
    private const string JsonFilter = "JSON (*.json)\0*.json\0\0";

    internal static string? SaveJson(IntPtr owner, string suggestedName) =>
        Show(owner, suggestedName, save: true);

    internal static string? OpenJson(IntPtr owner) => Show(owner, "", save: false);

    internal static string? OpenExecutable(IntPtr owner) => Show(owner, "", save: false,
        filter: $"{Loc.T("native.programsFilter")}\0*.exe\0{Loc.T("native.allFilesFilter")}\0*.*\0\0",
        title: Loc.T("native.selectProgram"), extension: "exe");

    private static string? Show(IntPtr owner, string suggestedName, bool save,
        string? filter = null, string? title = null, string extension = "json")
    {
        var allocations = new List<IntPtr>();
        try
        {
            var file = AllocString(suggestedName.PadRight(MaxPathBuffer - 1, '\0'), allocations);
            var dialog = new OpenFileName
            {
                lStructSize = Marshal.SizeOf<OpenFileName>(),
                hwndOwner = owner,
                lpstrFilter = AllocString(filter ?? JsonFilter, allocations),
                nFilterIndex = 1,
                lpstrFile = file,
                nMaxFile = MaxPathBuffer,
                lpstrInitialDir = AllocString(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), allocations),
                lpstrTitle = AllocString(
                    title ?? Loc.T(save ? "settings.exportTitle" : "settings.importTitle"), allocations),
                Flags = OfnPathMustExist | OfnNoChangeDir
                    | (save ? OfnOverwritePrompt : OfnFileMustExist),
                lpstrDefExt = AllocString(extension, allocations)
            };

            var accepted = save ? GetSaveFileName(ref dialog) : GetOpenFileName(ref dialog);
            if (accepted) return Marshal.PtrToStringUni(file);
            var error = CommDlgExtendedError();
            if (error != 0)
                throw new Win32Exception(error, string.Format(Loc.T("native.dialogError"), error));
            return null;
        }
        finally
        {
            foreach (var allocation in allocations) Marshal.FreeHGlobal(allocation);
        }
    }

    private static IntPtr AllocString(string value, List<IntPtr> allocations)
    {
        var pointer = Marshal.AllocHGlobal((value.Length + 1) * sizeof(char));
        allocations.Add(pointer);
        Marshal.Copy(value.ToCharArray(), 0, pointer, value.Length);
        Marshal.WriteInt16(pointer, value.Length * sizeof(char), 0);
        return pointer;
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSaveFileName(ref OpenFileName dialog);

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    private static extern int CommDlgExtendedError();

    // Blittable OPENFILENAMEW: никаких управляемых ссылок для маршалера .NET.
    [StructLayout(LayoutKind.Sequential)]
    private struct OpenFileName
    {
        internal int lStructSize;
        internal IntPtr hwndOwner;
        internal IntPtr hInstance;
        internal IntPtr lpstrFilter;
        internal IntPtr lpstrCustomFilter;
        internal int nMaxCustFilter;
        internal int nFilterIndex;
        internal IntPtr lpstrFile;
        internal int nMaxFile;
        internal IntPtr lpstrFileTitle;
        internal int nMaxFileTitle;
        internal IntPtr lpstrInitialDir;
        internal IntPtr lpstrTitle;
        internal int Flags;
        internal ushort nFileOffset;
        internal ushort nFileExtension;
        internal IntPtr lpstrDefExt;
        internal IntPtr lCustData;
        internal IntPtr lpfnHook;
        internal IntPtr lpTemplateName;
        internal IntPtr pvReserved;
        internal int dwReserved;
        internal int FlagsEx;
    }
}
