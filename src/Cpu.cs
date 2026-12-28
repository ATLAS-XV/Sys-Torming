// The temperature of the processor. Windows does not tell it, and only a driver can ask the processor itself.
// So there are three parts: the free driver PawnIO, which you install yourself (https://pawnio.eu); its small signed modules, one for each family
// of processors (src/pawnio); and a second Sys-Torming with administrator rights, which reads one number every two seconds and passes it on.
// That second one takes no orders: nothing is sent to it, and it ends together with the first.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace SysTorming
{
    /// <summary>Which processor this is, the way Windows writes it down.</summary>
    public sealed class Silicon
    {
        public string Maker = "", Name = "";
        public int Family, Model, Step;

        public static Silicon Parse(string maker, string id, string name)
        {
            Silicon c = new Silicon { Maker = (maker ?? "").Trim(), Name = Regex.Replace(name ?? "", @"\s+", " ").Trim() };
            Match m = Regex.Match(id ?? "", @"Family (\d+) Model (\d+) Stepping (\d+)");
            if (m.Success) { c.Family = int.Parse(m.Groups[1].Value); c.Model = int.Parse(m.Groups[2].Value); c.Step = int.Parse(m.Groups[3].Value); }
            return c;
        }

        public static Silicon Here()
        {
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) if (k != null) return Parse(k.GetValue("VendorIdentifier") as string, k.GetValue("Identifier") as string, k.GetValue("ProcessorNameString") as string); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw; }
            return new Silicon();
        }
    }

    /// <summary>What a module of the driver can be asked. The tests put a made-up one here.</summary>
    public interface IModule
    {
        /// <summary>Null when it is ready, or else why not: "driver", "load".</summary>
        string Open(string module);
        bool Ask(string what, out long says, params long[] with);
        /// <summary>From now on on this core. False: there is none.</summary>
        bool Core(int n);
    }

    /// <summary>
    /// How to read each family. From the manuals of AMD and Intel, and the way Linux does it (drivers/hwmon/k10temp.c, coretemp.c).
    /// </summary>
    public static class Thermometer
    {
        public const string Zen = "AMDFamily17", Older = "AMDFamily10", Intel = "IntelMSR";

        /// <summary>The module for this processor. Null: it is not known how to read this one.</summary>
        public static string Module(Silicon c)
        {
            if (c.Maker == "GenuineIntel") return Intel;
            if (c.Maker != "AuthenticAMD") return null;
            if (c.Family >= 0x17 && c.Family <= 0x1A) return Zen;
            if (c.Family == 0x10) return c.Model > 4 || c.Model == 4 && c.Step > 2 ? Older : null; // the sensor of the first ones is known to be wrong
            return c.Family > 0x10 && c.Family < 0x17 ? Older : null;
        }

        /// <summary>Some of the first Ryzen say more than it is, so that their fans turn faster.</summary>
        public static double Extra(string name)
        {
            foreach (string n in new[] { "Ryzen 5 1600X", "Ryzen 7 1700X", "Ryzen 7 1800X" }) if (name.Contains(n)) return 20;
            if (name.Contains("Ryzen 7 2700X")) return 10;
            return name.Contains("Ryzen Threadripper 19") || name.Contains("Ryzen Threadripper 29") ? 27 : 0;
        }

        public static double Amd(long says, bool zen)
        {
            double c = (says >> 21 & 0x7FF) / 8.0;
            return says == 0 ? -1 : (says & 0x30000) == 0x30000 || zen && (says & 0x80000) != 0 ? c - 49 : c;
        }

        /// <summary>It says how far below its limit it is.</summary>
        public static double Below(long says, long limit) { return limit <= 0 ? -1 : limit - (says >> 16 & 0x7F); }

        /// <summary>Degrees Celsius, or -1.</summary>
        public static double Read(Silicon c, IModule m)
        {
            long v, limit;
            switch (Module(c))
            {
                case Zen: return m.Ask("ioctl_read_smn", out v, 0x59800) && v != 0 ? Amd(v, true) - Extra(c.Name) : -1;
                case Older:
                    bool late = c.Family == 0x15 && (c.Model >> 4 == 6 || c.Model >> 4 == 7);
                    return (late ? m.Ask("ioctl_read_smu", out v, 0xD8200CA4) : m.Ask("ioctl_read_miscctl", out v, 0, 0xA4)) ? Amd(v, false) : -1;
                case Intel:
                    if (!m.Ask("ioctl_read_msr", out limit, 0x1A2)) return -1;
                    limit = limit >> 16 & 0xFF;
                    if (m.Ask("ioctl_read_msr", out v, 0x1B1)) return Below(v, limit); // all of it together
                    double top = -1;
                    for (int n = 0; m.Core(n); n++) if (m.Ask("ioctl_read_msr", out v, 0x19C) && (v & 0x80000000) != 0) top = Math.Max(top, Below(v, limit)); // before 2011: the hottest core
                    return top;
                default: return -1;
            }
        }
    }

    /// <summary>The driver PawnIO (https://github.com/namazso/PawnIO). It lets only administrators in, runs only modules signed by its maker, and those decide what may be read.</summary>
    public sealed class Pawn : IModule, IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string file, uint access, uint share, IntPtr sa, uint how, uint flags, IntPtr like);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] i, int il, [Out] byte[] o, int ol, out int got, IntPtr later);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr thread, UIntPtr mask);

        const string Device = @"\\?\GLOBALROOT\Device\PawnIO";
        const uint Load = 0xA1B22084, Run = 0xA1B22104;
        static readonly IntPtr None = new IntPtr(-1);
        IntPtr h = None;
        Mutex turn; // other programs that read the same registers take turns by this name

        static IntPtr Door() { return CreateFileW(Device, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); }

        /// <summary>Is it installed? An ordinary user is turned away at the door, which is answer enough.</summary>
        public static bool There()
        {
            IntPtr h = Door();
            if (h == None) return Marshal.GetLastWin32Error() == 5;
            Native.CloseHandle(h);
            return true;
        }

        public string Open(string module)
        {
            h = Door();
            if (h == None) return "driver";
            byte[] all;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(module + ".bin"))
            {
                if (s == null) return "load";
                all = new byte[s.Length];
                for (int at = 0, n; at < all.Length && (n = s.Read(all, at, all.Length - at)) > 0; at += n) { }
            }
            int got;
            if (!DeviceIoControl(h, Load, all, all.Length, null, 0, out got, IntPtr.Zero)) return "load";
            MutexSecurity everyone = new MutexSecurity();
            everyone.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.FullControl, AccessControlType.Allow));
            bool first;
            try { turn = new Mutex(false, @"Global\Access_PCI", out first, everyone); }
            catch (UnauthorizedAccessException) { turn = Mutex.OpenExisting(@"Global\Access_PCI", MutexRights.Synchronize | MutexRights.Modify); } // made by another program, which lets us do this much
            return null;
        }

        public bool Ask(string what, out long says, params long[] with)
        {
            byte[] i = new byte[32 + 8 * with.Length], o = new byte[8];
            Encoding.ASCII.GetBytes(what).CopyTo(i, 0);
            for (int n = 0; n < with.Length; n++) BitConverter.GetBytes(with[n]).CopyTo(i, 32 + 8 * n);
            int got;
            says = 0;
            try { if (!turn.WaitOne(500)) return false; } catch (AbandonedMutexException) { } // whoever had it is gone: it is ours
            try { if (!DeviceIoControl(h, Run, i, i.Length, o, o.Length, out got, IntPtr.Zero) || got < 8) return false; }
            finally { turn.ReleaseMutex(); }
            says = BitConverter.ToInt64(o, 0);
            return true;
        }

        public bool Core(int n) { return n < Math.Min(64, Environment.ProcessorCount) && SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(1UL << n)) != UIntPtr.Zero; }

        public void Dispose()
        {
            if (h != None) Native.CloseHandle(h);
            h = None;
            if (turn != null) turn.Dispose();
        }
    }

    /// <summary>Off, or what is between us and the temperature of the processor.</summary>
    public enum Reach { Off, NoDriver, Asking, On, Refused, Unknown, Failed }

    /// <summary>
    /// Our side: it starts the helper, which Windows asks you about, and listens to it. It asks once for each start of Sys-Torming, and again only when you say so.
    /// </summary>
    public sealed class Probe : IDisposable
    {
        const int Patience = 60000;
        static readonly TimeSpan Old = TimeSpan.FromSeconds(12), Look = TimeSpan.FromSeconds(5);

        /// <summary>One helper, from its start to its end.</summary>
        sealed class Round { public readonly ManualResetEvent Stop = new ManualResetEvent(false); public Thread Thread; }

        readonly string program;
        readonly bool raise;
        readonly Silicon cpu;
        readonly Func<bool> there;
        volatile Round now;
        volatile Warm last;
        long lastAt; // ticks
        volatile Reach state = Reach.Off;
        DateTime looked;
        bool please; // you pressed the button: also in the middle of a game

        /// <summary>raise: with administrator rights. The tests do without, and without the driver.</summary>
        public Probe(string program, bool raise, Silicon cpu, Func<bool> there) { this.program = program; this.raise = raise; this.cpu = cpu; this.there = there; }
        public Probe() : this(Keeper.Program, true, Silicon.Here(), Pawn.There) { }

        public Reach State { get { return state; } }

        /// <summary>Said again and again, as long as it holds. later: something is going on, such as a game, that the question of Windows would push aside.</summary>
        public void Want(bool on, bool later, DateTime utc)
        {
            if (!on) { please = false; if (state != Reach.Off) { End(); state = Reach.Off; } return; }
            if (state == Reach.Off || state == Reach.NoDriver && (utc - looked).Duration() > Look)
            {
                looked = utc;
                if (Thermometer.Module(cpu) == null || program == null) state = Reach.Unknown;
                else if (!there()) state = Reach.NoDriver;
                else if (later && !please) state = Reach.Off;
                else { please = false; Begin(); }
            }
        }

        /// <summary>You ask for it yourself: after a no, after it broke off, or in the middle of a game.</summary>
        public void Again() { if (state == Reach.On || state == Reach.Asking) return; End(); state = Reach.Off; please = true; }

        /// <summary>Null when nothing came for a while.</summary>
        public Warm Read(DateTime utc) { Warm w = last; return w != null && state == Reach.On && utc - new DateTime(Interlocked.Read(ref lastAt), DateTimeKind.Utc) < Old ? w : null; }

        void Begin()
        {
            Round r = new Round();
            now = r;
            state = Reach.Asking;
            r.Thread = new Thread((ThreadStart)delegate
            {
                Reach end;
                try { end = Listen(r); }
                catch (Exception ex) { if (!(ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException || ex is UnauthorizedAccessException)) throw; end = Reach.Failed; }
                if (now == r) state = end;
            }) { IsBackground = true, Name = "probe" };
            r.Thread.Start();
        }

        void End()
        {
            Round r = now;
            now = null; last = null;
            if (r == null) return;
            r.Stop.Set();
            r.Thread.Join(500); // while Windows is still asking, it is left behind and ends by itself
        }
        public void Dispose() { End(); state = Reach.Off; }

        Reach Listen(Round r)
        {
            string name = "Sys-Torming-" + Guid.NewGuid().ToString("N");
            using (NamedPipeServerStream pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                ProcessStartInfo how = new ProcessStartInfo(program, "--heat " + name) { UseShellExecute = raise, WorkingDirectory = Path.GetDirectoryName(program) };
                if (raise) how.Verb = "runas"; else how.CreateNoWindow = true;
                try { using (Process.Start(how)) { } }
                catch (Win32Exception ex) { return ex.NativeErrorCode == 1223 ? Reach.Refused : Reach.Failed; } // 1223: you said no
                IAsyncResult come = pipe.BeginWaitForConnection(null, null);
                if (WaitHandle.WaitAny(new[] { r.Stop, come.AsyncWaitHandle }, Patience) != 1) return Reach.Failed;
                pipe.EndWaitForConnection(come);
                byte[] b = new byte[256];
                StringBuilder text = new StringBuilder();
                bool any = false;
                while (true)
                {
                    IAsyncResult come2 = pipe.BeginRead(b, 0, b.Length, null, null);
                    if (WaitHandle.WaitAny(new[] { r.Stop, come2.AsyncWaitHandle }) == 0) return Reach.Off;
                    int n = pipe.EndRead(come2);
                    if (n == 0) return Reach.Failed; // it is gone
                    text.Append(Encoding.ASCII.GetString(b, 0, n));
                    if (text.Length > 4096) return Reach.Failed;
                    for (int at = text.ToString().IndexOf('\n'); at >= 0; at = text.ToString().IndexOf('\n'))
                    {
                        string line = text.ToString(0, at).Trim();
                        text.Remove(0, at + 1);
                        double c;
                        if (line == "no driver") return Reach.NoDriver;
                        if (line == "no way") return Reach.Unknown;
                        if (line.StartsWith("no ", StringComparison.Ordinal)) return Reach.Failed;
                        if (!double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out c) || !Warm.Sane(c)) continue;
                        Interlocked.Exchange(ref lastAt, DateTime.UtcNow.Ticks);
                        if (now != r) return Reach.Off;
                        last = new Warm { Key = "cpu", Part = Part.Processor, Model = cpu.Name, Now = c };
                        if (!any) { any = true; state = Reach.On; }
                    }
                }
            }
        }
    }

    /// <summary>The other side, with administrator rights. All it does is read that one number and write it into the pipe.</summary>
    public static class Reader
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);

        public const int Every = 2000;

        public static int Serve(string name, Silicon cpu, IModule m, int every)
        {
            // "Identification": whoever made the pipe learns who we are, and cannot borrow our rights. "Out": nothing is ever read from it
            using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification))
            {
                pipe.Connect(10000);
                uint pid;
                IntPtr boss = GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out pid) ? OpenProcess(0x100000, false, pid) : IntPtr.Zero; // only to notice its end
                try
                {
                    string module = Thermometer.Module(cpu), not = module == null ? "way" : m.Open(module);
                    if (not != null) { Say(pipe, "no " + not); pipe.WaitForPipeDrain(); return 1; }
                    for (int mute = 0; ; )
                    {
                        double c = Thermometer.Read(cpu, m);
                        mute = Warm.Sane(c) ? 0 : mute + 1;
                        if (mute == 15) { Say(pipe, "no answer"); pipe.WaitForPipeDrain(); return 1; }
                        Say(pipe, Warm.Sane(c) ? c.ToString("0.0", CultureInfo.InvariantCulture) : "-"); // an error here means that nobody listens any more
                        if (boss == IntPtr.Zero) Thread.Sleep(every); else if (WaitForSingleObject(boss, (uint)every) == 0) return 0;
                    }
                }
                finally { if (boss != IntPtr.Zero) Native.CloseHandle(boss); }
            }
        }

        static void Say(Stream pipe, string line) { byte[] b = Encoding.ASCII.GetBytes(line + "\n"); pipe.Write(b, 0, b.Length); pipe.Flush(); }
    }
}
