<#
  Installs Sorted for real, for the current user only, and removes it again. Run it after build.ps1 -Setup.
  It stops before changing anything if Sorted is already installed or open.
#>
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'

$Setup = (Resolve-Path $Setup).Path
$app = "$env:LOCALAPPDATA\Programs\Sorted"
$data = "$env:LOCALAPPDATA\Sorted"
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Sorted.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Sorted.lnk'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0C2D1B-5E0B-4B53-9C7A-3D1E8A42F7C5}_is1'

function Assert-That([bool]$Condition, [string]$What) { if (-not $Condition) { throw "FAILED: $What" }; "ok    $What" }
function Invoke-Quietly([string]$File) { (Start-Process $File '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait).ExitCode }
# The daily check's own two files go away with it, on purpose
function Get-Settings { if (Test-Path $data) { (Get-ChildItem $data -Recurse -File | Where-Object Name -notin 'told.txt', 'notification.png' | Get-FileHash | ForEach-Object { "$($_.Path) $($_.Hash)" }) -join "`n" } }

if ((Test-Path $app) -or (Test-Path $entry)) { throw 'Sorted is already installed here. Uninstall it first.' }
if (Get-Process Sorted -ErrorAction SilentlyContinue) { throw 'Sorted is open. Close it first.' }

# Something to lose, on a PC where Sorted never ran
$made = -not (Test-Path $data)
if ($made) { New-Item -ItemType Directory $data | Out-Null; Set-Content "$data\sorted.xml" '<sorted/>' }
$before = Get-Settings
$hadDesktop = Test-Path $desktop

try {
    Assert-That ((Invoke-Quietly $Setup) -eq 0) 'installs without asking for admin rights'
    $built = Join-Path (Split-Path $Setup) 'Sorted.exe'
    Assert-That ((Get-FileHash "$app\Sorted.exe").Hash -eq (Get-FileHash $built).Hash) 'installs the program that was built'
    Assert-That (Test-Path "$app\Microsoft.Management.Deployment.winmd") 'installs the winget description next to it'
    Assert-That ((New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath -eq "$app\Sorted.exe") 'adds a Start menu shortcut'
    Assert-That ((Test-Path $desktop) -eq $hadDesktop) 'adds no desktop shortcut unless asked'
    $shown = Get-ItemProperty $entry
    $version = (Get-Item $built).VersionInfo.ProductVersion
    Assert-That ($shown.DisplayName -eq 'Sorted' -and $shown.DisplayVersion -eq $version) "is listed in Windows as Sorted $version"

    Assert-That ((Invoke-Quietly $Setup) -eq 0) 'installs over itself'

    # What the open window holds
    $mutex = New-Object Threading.Mutex($true, 'Local\Sorted.Running')
    try {
        Assert-That ((Invoke-Quietly $Setup) -ne 0) 'refuses to install while Sorted is open'
        Assert-That ((Invoke-Quietly "$app\unins000.exe") -ne 0 -and (Test-Path "$app\Sorted.exe")) 'refuses to uninstall while Sorted is open'
    } finally { $mutex.Dispose() }

    # "Update now": the installer starts while Sorted is still open, waits for it, and opens the new one
    if ($env:CI) {
        # "Check daily and notify me": switched on in the settings, so opening Sorted has to arrange it with Windows
        New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Sorted" | Out-Null
        [IO.File]::WriteAllText("$env:LOCALAPPDATA\Sorted\sorted.xml", '<sorted><settings checkDaily="on" /></sorted>')
        $daily = "Sorted Daily $([Security.Principal.WindowsIdentity]::GetCurrent().User.Value)"
        $check = Start-Process "$app\Sorted.exe" '--daily' -PassThru; $check.WaitForExit(120000) | Out-Null
        Assert-That ($check.ExitCode -eq 0 -and (Test-Path "$env:LOCALAPPDATA\Sorted\told.txt")) "looks for updates without a window (found $(@(Get-Content "$env:LOCALAPPDATA\Sorted\told.txt").Count))"
        $open = Start-Process "$app\Sorted.exe" -PassThru; Start-Sleep 3
        $update = Start-Process $Setup '/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/UPDATE' -PassThru; Start-Sleep 3
        Assert-That ((Get-ScheduledTask $daily).Actions[0].Arguments -eq '--daily') 'will look once a day'
        Assert-That (-not $update.HasExited -and -not $open.HasExited) 'an update waits for Sorted to close'
        $open.CloseMainWindow() | Out-Null
        Assert-That ($update.WaitForExit(60000) -and $update.ExitCode -eq 0) 'then installs'
        for ($i = 0; $i -lt 100 -and -not ($new = Get-CimInstance Win32_Process -Filter "Name='Sorted.exe'"); $i++) { Start-Sleep -Milliseconds 100 }
        Assert-That ($new.CommandLine -like '*--updated*' -and $new.ExecutablePath -eq "$app\Sorted.exe") 'and opens the new one'
        Start-Sleep 3; (Get-Process -Id $new.ProcessId).CloseMainWindow() | Out-Null
        Wait-Process -Id $new.ProcessId -Timeout 30 -ErrorAction SilentlyContinue
        $before = Get-Settings # it was really open, so it may have saved something
    }

    Assert-That ((Invoke-Quietly "$app\unins000.exe") -eq 0) 'uninstalls'
    if ($env:CI) { Assert-That (-not (Get-ScheduledTask $daily -ErrorAction SilentlyContinue) -and -not (Test-Path 'HKCU:\Software\Classes\sorted-updates')) 'no longer looks once a day' }
    # The uninstaller removes itself a moment after it ends
    for ($i = 0; $i -lt 50 -and (Test-Path $app); $i++) { Start-Sleep -Milliseconds 100 }
    Assert-That (-not (Test-Path $app) -and -not (Test-Path $shortcut) -and -not (Test-Path $entry)) 'leaves nothing behind'
    Assert-That ((Get-Settings) -eq $before) 'keeps settings and history'
} finally {
    if (Test-Path "$app\unins000.exe") { Invoke-Quietly "$app\unins000.exe" | Out-Null }
    if ($made) { Remove-Item $data -Recurse -Force }
}
'The installer works.'
