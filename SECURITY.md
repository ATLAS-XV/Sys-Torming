# Security

Please do not write the details of a security problem in a public issue. If the [Security tab](https://github.com/ATLAS-XV/Sys-Torming/security) of this project shows **Report a vulnerability**, use that. If it does not, open an issue that says only that you found a security problem, without the details.

Only the newest version gets fixes. This is a hobby project, so there is no promised time for an answer.

Good to know:

- Sys-Torming and its installer run with your ordinary rights, refuse to run as administrator, and make no connection to the internet.
- There are two exceptions, and Windows asks you about each. To delete an app that is installed for everyone, Sys-Torming starts itself once more as a helper with administrator rights, after Windows has asked you. The helper gets one list, checks that it is the list you saw, checks every entry again against what must never be deleted, does the work and ends.
- The second one is off until you switch on Temperature of the processor. Each time Sys-Torming opens, it then starts itself once more as a helper with administrator rights, which stays until Sys-Torming ends. The helper (`src/Cpu.cs`) takes no orders: it is told only the name of the pipe it writes to, reads nothing from it, and does not lend its rights to whoever made it. It reads the temperature of the processor every two seconds through the driver [PawnIO](https://pawnio.eu), and writes that one number.
- Sys-Torming neither brings nor installs that driver. PawnIO lets in only administrators, and runs only modules signed by its maker. The three that the helper uses are in `src/pawnio`. They can also write some registers of the processor; the helper never calls that part. A way to make it do so is a security problem.
- Sys-Torming is installed in a folder of your own account, so a program that already runs under your account could change it before you say yes to Windows. That holds for every program installed this way. If you do not want to say yes each day, leave the temperature of the processor off.
- `Guard` in `src/Remove.cs` decides what may never be deleted. A way around it is a security problem: please report it.
- Both load Windows' own libraries only from the Windows folder. A `.config` file with the name of the program next to it (such as `Sys-Torming-Setup.exe.config`) is read by .NET itself before the program starts. If you find one in your Downloads folder, delete it before you install.
