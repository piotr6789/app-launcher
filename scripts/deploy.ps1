<#
.SYNOPSIS
  Installs the current checkout as the running AppLauncher: publish, swap, restart, verify, prune.

.DESCRIPTION
  A desktop app cannot be dockerized, so this is the counterpart of the deploy scripts of the other
  apps. Every build lives in its own folder under <InstallRoot>\versions\<version>; <InstallRoot>\current
  is a junction to the active one, so a swap is a single quick step and a rollback is the same step
  backwards.

    1. publish into versions\<version> (skipped when that version already exists)
    2. stop the running launcher (the containers it started keep running; the launcher holds no state)
    3. point `current` at the new version
    4. start it through the scheduled task "AppLauncher" (runs in the logged-on user's session, because
       the runner itself runs there)
    5. check that it stays alive; if not, restore the previous version and exit 1
    6. delete old versions, keeping the newest $Keep and always the current and the previous one

.PARAMETER NoLaunch
  Do everything except starting the launcher (used to test the swap and the pruning).

.PARAMETER Shortcuts
  Create the "App Launcher" shortcuts (desktop and Start menu) even when they were created before.
  Without it they are created once, on the first deployment, so a shortcut the user deleted stays deleted.

.PARAMETER NoShortcuts
  Never touch shortcuts (used by tests).
#>
[CmdletBinding()]
param(
    [string]$Version,
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'AppLauncher'),
    [int]$Keep = 3,
    [int]$SmokeSeconds = 10,
    [switch]$NoLaunch,
    [switch]$Shortcuts,
    [switch]$NoShortcuts,
    [string]$DesktopFolder = [Environment]::GetFolderPath('Desktop'),
    [string]$StartMenuFolder = [Environment]::GetFolderPath('Programs')
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$versions = Join-Path $InstallRoot 'versions'
$link = Join-Path $InstallRoot 'current'
$statePath = Join-Path $InstallRoot 'state.json'
$taskName = 'AppLauncher'

function Write-Log([string]$Message) { Write-Host "[deploy] $Message" }

function Get-Version {
    if ($Version) { return $Version }
    $sha = git -C $repo rev-parse --short=12 HEAD
    if ($LASTEXITCODE -ne 0 -or -not $sha) { throw 'Cannot determine the version; pass -Version' }
    return $sha.Trim()
}

# state.json: the active version, the one before it, and the deployment history (newest first).
function Get-State {
    if (Test-Path $statePath) { return Get-Content $statePath -Raw | ConvertFrom-Json }
    return [pscustomobject]@{ current = $null; previous = $null; history = @() }
}

function Save-State($Current, $Previous, [string[]]$History) {
    [pscustomobject]@{ current = $Current; previous = $Previous; history = @($History) } |
        ConvertTo-Json | Set-Content $statePath -Encoding utf8
}

function Get-RunningLaunchers {
    @(Get-Process -Name AppLauncher -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($InstallRoot, [StringComparison]::OrdinalIgnoreCase) })
}

function Stop-Launcher {
    foreach ($process in Get-RunningLaunchers) {
        Write-Log "stopping launcher (pid $($process.Id))"
        Stop-Process -Id $process.Id -Force
        [void]$process.WaitForExit(15000)
    }
}

function Set-Current([string]$Name) {
    if (Test-Path $link) { [IO.Directory]::Delete($link) } # removes only the junction, never the target
    New-Item -ItemType Junction -Path $link -Target (Join-Path $versions $Name) | Out-Null
}

