using System;
using System.Runtime.InteropServices;

namespace Campaign3
{
    internal static class OfficerPhotoPicker
    {
        public static string Open()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return OpenWindows();
#elif UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanelWithFilters(CampaignText.L("Choose a portrait"), "",
                new[] { "PNG, JPEG", "png,jpg,jpeg" });
#elif UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX
#if UNITY_STANDALONE_OSX
            const string command = "/usr/bin/osascript";
            const string arguments = "-e \"POSIX path of (choose file of type {\\\"public.png\\\", \\\"public.jpeg\\\"})\"";
#else
            const string command = "zenity";
            const string arguments = "--file-selection --file-filter=\"PNG, JPEG | *.png *.jpg *.jpeg *.PNG *.JPG *.JPEG\"";
#endif
            using var dialog = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(command, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
            });
            string path = dialog.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
            dialog.WaitForExit();
            return dialog.ExitCode == 0 ? path : null;
#else
            throw new PlatformNotSupportedException();
#endif
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        // OPENFILENAMEW uses a writable UTF-16 buffer, including for paths outside the game.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int size;
            public IntPtr owner, instance, filter, customFilter;
            public int maxCustomFilter, filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public string initialDirectory, title;
            public int flags;
            public ushort fileOffset, extensionOffset;
            public IntPtr defaultExtension, customData, hook, templateName, reserved;
            public int reservedValue, flagsEx;
        }

        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("comdlg32.dll", ExactSpelling = true)] static extern bool GetOpenFileNameW(ref OpenFileName dialog);
        [DllImport("comdlg32.dll")] static extern int CommDlgExtendedError();

        static string OpenWindows()
        {
            const int hideReadOnly = 0x4, noChangeDir = 0x8, pathMustExist = 0x800, fileMustExist = 0x1000;
            const int capacity = 32768;
            var dialog = new OpenFileName
            {
                size = Marshal.SizeOf<OpenFileName>(),
                owner = GetActiveWindow(),
                title = CampaignText.L("Choose a portrait"),
                initialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                flags = hideReadOnly | noChangeDir | pathMustExist | fileMustExist,
                filterIndex = 1,
                maxFile = capacity,
            };
            try
            {
                dialog.filter = Marshal.StringToHGlobalUni("PNG, JPEG\0*.png;*.jpg;*.jpeg\0");
                dialog.file = Marshal.AllocHGlobal(capacity * sizeof(char));
                Marshal.WriteInt16(dialog.file, 0);
                if (GetOpenFileNameW(ref dialog)) return Marshal.PtrToStringUni(dialog.file);
                int error = CommDlgExtendedError();
                if (error != 0) throw new ExternalException("GetOpenFileNameW", error);
                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(dialog.file);
                Marshal.FreeHGlobal(dialog.filter);
            }
        }
#endif
    }
}
