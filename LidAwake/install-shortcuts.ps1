param(
    [switch]$DisableAutoStart
)

$ErrorActionPreference = "Stop"

$exePath = Join-Path $env:LOCALAPPDATA "LidAwake\LidAwake.exe"
$icoPath = Join-Path $env:LOCALAPPDATA "LidAwake\LidAwake-coffee.ico"
if (-not (Test-Path $exePath)) {
    throw "Installed binary not found: $exePath. Run build.ps1 first."
}

$shell = New-Object -ComObject WScript.Shell

$desktopLink = Join-Path ([Environment]::GetFolderPath("Desktop")) "LidAwake.lnk"
$startMenuLink = Join-Path ([Environment]::GetFolderPath("Programs")) "LidAwake.lnk"

foreach ($lnkPath in @($desktopLink, $startMenuLink)) {
    $sc = $shell.CreateShortcut($lnkPath)
    $sc.TargetPath = $exePath
    $sc.WorkingDirectory = Split-Path $exePath -Parent
    $sc.IconLocation = if (Test-Path $icoPath) { "$icoPath,0" } else { "$exePath,0" }
    $sc.Description = "LidAwake - 合盖熄屏不睡眠守护工具"
    $sc.Save()
    Write-Output "Shortcut created: $lnkPath"
}

# Flush Windows Explorer icon cache so desktop & start menu show the new icon immediately
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ShellNotify {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
"@
[ShellNotify]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (-not (Test-Path $runKey)) {
    New-Item -Path $runKey -Force | Out-Null
}

if ($DisableAutoStart) {
    Remove-ItemProperty -Path $runKey -Name "LidAwake" -ErrorAction SilentlyContinue
    Write-Output "AutoStart disabled."
} else {
    Set-ItemProperty -Path $runKey -Name "LidAwake" -Value "`"$exePath`" --startup" -Type String
    Write-Output "AutoStart enabled: `"$exePath`" --startup"
}
