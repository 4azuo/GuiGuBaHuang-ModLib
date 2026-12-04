using System;
using System.Runtime.InteropServices;

namespace ModLib.Helper
{
    /// <summary>
    /// Open / save file dialogs of Windows (S&amp;M configs export / import). The build for the game's MelonLoader 0.5.4
    /// (.NET Framework) uses Windows Forms; the build for MelonLoader 0.6+ (ML07, .NET 6 without Windows Forms) calls the
    /// same dialogs of comdlg32 directly. Modal: the game waits until it is closed.
    /// </summary>
    public static class FileDialogHelper
    {
        /// <summary>Path of the file chosen to open, null when cancelled.</summary>
        public static string PickOpenFile()
        {
#if ML07
            return Native(false, null);
#else
            using (var dialog = new System.Windows.Forms.OpenFileDialog { RestoreDirectory = true })
            {
                return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.FileName : null;
            }
#endif
        }

        /// <summary>Path of the file to write (extension <paramref name="defaultExt"/> added when none), null when cancelled.</summary>
        public static string PickSaveFile(string defaultExt)
        {
#if ML07
            return Native(true, defaultExt);
#else
            using (var dialog = new System.Windows.Forms.SaveFileDialog { RestoreDirectory = true, AddExtension = true, DefaultExt = defaultExt })
            {
                return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.FileName : null;
            }
#endif
        }

#if ML07
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir;
            public string lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public IntPtr lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetSaveFileNameW(ref OpenFileName ofn);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        private const int OFN_OVERWRITEPROMPT = 0x2;
        private const int OFN_NOCHANGEDIR = 0x8;
        private const int OFN_PATHMUSTEXIST = 0x800;
        private const int OFN_FILEMUSTEXIST = 0x1000;
        private const int OFN_EXPLORER = 0x80000;
        private const int MAX_PATH_CHARS = 4096;

        private static string Native(bool save, string defaultExt)
        {
            var buffer = Marshal.AllocHGlobal(MAX_PATH_CHARS * 2);
            try
            {
                Marshal.WriteInt16(buffer, 0);
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    hwndOwner = GetActiveWindow(),
                    lpstrFilter = "All files (*.*)\0*.*\0\0",
                    nFilterIndex = 1,
                    lpstrFile = buffer,
                    nMaxFile = MAX_PATH_CHARS,
                    lpstrDefExt = defaultExt,
                    Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
                };
                var ok = save ? GetSaveFileNameW(ref ofn) : GetOpenFileNameW(ref ofn);
                return ok ? Marshal.PtrToStringUni(buffer) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
#endif
    }
}
