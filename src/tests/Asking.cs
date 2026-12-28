// The temperature of the processor, without the driver and without an administrator: the helper runs for real, with a made-up driver.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SysTorming;

static partial class Tests
{
    static readonly Silicon Ryzen = Silicon.Parse("AuthenticAMD", "AMD64 Family 23 Model 1 Stepping 1", "AMD Ryzen 7 1700X Eight-Core Processor         ");
    const string Variable = "SYS_TORMING_MADE"; // tells the helper which made-up driver it gets

    /// <summary>In place of the driver.</summary>
    sealed class Made : IModule
    {
        public string How = "";
        public Dictionary<string, long> Says = new Dictionary<string, long> { { "ioctl_read_smn " + 0x59800, (long)(72.5 * 8) << 21 } };
        public int Cores;
        int core, asked;
        public string Open(string module) { return How == "driver" || How == "load" ? How : null; }
        public bool Ask(string what, out long says, params long[] with)
        {
            if (How == "dies" && ++asked > 3) Environment.Exit(3);
            says = 0;
            string q = what + " " + string.Join(" ", with);
            return How != "mute" && (Says.TryGetValue(q, out says) || Says.TryGetValue(q + " @" + core, out says));
        }
        public bool Core(int n) { core = n; return n < Cores; }
    }

    static int Read(string pipe)
    {
        try { return Reader.Serve(pipe, Ryzen, new Made { How = Environment.GetEnvironmentVariable(Variable) }, 100); }
        catch (IOException) { return 1; }
    }

    static bool Soon(Func<bool> it, int ms) { for (Stopwatch w = Stopwatch.StartNew(); w.ElapsedMilliseconds < ms; Thread.Sleep(20)) if (it()) return true; return it(); }

    /// <summary>How many this very test has started: others may run next to it.</summary>
    static int Helpers() { Process me = Process.GetCurrentProcess(); return Native.Processes(me.SessionId).Count(p => p.Parent == me.Id && p.Name == Path.GetFileName(Me)); }

