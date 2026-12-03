param(
    [switch]$TestOnly
)

$ErrorActionPreference = "Stop"

$srcDir = $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Compiler not found: $csc"
}

$exeName = if ($TestOnly) { "LidAwake-Test.exe" } else { "LidAwake.exe" }
$procName = if ($TestOnly) { "LidAwake-Test" } else { "LidAwake" }

$running = Get-Process -Name $procName -ErrorAction SilentlyContinue
if ($running) {
    Write-Output "Stopping running $procName instance..."
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 400
}

& "$srcDir\generate-icon.ps1" -OutIcon "$srcDir\LidAwake.ico"

$localOut = Join-Path $srcDir $exeName
$sources = @(
    "$srcDir\Program.cs",
    "$srcDir\ConfigStore.cs",
    "$srcDir\PowerManager.cs",
    "$srcDir\IconFactory.cs",
    "$srcDir\BlackoutForm.cs",
    "$srcDir\StatusPopupForm.cs",
    "$srcDir\TrayAppContext.cs"
)

$cscArgs = @(
    "/nologo",
    "/codepage:65001",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32icon:$srcDir\LidAwake.ico",
    "/reference:System.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Management.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Runtime.Serialization.dll",
    "/out:$localOut"
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

if ($TestOnly) {
    $sizeKb = [math]::Round((Get-Item $localOut).Length / 1KB, 1)
    Write-Output "Test branch build ready (production untouched): $localOut ($sizeKb KB)"
    exit 0
}

$installDir = Join-Path $env:LOCALAPPDATA "LidAwake"
if (-not (Test-Path $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
}

$installedExe = Join-Path $installDir "LidAwake.exe"
$installedIco = Join-Path $installDir "LidAwake-coffee.ico"
Copy-Item -Path $localOut -Destination $installedExe -Force
Copy-Item -Path "$srcDir\LidAwake.ico" -Destination $installedIco -Force

$sizeKb = [math]::Round((Get-Item $installedExe).Length / 1KB, 1)
Write-Output "Built successfully: $installedExe ($sizeKb KB)"
