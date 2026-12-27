// The entry in the Start menu, made by Windows itself so that any folder name works.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace SysTorming
{
    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr id);
            void SetIDList(IntPtr id);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string file, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        /// <summary>Where a shortcut leads, or "".</summary>
        public static string Target(string link)
        {
            object o = new ShellLink();
            try
            {
                ((IPersistFile)o).Load(link, 0);
                StringBuilder b = new StringBuilder(1024);
                ((IShellLink)o).GetPath(b, b.Capacity, IntPtr.Zero, 4);
                return Environment.ExpandEnvironmentVariables(b.ToString());
            }
            catch (Exception ex) { if (ex is COMException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) return ""; throw; }
            finally { Marshal.ReleaseComObject(o); }
        }

        public static void Write(string link, string target, string text)
        {
            object o = new ShellLink();
            try
            {
                IShellLink l = (IShellLink)o;
                l.SetPath(target);
                l.SetWorkingDirectory(Path.GetDirectoryName(target));
                l.SetDescription(text);
                ((IPersistFile)o).Save(link, true);
            }
            finally { Marshal.ReleaseComObject(o); }
        }
    }
}
