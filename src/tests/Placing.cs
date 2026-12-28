// The installer without a window, the way Com-Manding starts it. Everything goes into a folder and a registry key of its own.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using SysTorming;

static partial class Tests
{
    /// <summary>Did it show a window? It gets so many seconds to end by itself.</summary>
    static bool Shows(string setup, string folder, int seconds, out bool ended)
    {
        using (Process p = Process.Start(new ProcessStartInfo(setup, "--quiet --en --test \"" + folder + "\"") { UseShellExecute = false }))
        {
            bool seen = false;
            for (int i = 0; i < seconds * 10 && !seen && !p.HasExited; i++) { Thread.Sleep(100); p.Refresh(); if (!p.HasExited) seen = p.MainWindowHandle != IntPtr.Zero; }
            ended = p.HasExited;
            if (!ended && !(p.CloseMainWindow() && p.WaitForExit(4000))) p.Kill();
            return seen;
        }
    }

    static bool Until(Func<bool> yes, int seconds) { for (int i = 0; i < seconds * 10; i++) { if (yes()) return true; Thread.Sleep(100); } return yes(); }

    static void Placing(string setup)
    {
        Console.WriteLine("The installer without a window");
        string folder = Path.Combine(Path.GetTempPath(), "sys-torming-setup-" + Process.GetCurrentProcess().Id), version = AssemblyName.GetAssemblyName(setup).Version.ToString(3);
        Installer to = Installer.Trial(folder);
        if (to.Running) { Console.WriteLine("  skipped: another trial is running"); return; }
        try
        {
            bool ended;
            Directory.CreateDirectory(folder);
            Ok(!Shows(setup, folder, 30, out ended) && ended, "new here: no window, and it ends by itself");
            Ok(to.Installed == version && File.Exists(to.Remover) && File.Exists(to.Licence) && File.Exists(to.Link), "version " + to.Installed + ", with its remover, licence and place in the Start menu");
            Ok(!to.Running, "it does not open by itself");

            // never welcomed, so it touches no program
            to.Open("--settings \"" + to.SettingsFolder + "\" --tray");
            Ok(Until(() => to.Running, 15), "opened by hand");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(to.Keys + @"\Uninstall\Sys-Torming", true)) k.SetValue("DisplayVersion", "1.0.0");
            DateTime before = File.GetLastWriteTimeUtc(to.App);
            Ok(!Shows(setup, folder, 30, out ended) && ended && to.Installed == version && File.GetLastWriteTimeUtc(to.App) > before, "an update while it runs: no window either");
            Ok(Until(() => to.Running, 15), "and it runs again");

            using (new FileStream(to.Licence, FileMode.Open, FileAccess.Read, FileShare.None))
                Ok(Shows(setup, folder, 40, out ended) && !ended, "a file is in the way: now the window opens");
            Ok(Until(() => to.Running, 15), "and the one from before runs on");
        }
        finally
        {
            Ok(to.Quit(12000), "it stops when asked");
            to.Uninstall(true);
            Registry.CurrentUser.DeleteSubKeyTree(to.Keys, false);
            for (int i = 0; i < 20 && Directory.Exists(folder); i++) try { Directory.Delete(folder, true); } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Thread.Sleep(250); }
            Ok(!Directory.Exists(folder), "nothing stays behind");
        }
    }
}
