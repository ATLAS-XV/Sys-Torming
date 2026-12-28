# Modules of PawnIO

Sys-Torming reads the temperature of the processor through the free driver [PawnIO](https://pawnio.eu), which you install yourself. The driver runs only small modules signed by its maker. The three that Sys-Torming needs are here, unchanged, from [PawnIO.Modules 0.2.12](https://github.com/namazso/PawnIO.Modules/releases/tag/0.2.12), and are a part of `Sys-Torming.exe`:

| Module | For |
|---|---|
| `AMDFamily17.bin` | AMD Ryzen and newer |
| `AMDFamily10.bin` | AMD before Ryzen |
| `IntelMSR.bin` | Intel |

Copyright (C) 2025 namazso. They are under the GNU Lesser General Public License, version 2.1 or later ([COPYING](COPYING)), not under the licence of Sys-Torming. Their source is next to them (`.p`); what it includes and how it is built is in the repository above, at the tag `0.2.12`.

Sys-Torming uses them only to read: `ioctl_read_smn`, `ioctl_read_smu`, `ioctl_read_miscctl` and `ioctl_read_msr`, in [src/Cpu.cs](../Cpu.cs).