function Start-Launcher {
    $exe = Join-Path $link 'AppLauncher.exe'
    $action = New-ScheduledTaskAction -Execute $exe -Argument '--minimized' -WorkingDirectory $link
    $existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    if (-not $existing) {
        $user = "$env:USERDOMAIN\$env:USERNAME"
        $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive
        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
        Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings `
            -Description 'Starts App Launcher in the user session (used by the deploy pipeline)' | Out-Null
        Write-Log "registered scheduled task $taskName"
    } else {
        Set-ScheduledTask -TaskName $taskName -Action $action | Out-Null # always the current install root
    }
    Start-ScheduledTask -TaskName $taskName
}

function Wait-Alive {
    for ($second = 0; $second -lt $SmokeSeconds; $second++) {
        Start-Sleep -Seconds 1
        if ((Get-RunningLaunchers).Count -eq 0 -and $second -ge 2) { return $false }
    }
    return (Get-RunningLaunchers).Count -gt 0
}

# The shortcuts point at the `current` junction, so they keep working across updates; the icon comes
# from the executable itself.
function Ensure-Shortcuts {
    $marker = Join-Path $InstallRoot 'shortcuts.created'
    if ($NoShortcuts -or ((Test-Path $marker) -and -not $Shortcuts)) { return }
    $shell = New-Object -ComObject WScript.Shell
    $exe = Join-Path $link 'AppLauncher.exe'
    foreach ($folder in $DesktopFolder, $StartMenuFolder) {
        if (-not $folder -or -not (Test-Path $folder)) { continue }
        $shortcut = $shell.CreateShortcut((Join-Path $folder 'App Launcher.lnk'))
        $shortcut.TargetPath = $exe
        $shortcut.WorkingDirectory = $link
        $shortcut.IconLocation = "$exe,0"
        $shortcut.Description = 'Start and stop Dockerised apps, their monitoring and Docker with one switch each'
        $shortcut.Save()
        Write-Log "shortcut written to $folder"
    }
    Set-Content $marker (Get-Date -Format o) -Encoding utf8
}

function Remove-OldVersions([string]$Current, [string]$Previous, [string[]]$History) {
    Get-ChildItem $versions -Directory -Filter '.staging-*' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
    $keepNames = @($Current, $Previous) + @($History | Select-Object -First $Keep) | Where-Object { $_ }
    foreach ($directory in Get-ChildItem $versions -Directory) {
        if ($keepNames -contains $directory.Name) { continue }
        Write-Log "removing old version $($directory.Name)"
        Remove-Item $directory.FullName -Recurse -Force
    }
}

# ---- main ------------------------------------------------------------------------------------
$new = Get-Version
New-Item -ItemType Directory -Force $versions | Out-Null
$state = Get-State
$target = Join-Path $versions $new

if (Test-Path $target) {
    Write-Log "version $new is already built, reusing it"
} else {
    $staging = Join-Path $versions ".staging-$new"
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    Write-Log "publishing $new"
    dotnet publish (Join-Path $repo 'src\AppLauncher.App\AppLauncher.App.csproj') -c Release -r win-x64 --self-contained false `
        -p:InformationalVersion=$new -o $staging --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE); the running version is untouched" }
    foreach ($required in 'AppLauncher.exe', 'catalog\apps.default.json') {
        if (-not (Test-Path (Join-Path $staging $required))) { throw "published build lacks $required" }
    }
    Move-Item $staging $target
}

$previous = if ($state.current -and $state.current -ne $new) { $state.current } else { $state.previous }
$history = @($new) + @($state.history | Where-Object { $_ -and $_ -ne $new })
Stop-Launcher
Set-Current $new
Save-State -Current $new -Previous $previous -History $history
Write-Log "current is now $new (previous: $(if ($previous) { $previous } else { 'none' }))"

if (-not $NoLaunch) {
    Start-Launcher
    if (-not (Wait-Alive)) {
        Write-Log "FAILED: $new did not stay running"
        Stop-Launcher
        if ($previous -and (Test-Path (Join-Path $versions $previous))) {
            Write-Log "rolling back to $previous"
            Set-Current $previous
            Save-State -Current $previous -Previous $null -History @($history | Where-Object { $_ -ne $new })
            Start-Launcher
            Remove-Item $target -Recurse -Force
        }
        exit 1
    }
    Write-Log "launcher $new is running"
}

Ensure-Shortcuts
Remove-OldVersions -Current $new -Previous $previous -History $history
Write-Log "deployed $new"
