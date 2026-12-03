$ErrorActionPreference = "Stop"

$srcDir = $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Compiler not found: $csc"
}

# Stop running LidAwake gracefully if present
$running = Get-Process -Name "LidAwake" -ErrorAction SilentlyContinue
if ($running) {
    Write-Output "Stopping running LidAwake instance..."
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 400
}

# Generate multi-resolution .ico from IconFactory.cs
& "$srcDir\generate-icon.ps1" -OutIcon "$srcDir\LidAwake.ico"

$localOut = Join-Path $srcDir "LidAwake.exe"
$sources = @(
    "$srcDir\Program.cs",
    "$srcDir\ConfigStore.cs",
    "$srcDir\PowerManager.cs",
    "$srcDir\IconFactory.cs",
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
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Runtime.Serialization.dll",
    "/out:$localOut"
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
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
