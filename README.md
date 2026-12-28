# Sys-Torming

**Your PC, under control.**

See how much electricity your PC uses right now, decide how much each app may take, put your game first, and delete apps with everything they leave behind. Free and open source, for Windows 10 and 11, by ATLAS-XV. **This is a beta.**

[Ελληνικά](README.el.md) · **[Get it with Com-Manding](https://github.com/ATLAS-XV/Com-Manding/releases/latest/download/Com-Manding-Setup.exe)** · [All releases](https://github.com/ATLAS-XV/Sys-Torming/releases)

![The Sys-Torming window: watts now, watts per part and per app, and the list of apps](pictures/main.png)

*The pictures show sample apps.*

> [!WARNING]
> **Read this before you use it.**
> - This is a **beta** and can contain mistakes. Keep copies of everything that matters to you.
> - **Deleting an app cannot be undone.** Its folders go too, with projects or files that you keep in them. Read the whole list before you choose Delete for good.
> - **Crash protection can close an app without asking.** What you did not save in it is lost. You can switch it off in Settings.
> - An app that you hold back can become slow, disconnect or report errors.
> - It comes **without any warranty, and you use it at your own risk**: see the [licence](LICENSE) and the [terms](src/terms.en.txt).

## What it does

**Watts and costs**
- Shows what the PC uses now in watts, and in kWh and money for today, this month and earlier
- Shows it per part and per app. What is an estimate is marked with ≈

**Temperatures**
- Shows how warm the graphics card and the disks are now, with the lowest and highest of the last 24 hours, 30 days or 12 months
- Keeps them for each session too: from switching the PC on until you switch it off, and for each game you play. When you close a game it tells you how warm things got
- The processor too, if you want: AMD and Intel. Windows does not tell its temperature, so this needs the free, open source driver [PawnIO](https://pawnio.eu), which you install yourself, and an administrator: Windows asks you each time Sys-Torming opens. It is off until you switch it on. While the free app [Core Temp](https://www.alcpu.com/CoreTemp/) runs, it works without either
- Some anti-cheat programs do not allow PawnIO, such as the one of [FACEIT](https://support.faceit.com/hc/en-us/articles/360014237259--Forbidden-driver-error-message-and-blocked-drivers)

![The Temperatures page: the lowest, highest and average of each part, hour by hour](pictures/heat.png)

**Limits for each app**
- Processor: an exact limit, from 1%
- RAM: from 100 MB. The app becomes slower, it does not lose data
- Internet: from 100 KB/s, or off. Connections that were already open need a restart of the app
- Graphics: Windows has no limit in percent. An app can let the others go first, or start on the power-saving card

**Priority**
- Choose an app and press PRIORITY. The others in the background make way. It remembers your choice
- Game mode does this by itself when you play. The game itself is never held back

**Uninstall manager**
- Deletes an app with its folders, settings, registry entries, services, scheduled tasks and shortcuts, also when the app resists
- Shows you the whole list first, and deletes nothing until you say so
- Leaves alone what Windows or other apps need. Security programs and drivers that it knows go only through their own uninstaller

![The list of what goes, before anything is deleted](pictures/delete.png)

**Crash protection**
- When an app fills the RAM until the PC is about to hang, Sys-Torming brakes it, and closes it if that is not enough
- It does not close Windows, or the security programs and drivers it knows. It closes a game only at the very last moment
- It cannot prevent every freeze, nor a blue screen or a restart caused by drivers, broken hardware, heat or power

It works together with [Ram-Ming](https://github.com/ATLAS-XV/Ram-Ming): while that runs, freeing RAM is left to it. Without Ram-Ming, Sys-Torming does it by itself.

## Good to know

- Watts of the screen, the board, the disks and the power supply are estimates. They get better with a plug meter, or when a laptop runs on battery for a few minutes. They are not fit for billing.
- So far it has been tried on two PCs: a laptop with Windows 11, an Intel processor and an NVIDIA card, and a desktop with Windows 10, an AMD Ryzen processor and a Radeon RX 470. On other hardware more of the watts can be estimates. Reports are welcome, above all about newer Radeon cards.
- With AMD, the watts of a Radeon card are read from its own driver. Many of these cards, such as the RX 470, tell only what the chip uses, without the memory and the fans on the card. The watts of a processor stay an estimate where Windows gives no reading, as on that desktop.
- Other apps and games can have their own rules about programs that act on them. Check those rules.
- It does nothing until you accept [its terms](src/terms.en.txt).

## Download

1. Download [Com-Manding-Setup.exe](https://github.com/ATLAS-XV/Com-Manding/releases/latest/download/Com-Manding-Setup.exe) and install it. [Com-Manding](https://github.com/ATLAS-XV/Com-Manding) is the launcher for all apps of ATLAS-XV.
2. In its window, press Install next to Sys-Torming. Its own installer opens after the download: choose Install there.
3. Press Open. From then on you find Sys-Torming in the Start menu too.

When a new version is out, Com-Manding shows an Update button.

**Only Sys-Torming, without Com-Manding:** take `Sys-Torming-Setup.exe` from [the newest release](https://github.com/ATLAS-XV/Sys-Torming/releases), double-click it and choose Install.

You need Windows 11, or Windows 10 version 1903 or later, on an ordinary 64-bit PC (Intel or AMD). It is installed for you only, in `%LOCALAPPDATA%\Programs\Sys-Torming`, and needs no administrator. Windows asks for one only when you delete an app that is installed for everyone, and for the temperature of the processor if you switch that on. Your settings stay when you update.

**To remove it**, open Windows Settings, Apps, Installed apps (Apps & features in Windows 10), and choose Uninstall next to Sys-Torming.

**Windows may warn you** that it does not know the app, because it has no paid signature. Do not just click the warning away. First check the file: [the release of Com-Manding](https://github.com/ATLAS-XV/Com-Manding/releases/latest) shows its SHA-256, and this PowerShell command shows the one of your file. For the files of Sys-Torming, look at [its own release](https://github.com/ATLAS-XV/Sys-Torming/releases).

```powershell
Get-FileHash "$HOME\Downloads\Com-Manding-Setup.exe"
```

If the two differ, delete the file. If they match and you trust this page, choose More info and Run anyway. On a PC with Smart App Control switched on, Windows may block it completely. Please leave that protection on.

**Without installing:** the release also has a zip. Extract it to a folder of its own, not in Downloads, and double-click `Sys-Torming.exe`. To remove that copy, switch off Start with Windows in its Settings, right-click its icon next to the clock, choose Quit, and delete its folder and `%LOCALAPPDATA%\Sys-Torming`.

## Build it yourself

You need nothing but Windows 10 or 11: the compiler is already part of it. Download this project, and in its folder run:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

`Sys-Torming.exe` appears next to this file. Add `-Setup` for the installer too. To build the tests as well, which act only on small fake programs that they start themselves:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1 -NoApp -Tests tests-out
.\tests-out\Tests.exe rules
```

The groups are `rules`, `wipe`, `hog`, `room`, `cpu`, `ram`, `net`, `late`, `low`, `first`, `crash`, `clean` and `sensors`. `cpu`, `first` and `crash` must run alone, and `net` and `late` download test data from speed.cloudflare.com, or from thinkbroadband.com when that refuses. `setup <Sys-Torming-Setup.exe>` tries the installer in a folder of its own. `traces [name]` shows what the Uninstall manager would list for the apps on this PC, and deletes nothing.

The installer knows `--quiet`: it installs or updates without a window, and shows one only when that does not work. Com-Manding starts it that way. `--en` and `--el` choose its language.

For trying things out, `--demo` shows made-up apps, `--settings <folder>` keeps the settings apart, `--only <folder>` touches no app outside that folder, and `--pc <folder>` gives the Uninstall manager a made-up PC in a folder.

| File | What it holds |
| --- | --- |
| `src/Core.cs` | The rules: what each program is, what may be done to it, and when it is time to step in |
| `src/Engine.cs` | Looks, decides and acts |
| `src/Native.cs`, `src/Energy.cs` | What is read from Windows and from the sensors |
| `src/Heat.cs` | Temperatures of the disks, and the history of all temperatures |
| `src/Cpu.cs`, `src/pawnio` | The temperature of the processor: the helper with administrator rights, and the modules it uses |
| `src/Hold.cs` | Limits and priorities, and lifting them again, also after a crash |
| `src/Remove.cs` | Finding and deleting what belongs to an app, and `Guard`: what is never deleted |
| `src/App.cs` | Start, the icon next to the clock, settings |
| `src/Shell.cs`, `src/Uninstall.cs`, `src/Window.xaml`, `src/Look.cs` | The window |
| `src/Setup.cs`, `src/Setup.xaml`, `src/Install.cs`, `src/Shortcut.cs` | The installer, which also removes it |

## Privacy

Sys-Torming makes no connection to the internet and sends nothing to anyone. The full text is in [privacy.en.txt](src/privacy.en.txt).

## Help

Found a mistake? Open an [issue](https://github.com/ATLAS-XV/Sys-Torming/issues). Everything there is public, so leave out anything you do not want others to see. For a security problem, see [SECURITY.md](SECURITY.md). This is a hobby project: an answer or a fix is not promised.

## Licence

[MIT](LICENSE), Copyright (c) 2026 ATLAS-XV. You may use, copy, change and share Sys-Torming if the notice stays with it. It comes as is, without warranty of any kind, and as far as the law allows, ATLAS-XV is not liable for damage that comes from using it, such as lost files or unsaved work.

The three modules in [src/pawnio](src/pawnio/README.md) are by namazso, under the LGPL 2.1 or later.

The licence covers the code, not the name Sys-Torming or its logo. If you publish a changed version, give it a name and an icon of its own: see [TRADEMARKS.md](TRADEMARKS.md).

The code was made with the help of AI tools. Sys-Torming is not from Microsoft, NVIDIA, AMD, Intel or GitHub and not approved by them. Windows is a trademark of Microsoft.
