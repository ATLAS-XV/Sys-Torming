# Security

Please do not write the details of a security problem in a public issue. If the [Security tab](https://github.com/ATLAS-XV/Sys-Torming/security) of this project shows **Report a vulnerability**, use that. If it does not, open an issue that says only that you found a security problem, without the details.

Only the newest version gets fixes. This is a hobby project, so there is no promised time for an answer.

Good to know:

- Sys-Torming and its installer run with your ordinary rights, refuse to run as administrator, and make no connection to the internet.
- There is one exception. To delete an app that is installed for everyone, Sys-Torming starts itself once more as a helper with administrator rights, after Windows has asked you. The helper gets one list, checks that it is the list you saw, checks every entry again against what must never be deleted, does the work and ends.
- `Guard` in `src/Remove.cs` decides what may never be deleted. A way around it is a security problem: please report it.
- Both load Windows' own libraries only from the Windows folder. A `.config` file with the name of the program next to it (such as `Sys-Torming-Setup.exe.config`) is read by .NET itself before the program starts. If you find one in your Downloads folder, delete it before you install.
