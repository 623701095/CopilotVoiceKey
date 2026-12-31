[CmdletBinding()]
param(
    [switch]$SkipSpeechPrivacy,
    [switch]$NoStartupTask
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $PSScriptRoot "build.ps1"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\CopilotVoiceKey"
$installedExe = Join-Path $installDir "CopilotVoiceKey.exe"
$installedSrc = Join-Path $installDir "CopilotVoiceKey.cs"

# 1. Stop any running instance so the binary is not locked.
Stop-Process -Name "CopilotVoiceKey" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 200

# 2. Build directly into the install directory using Windows built-in csc.exe.
& $buildScript -OutDir $installDir -AppOnly
Copy-Item -Path (Join-Path $repoRoot "src\CopilotVoiceKey.cs") -Destination $installedSrc -Force

# 3. Verify self-check (struct size, keyboard hook, COM UIA/Core Audio).
$proc = Start-Process -FilePath $installedExe -ArgumentList "--self-check" -Wait -PassThru
if ($proc.ExitCode -ne 0) {
    throw "CopilotVoiceKey self-check failed with exit code $($proc.ExitCode)."
}
Write-Host "Self-check passed."

# 4. Enable Windows Online Speech Recognition privacy setting (required by Win+H).
if (-not $SkipSpeechPrivacy) {
    $regPath = "HKCU:\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy"
    if (-not (Test-Path $regPath)) {
        New-Item -Path $regPath -Force | Out-Null
    }
    Set-ItemProperty -Path $regPath -Name "HasAccepted" -Type DWord -Value 1
    Write-Host "Enabled Windows Online Speech Recognition (OnlineSpeechPrivacy\HasAccepted = 1)."
}

# 5. Register silent logon Scheduled Task (no tray icon, no battery stop, no 72h timeout).
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $NoStartupTask) {
    $taskName = "CopilotVoiceKey"
    $action = New-ScheduledTaskAction -Execute $installedExe -WorkingDirectory $installDir
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
    $settings = New-ScheduledTaskSettingsSet `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit ([TimeSpan]::Zero) `
        -MultipleInstances IgnoreNew `
        -StartWhenAvailable

    if ($isAdmin) {
        $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Highest
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description "Remap physical Copilot key (Win+Shift+F23) to Windows Voice Typing (Win+H) with auto-close." -Force | Out-Null
        Start-ScheduledTask -TaskName $taskName
        Write-Host "Registered elevated logon task '$taskName' and started it."
    } else {
        $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description "Remap physical Copilot key (Win+Shift+F23) to Windows Voice Typing (Win+H) with auto-close." -Force | Out-Null
        Start-ScheduledTask -TaskName $taskName
        Write-Warning "Installed with standard user privileges. Re-run in an Administrator PowerShell if you also want the Copilot key to work inside elevated (Admin) windows."
    }
} else {
    Start-Process -FilePath $installedExe -WorkingDirectory $installDir
    Write-Host "Started CopilotVoiceKey without registering a startup task."
}

Write-Host ""
Write-Host "Done! Press your keyboard's Copilot key in any text box to start Windows Voice Typing."