    static void Asking()
    {
        Console.WriteLine("The temperature of the processor");
        Ok(Ryzen.Family == 23 && Ryzen.Model == 1 && Ryzen.Step == 1 && Ryzen.Name == "AMD Ryzen 7 1700X Eight-Core Processor", "which processor it is");
        Func<string, int, int, int, string> module = (maker, f, m, s) => Thermometer.Module(new Silicon { Maker = maker, Family = f, Model = m, Step = s });
        Ok(module("AuthenticAMD", 0x17, 1, 1) == Thermometer.Zen && module("AuthenticAMD", 0x19, 0x61, 2) == Thermometer.Zen && module("AuthenticAMD", 0x1A, 0x44, 0) == Thermometer.Zen, "Ryzen, the first and the newest");
        Ok(module("AuthenticAMD", 0x15, 2, 0) == Thermometer.Older && module("AuthenticAMD", 0x10, 10, 0) == Thermometer.Older && module("AuthenticAMD", 0x10, 2, 3) == null, "AMD before that, but not those whose sensor is wrong");
        Ok(module("GenuineIntel", 6, 158, 10) == Thermometer.Intel && module("Somebody", 6, 1, 1) == null && module("AuthenticAMD", 0x1B, 0, 0) == null && Thermometer.Module(new Silicon()) == null, "Intel, and nobody that is not known");

        long hot = (long)(72.5 * 8) << 21;
        Ok(Thermometer.Amd(hot, true) == 72.5 && Thermometer.Amd(hot | 0x80000, true) == 23.5 && Thermometer.Amd(hot | 0x30000, true) == 23.5 && Thermometer.Amd(hot | 0x80000, false) == 72.5 && Thermometer.Amd(0, true) == -1, "AMD: both of its scales");
        Ok(Thermometer.Read(Ryzen, new Made()) == 52.5, "a Ryzen that says 20 more than it is");
        Ok(Thermometer.Extra("AMD Ryzen 7 2700X Eight-Core Processor") == 10 && Thermometer.Extra("AMD Ryzen Threadripper 2950X 16-Core") == 27 && Thermometer.Extra("AMD Ryzen 7 1700 Eight-Core") == 0 && Thermometer.Extra("AMD Ryzen 7 5700X") == 0, "and which ones do that");
        Silicon intel = new Silicon { Maker = "GenuineIntel", Family = 6, Model = 158 };
        Made whole = new Made { Says = new Dictionary<string, long> { { "ioctl_read_msr " + 0x1A2, 100L << 16 }, { "ioctl_read_msr " + 0x1B1, 0x88000000L | 45 << 16 } } };
        Ok(Thermometer.Read(intel, whole) == 55, "Intel: so far below its limit");
        Made each = new Made { Cores = 2, Says = new Dictionary<string, long> { { "ioctl_read_msr " + 0x1A2, 98L << 16 }, { "ioctl_read_msr " + 0x19C + " @0", 0x80000000L | 40 << 16 }, { "ioctl_read_msr " + 0x19C + " @1", 0x80000000L | 30 << 16 } } };
        Ok(Thermometer.Read(intel, each) == 68, "an older Intel: the hottest core");
        each.Says["ioctl_read_msr " + 0x19C + " @1"] = 30 << 16;
        Ok(Thermometer.Read(intel, each) == 58 && Thermometer.Read(intel, new Made { Says = new Dictionary<string, long>() }) == -1, "a core that has no answer yet does not count");
        Ok(Thermometer.Read(new Silicon { Maker = "AuthenticAMD", Family = 0x15, Model = 0x65 }, new Made { Says = new Dictionary<string, long> { { "ioctl_read_smu " + 0xD8200CA4, 50L * 8 << 21 } } }) == 50
            && Thermometer.Read(new Silicon { Maker = "AuthenticAMD", Family = 0x15, Model = 2 }, new Made { Says = new Dictionary<string, long> { { "ioctl_read_miscctl 0 " + 0xA4, 41L * 8 << 21 } } }) == 41, "AMD before Ryzen: in two places");

        Func<string, bool, Probe> probe = (how, there) => { Environment.SetEnvironmentVariable(Variable, how); return new Probe(Me, false, Ryzen, () => there); };
        DateTime t = DateTime.UtcNow;
        int alone = Helpers();
        using (Probe p = probe("", true))
        {
            p.Want(false, false, t);
            Ok(p.State == Reach.Off && Helpers() == alone, "off: no helper");
            p.Want(true, false, t);
            Ok(Soon(() => p.Read(DateTime.UtcNow) != null, 8000) && p.State == Reach.On && p.Read(DateTime.UtcNow).Now == 52.5 && p.Read(DateTime.UtcNow).Part == Part.Processor, "on: the helper answers");
            Ok(p.Read(DateTime.UtcNow.AddMinutes(1)) == null, "what it said a minute ago is not now");
            p.Want(true, false, t.AddSeconds(30)); p.Want(true, false, t.AddSeconds(60));
            Ok(Helpers() == alone + 1, "one helper, however often it is wanted");
            p.Want(false, false, t);
            Ok(p.Read(DateTime.UtcNow) == null && Soon(() => Helpers() == alone, 4000), "off again: the helper ends");
        }
        using (Probe p = probe("", true))
        {
            p.Want(true, true, t); p.Want(true, true, t.AddMinutes(1));
            Ok(p.State == Reach.Off && Helpers() == alone, "while you play, Windows does not ask");
            p.Want(true, false, t.AddMinutes(2));
            Ok(Soon(() => p.State == Reach.On, 8000), "but afterwards");
            p.Want(false, false, t); p.Want(true, true, t.AddMinutes(3)); bool waits = p.State == Reach.Off;
            p.Again(); p.Want(true, true, t.AddMinutes(3));
            Ok(waits && Soon(() => p.State == Reach.On, 8000), "or at once, when you press the button");
        }
        Ok(Soon(() => Helpers() == alone, 4000), "Sys-Torming closes: the helper ends too");
        using (Probe p = probe("", false))
        {
            p.Want(true, false, t);
            Ok(p.State == Reach.NoDriver && Helpers() == alone, "no driver: Windows does not ask for nothing");
        }
        using (Probe p = probe("mute", true)) { p.Want(true, false, t); Ok(Soon(() => p.State == Reach.Failed, 8000) && Soon(() => Helpers() == alone, 3000), "a driver without an answer: said, and the helper ends"); }
        using (Probe p = probe("load", true)) { p.Want(true, false, t); Ok(Soon(() => p.State == Reach.Failed, 8000), "a driver that does not take the module"); }
        using (Probe p = probe("dies", true))
        {
            p.Want(true, false, t);
            Ok(Soon(() => p.State == Reach.Failed, 8000) && p.Read(DateTime.UtcNow) == null, "a helper that is closed by somebody");
            p.Want(true, false, t.AddMinutes(5));
            Ok(p.State == Reach.Failed, "it does not ask again by itself");
            Environment.SetEnvironmentVariable(Variable, "");
            p.Again(); p.Want(true, false, t.AddMinutes(5));
            Ok(Soon(() => p.State == Reach.On, 8000), "but when you say so");
        }
        Ok(Soon(() => Helpers() == alone, 4000), "nothing stays behind");
        using (Probe p = new Probe(Me, false, new Silicon { Maker = "Somebody" }, () => true)) { p.Want(true, false, t); Ok(p.State == Reach.Unknown && Helpers() == alone, "a processor nobody knows: no helper"); }
        using (Pawn d = new Pawn()) Ok(d.Open("Nothing") != null, "an ordinary user does not get to the driver (" + (Pawn.There() ? "it is installed here)" : "it is not installed here)"));

        string file = Path.Combine(Path.GetTempPath(), "sys-torming-test-" + Guid.NewGuid().ToString("N"), "settings.txt");
        new Settings { ReadCpu = true }.Save(file);
        Ok(Settings.Load(file).ReadCpu && !new Settings().ReadCpu, "off until you want it, and then remembered");
        Directory.Delete(Path.GetDirectoryName(file), true);
    }
}
