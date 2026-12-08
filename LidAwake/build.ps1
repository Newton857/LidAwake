param(
    [switch]$TestOnly
)

$ErrorActionPreference = "Stop"

$srcDir = $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Compiler not found: $csc"
}

# Ensure Microsoft.Web.WebView2 managed + native x64 DLLs are cached locally
$wv2Version = "1.0.4370.26"
$wv2Dir = Join-Path $srcDir "deps\webview2\$wv2Version"
$wv2CoreDll = Join-Path $wv2Dir "Microsoft.Web.WebView2.Core.dll"
$wv2WinFormsDll = Join-Path $wv2Dir "Microsoft.Web.WebView2.WinForms.dll"
$wv2LoaderDll = Join-Path $wv2Dir "WebView2Loader.dll"

if (-not ((Test-Path $wv2CoreDll) -and (Test-Path $wv2WinFormsDll) -and (Test-Path $wv2LoaderDll))) {
    Write-Output "Downloading Microsoft.Web.WebView2 $wv2Version from NuGet..."
    New-Item -ItemType Directory -Path $wv2Dir -Force | Out-Null
    $nupkgPath = Join-Path $wv2Dir "webview2.nupkg"
    $extractDir = Join-Path $wv2Dir "_extract"
    $nupkgUrl = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$wv2Version/microsoft.web.webview2.$wv2Version.nupkg"
    Invoke-WebRequest -Uri $nupkgUrl -OutFile $nupkgPath -UseBasicParsing

    if (Test-Path $extractDir) {
        Remove-Item -Path $extractDir -Recurse -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkgPath, $extractDir)

    $coreSrc = Join-Path $extractDir "lib\net462\Microsoft.Web.WebView2.Core.dll"
    $wfSrc = Join-Path $extractDir "lib\net462\Microsoft.Web.WebView2.WinForms.dll"
    $loaderSrc = Join-Path $extractDir "runtimes\win-x64\native\WebView2Loader.dll"
    if (-not (Test-Path $coreSrc)) {
        $coreSrc = Join-Path $extractDir "lib\net45\Microsoft.Web.WebView2.Core.dll"
        $wfSrc = Join-Path $extractDir "lib\net45\Microsoft.Web.WebView2.WinForms.dll"
    }

    Copy-Item -Path $coreSrc -Destination $wv2CoreDll -Force
    Copy-Item -Path $wfSrc -Destination $wv2WinFormsDll -Force
    Copy-Item -Path $loaderSrc -Destination $wv2LoaderDll -Force

    Remove-Item -Path $extractDir -Recurse -Force
    Remove-Item -Path $nupkgPath -Force
    Write-Output "Cached WebView2 $wv2Version DLLs in $wv2Dir"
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
    "$srcDir\BackdropCapture.cs",
    "$srcDir\BlackoutForm.cs",
    "$srcDir\StatusPopupForm.cs",
    "$srcDir\LiquidGlassPopupForm.cs",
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
    "/reference:System.Web.Extensions.dll",
    "/reference:$wv2CoreDll",
    "/reference:$wv2WinFormsDll",
    "/out:$localOut"
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

# Place WebView2 DLLs alongside local executable for direct launch
Copy-Item -Path $wv2CoreDll -Destination (Join-Path $srcDir "Microsoft.Web.WebView2.Core.dll") -Force
Copy-Item -Path $wv2WinFormsDll -Destination (Join-Path $srcDir "Microsoft.Web.WebView2.WinForms.dll") -Force
Copy-Item -Path $wv2LoaderDll -Destination (Join-Path $srcDir "WebView2Loader.dll") -Force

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
Copy-Item -Path $wv2CoreDll -Destination (Join-Path $installDir "Microsoft.Web.WebView2.Core.dll") -Force
Copy-Item -Path $wv2WinFormsDll -Destination (Join-Path $installDir "Microsoft.Web.WebView2.WinForms.dll") -Force
Copy-Item -Path $wv2LoaderDll -Destination (Join-Path $installDir "WebView2Loader.dll") -Force

$installedUiDir = Join-Path $installDir "ui"
if (Test-Path "$srcDir\ui") {
    if (-not (Test-Path $installedUiDir)) {
        New-Item -ItemType Directory -Path $installedUiDir -Force | Out-Null
    }
    Copy-Item -Path "$srcDir\ui\*" -Destination $installedUiDir -Recurse -Force
}

$sizeKb = [math]::Round((Get-Item $installedExe).Length / 1KB, 1)
Write-Output "Built successfully: $installedExe ($sizeKb KB)"
