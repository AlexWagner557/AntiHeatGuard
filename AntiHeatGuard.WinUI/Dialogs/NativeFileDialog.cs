using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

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
        filter: "Программы (*.exe)\0*.exe\0Все файлы (*.*)\0*.*\0\0",
        title: "Выбор программы", extension: "exe");

    private static string? Show(IntPtr owner, string suggestedName, bool save,
        string? filter = null, string? title = null, string extension = "json")
    {
        var file = new StringBuilder(MaxPathBuffer);
        if (suggestedName.Length > 0) file.Append(suggestedName);
        var dialog = new OpenFileName
        {
            lStructSize = Marshal.SizeOf<OpenFileName>(),
            hwndOwner = owner,
            lpstrFilter = filter ?? JsonFilter,
            nFilterIndex = 1,
            lpstrFile = file,
            nMaxFile = file.Capacity,
            lpstrInitialDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            lpstrTitle = title ?? (save ? "Экспорт настроек" : "Импорт настроек"),
            Flags = OfnPathMustExist | OfnNoChangeDir
                | (save ? OfnOverwritePrompt : OfnFileMustExist),
            lpstrDefExt = extension
        };

        var accepted = save ? GetSaveFileName(dialog) : GetOpenFileName(dialog);
        if (accepted) return file.ToString();
        var error = CommDlgExtendedError();
        if (error != 0) throw new Win32Exception(error, $"Системный диалог файлов: код 0x{error:X4}");
        return null;
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSaveFileName([In, Out] OpenFileName dialog);

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName([In, Out] OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    private static extern int CommDlgExtendedError();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class OpenFileName
    {
        internal int lStructSize;
        internal IntPtr hwndOwner;
        internal IntPtr hInstance;
        internal string lpstrFilter = "";
        internal string? lpstrCustomFilter;
        internal int nMaxCustFilter;
        internal int nFilterIndex;
        internal StringBuilder lpstrFile = new();
        internal int nMaxFile;
        internal IntPtr lpstrFileTitle;
        internal int nMaxFileTitle;
        internal string? lpstrInitialDir;
        internal string lpstrTitle = "";
        internal int Flags;
        internal ushort nFileOffset;
        internal ushort nFileExtension;
        internal string lpstrDefExt = "";
        internal IntPtr lCustData;
        internal IntPtr lpfnHook;
        internal IntPtr lpTemplateName;
        internal IntPtr pvReserved;
        internal int dwReserved;
        internal int FlagsEx;
    }
}
