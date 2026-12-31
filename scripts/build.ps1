[CmdletBinding()]
param(
    [string]$OutDir = "",
    [switch]$AppOnly
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcFile = Join-Path $repoRoot "src\CopilotVoiceKey.cs"
$installerSrc = Join-Path $repoRoot "src\Installer.cs"
$manifestFile = Join-Path $repoRoot "src\installer.manifest"
$iconFile = Join-Path $repoRoot "assets\CopilotVoiceKey.ico"
$logoPng = Join-Path $repoRoot "assets\CopilotVoiceKey.png"
$iconScript = Join-Path $PSScriptRoot "generate-icon.ps1"

if (-not (Test-Path $srcFile)) {
    throw "Source file not found: $srcFile"
}

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $repoRoot "bin"
}
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# Ensure application icon exists
if (-not (Test-Path $iconFile)) {
    if (Test-Path $iconScript) {
        & $iconScript -OutPath $iconFile
    }
}

$csc64 = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$csc32 = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"

if ([Environment]::Is64BitOperatingSystem -and (Test-Path $csc64)) {
    $csc = $csc64
    $platform = "x64"
} elseif (Test-Path $csc32) {
    $csc = $csc32
    $platform = "x86"
} else {
    throw "Windows built-in .NET Framework 4.x csc.exe was not found."
}

$outExe = Join-Path $OutDir "CopilotVoiceKey.exe"
Write-Host "Building CopilotVoiceKey.exe ($platform) with $csc ..."

$appArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:$platform",
    "/optimize+",
    "/out:$outExe"
)
if (Test-Path $iconFile) {
    $appArgs += "/win32icon:$iconFile"
}
$appArgs += $srcFile

& $csc @appArgs
if ($LASTEXITCODE -ne 0) {
    throw "CopilotVoiceKey.exe compilation failed with exit code $LASTEXITCODE."
}
Write-Host "Build succeeded: $outExe"

if (-not $AppOnly -and (Test-Path $installerSrc)) {
    $setupExe = Join-Path $OutDir "CopilotVoiceKey-Setup.exe"
    Write-Host "Building CopilotVoiceKey-Setup.exe ($platform) with embedded payload ..."

    $setupArgs = @(
        "/nologo",
        "/target:winexe",
        "/platform:$platform",
        "/optimize+",
        "/r:System.Windows.Forms.dll",
        "/r:System.Drawing.dll",
        "/r:System.Core.dll",
        "/r:System.Xml.dll",
        "/resource:$outExe,CopilotVoiceKey.exe",
        "/out:$setupExe"
    )
    if (Test-Path $iconFile) {
        $setupArgs += "/win32icon:$iconFile"
    }
    if (Test-Path $logoPng) {
        $setupArgs += "/resource:$logoPng,CopilotVoiceKey.png"
    }
    if (Test-Path $manifestFile) {
        $setupArgs += "/win32manifest:$manifestFile"
    }
    $setupArgs += $installerSrc

    & $csc @setupArgs
    if ($LASTEXITCODE -ne 0) {
        throw "CopilotVoiceKey-Setup.exe compilation failed with exit code $LASTEXITCODE."
    }
    Write-Host "Build succeeded: $setupExe"
}
