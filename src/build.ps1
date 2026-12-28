# Builds Sys-Torming with the compiler that ships with Windows. ASCII only: PowerShell 5.1 reads this file as ANSI.
#   -Setup  also builds the installer, Sys-Torming-Setup.exe      -To <folder>  puts them there instead
#   -Tests <folder>  also builds the tests there                -NoApp  tests only
#   -Sign <thumbprint>  signs both with your code-signing certificate (Cert:\CurrentUser\My), with a time stamp
param([string]$Tests, [string]$To, [switch]$NoApp, [switch]$Setup, $Sign, [string]$Stamp = 'http://timestamp.digicert.com')
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$net\csc.exe"
$common = '/nologo', '/optimize+', '/platform:x64', '/codepage:65001', '/utf8output', '/warn:4', '/highentropyva+'
$lib = 'Core.cs', 'Native.cs', 'Energy.cs', 'Heat.cs', 'Cpu.cs', 'Hold.cs' | ForEach-Object { Join-Path $src $_ }
$ico = Join-Path $src 'app.ico'   # drawn by make-icon.ps1

function Add-Sign([string]$file) {
    if (-not $Sign) { return }
    $c = if ($Sign -is [string]) { Get-Item -LiteralPath "Cert:\CurrentUser\My\$Sign" } else { $Sign }
    $more = @{}
    if ($Stamp) { $more.TimestampServer = $Stamp }
    $r = Set-AuthenticodeSignature -LiteralPath $file -Certificate $c -HashAlgorithm SHA256 -IncludeChain All @more
    if (-not $r.SignerCertificate) { throw "signing failed: $($r.StatusMessage)" }
    "signed $(Split-Path $file -Leaf)"
}

if (-not $NoApp) {
    $out = Join-Path $(if ($To) { $To } else { Split-Path $src }) 'Sys-Torming.exe'
    $wpf = 'PresentationCore', 'PresentationFramework', 'WindowsBase' | ForEach-Object { "/reference:$net\WPF\$_.dll" }
    $app = 'About.cs', 'Engine.cs', 'App.cs', 'Shell.cs', 'Uninstall.cs', 'Remove.cs', 'Shortcut.cs', 'Look.cs', 'Demo.cs' | ForEach-Object { Join-Path $src $_ }
    $texts = 'terms.en.txt', 'terms.el.txt', 'privacy.en.txt', 'privacy.el.txt' | ForEach-Object { "/resource:$src\$_,$_" }
    $modules = 'AMDFamily17.bin', 'AMDFamily10.bin', 'IntelMSR.bin' | ForEach-Object { "/resource:$src\pawnio\$_,$_" }
    & $csc $common /target:winexe "/out:$out" $wpf $texts $modules "/reference:$net\System.Xaml.dll" "/reference:$net\WPF\WindowsFormsIntegration.dll" "/win32icon:$ico" "/win32manifest:$src\app.manifest" "/resource:$src\Window.xaml,Window.xaml" "/resource:$src\home.txt,home.txt" "/resource:$ico,app.ico" $lib $app
    if ($LASTEXITCODE) { throw 'app build failed' }
    Add-Sign $out   # before it goes into the installer
    "built Sys-Torming.exe: $([math]::Round((Get-Item -LiteralPath $out).Length / 1KB)) KB"
    if ($Setup) {
        $sout = Join-Path (Split-Path $out) 'Sys-Torming-Setup.exe'
        $parts = 'About.cs', 'Setup.cs', 'Install.cs', 'Shortcut.cs', 'Look.cs', 'Engine.cs' | ForEach-Object { Join-Path $src $_ }
        & $csc $common /target:winexe "/out:$sout" $wpf "/reference:$net\System.Xaml.dll" "/resource:$out,Sys-Torming.exe" "/resource:$(Join-Path (Split-Path $src) 'LICENSE'),LICENSE" "/resource:$src\pawnio\README.md,MODULES" "/resource:$src\pawnio\COPYING,COPYING" "/resource:$src\home.txt,home.txt" "/resource:$src\Window.xaml,Window.xaml" "/resource:$src\Setup.xaml,Setup.xaml" "/resource:$ico,app.ico" "/win32icon:$ico" "/win32manifest:$src\app.manifest" $lib $parts
        if ($LASTEXITCODE) { throw 'installer build failed' }
        Add-Sign $sout
        "built Sys-Torming-Setup.exe: $([math]::Round((Get-Item -LiteralPath $sout).Length / 1KB)) KB"
    }
}
if ($Tests) {
    New-Item -ItemType Directory -Force $Tests | Out-Null
    & $csc $common /target:winexe "/out:$(Join-Path $Tests 'Fake.exe')" (Join-Path $src 'tests\Fake.cs')
    if ($LASTEXITCODE) { throw 'fake build failed' }
    & $csc $common /target:exe "/out:$(Join-Path $Tests 'Tests.exe')" $lib (Join-Path $src 'Install.cs') (Join-Path $src 'Shortcut.cs') (Join-Path $src 'Remove.cs') (Join-Path $src 'Engine.cs') (Join-Path $src 'tests\Tests.cs') (Join-Path $src 'tests\Wiping.cs') (Join-Path $src 'tests\Asking.cs') (Join-Path $src 'tests\Placing.cs')
    if ($LASTEXITCODE) { throw 'tests build failed' }
    'built tests'
}
