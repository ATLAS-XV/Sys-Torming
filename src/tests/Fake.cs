// Small programs to try the limits on, so that no real one is ever touched by a test.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

static class Fake
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr sa, string name);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);

    static int Main(string[] a)
    {
        int life = 70000; // never stays behind, whatever happens to the test
        new Thread(delegate() { Thread.Sleep(life); Environment.Exit(9); }) { IsBackground = true }.Start();
        if (a[0] == "burn") Burn(int.Parse(a[1]));
        if (a[0] == "boxed") { AssignProcessToJobObject(CreateJobObjectW(IntPtr.Zero, null), Process.GetCurrentProcess().Handle); Burn(int.Parse(a[1])); } // like a browser tab: in a fence of its own
        if (a[0] == "idle") Thread.Sleep(life);
        if (a[0] == "parent") // starts a helper after a while, as a launcher starts a game
        {
            Thread.Sleep(int.Parse(a[1]));
            using (Process c = Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "burn 2") { UseShellExecute = false, CreateNoWindow = true })) Thread.Sleep(life);
        }
        if (a[0] == "hydra") // one that will not go: each starts the other again. Never beyond the time it was given at first
        {
            long end = a.Length > 1 ? long.Parse(a[1]) : DateTime.UtcNow.AddSeconds(40).Ticks;
            int other = a.Length > 2 ? int.Parse(a[2]) : 0;
            string me = Process.GetCurrentProcess().MainModule.FileName;
            using (FileStream hold = new FileStream(me + ".held" + Process.GetCurrentProcess().Id, FileMode.Create, FileAccess.Write, FileShare.None))
                while (DateTime.UtcNow.Ticks < end)
                {
                    bool there = false;
                    if (other != 0) try { using (Process p = Process.GetProcessById(other)) there = !p.HasExited; } catch (ArgumentException) { } catch (InvalidOperationException) { }
                    if (!there) using (Process p = Process.Start(new ProcessStartInfo(me, "hydra " + end + " " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true })) other = p.Id;
                    Thread.Sleep(20);
                }
            return 0;
        }
        if (a[0] == "grow") // takes more and more, like a program with a leak, up to so many MB
        {
            byte[][] all = new byte[int.Parse(a[1]) / 10][];
            for (int i = 0; i < all.Length; i++) { all[i] = new byte[10 << 20]; for (int k = 0; k < all[i].Length; k += 4096) all[i][k] = 1; Thread.Sleep(int.Parse(a[2])); }
            while (true) { foreach (byte[] b in all) b[0]++; Thread.Sleep(100); }
        }
        if (a[0] == "ram")
        {
            byte[] b = new byte[int.Parse(a[1]) << 20];
            while (true) { for (int i = 0; i < b.Length; i += 4096) b[i]++; Thread.Sleep(100); }
        }
        if (a[0] == "store") // took much, does nothing with it now, and still knows it later
        {
            byte[] b = new byte[int.Parse(a[1]) << 20];
            for (int i = 0; i < b.Length; i += 4096) b[i] = 7;
            Thread.Sleep(int.Parse(a[2]));
            for (int i = 0; i < b.Length; i += 4096) if (b[i] != 7) return 5;
            return 0;
        }
        if (a[0] == "get")
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            Thread.Sleep(int.Parse(a[1]));
            byte[] buf = new byte[65536];
            string[] from = { "https://speed.cloudflare.com/__down?bytes=90000000", "http://ipv4.download.thinkbroadband.com/100MB.zip" }; // both are there for this. The first one refuses for an hour after some tries
            for (int n = 0; ; )
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(from[n % 2]);
                r.UserAgent = "test";
                try { using (Stream s = r.GetResponse().GetResponseStream()) while (s.Read(buf, 0, buf.Length) > 0) { } }
                catch (Exception ex) { if (!(ex is WebException || ex is IOException)) throw; n++; Thread.Sleep(500); }
            }
        }
        return 0;
    }

    static void Burn(int threads)
    {
        for (int i = 1; i < threads; i++) new Thread(delegate() { while (true) { } }) { IsBackground = true }.Start();
        while (true) { }
    }
}
