[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$taskName = "CopilotVoiceKey"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\CopilotVoiceKey"

Write-Host "Stopping CopilotVoiceKey process..."
Stop-Process -Name "CopilotVoiceKey" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

Write-Host "Removing Scheduled Task '$taskName'..."
Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue

if (Test-Path $installDir) {
    Write-Host "Removing install directory '$installDir'..."
    Remove-Item -Path $installDir -Recurse -Force
}

Write-Host "CopilotVoiceKey has been completely uninstalled."
