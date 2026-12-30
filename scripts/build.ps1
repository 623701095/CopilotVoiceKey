[CmdletBinding()]
param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcFile = Join-Path $repoRoot "src\CopilotVoiceKey.cs"
if (-not (Test-Path $srcFile)) {
    throw "Source file not found: $srcFile"
}

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $repoRoot "bin"
}
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$outExe = Join-Path $OutDir "CopilotVoiceKey.exe"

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

Write-Host "Building CopilotVoiceKey.exe ($platform) with $csc ..."
& $csc /nologo /target:winexe /platform:$platform /optimize+ /out:$outExe $srcFile
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}

Write-Host "Build succeeded: $outExe"
