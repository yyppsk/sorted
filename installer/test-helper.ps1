<#
  Tries "Ask for permission only once" for real: sets the helper up, updates an app through it, and takes it away again.
  Run it as admin on a PC you can throw away, such as GitHub's. It installs an old PuTTY to have something to update, and an
  old LocalSend, whose entry in the Share menu belongs to the account and not to the PC.
#>
param([Parameter(Mandatory)][string]$Program, [string]$Answer)
$ErrorActionPreference = 'Stop'
$Program = (Resolve-Path $Program).Path
$folder = "$env:ProgramFiles\Sorted Helper"
$user = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$task = "Sorted Helper $user"

# Sorted's own classes, called the way the window calls them
$sorted = [Reflection.Assembly]::LoadFrom($Program)
function Get-Ready { $sorted.GetType('Sorted.Quiet').GetProperty('Ready').GetValue($null) }

function Get-LocalSend { (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -like 'LocalSend*').DisplayVersion }
function Get-Share { (Get-AppxPackage LocalSend.App).Version }

# The second half, started below without admin rights
if ($Answer) {
    $say = New-Object Collections.Generic.List[string]
    try {
        $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
        $say.Add("admin=$admin"); $say.Add("ready=$(Get-Ready)")
        foreach ($try in "$folder\new.txt", "$folder\Temp\new.txt", "$folder\Sorted.exe") {
            try { [IO.File]::OpenWrite($try).Dispose(); $say.Add("wrote $try") } catch { $say.Add('kept out') }
        }
        cmd /c "schtasks /change /tn `"$task`" /tr calc.exe >nul 2>&1"; $say.Add("change task=$LASTEXITCODE")
        $helper = $sorted.GetType('Sorted.Helper').GetMethod('LaunchQuietly').Invoke($null, @($false))
        $lines = New-Object Collections.Generic.List[string]
        $heard = [Action[string]] { param($line) $lines.Add($line) }
        $say.Add("bad id=$($helper.Upgrade('--all', $heard))")
        $code = $helper.Upgrade('PuTTY.PuTTY', $heard)
        $say.Add("update=$code"); $lines | ForEach-Object { $say.Add("  $_") }
        $parts = $sorted.GetType('Sorted.AccountParts'); $before = $parts.GetMethod('Look').Invoke($null, @())
        $say.Add("share before=$(Get-Share)"); $lines.Clear()
        # Lets go of a real download, from another thread like the window does. It's slow here, so there's time to
        Add-Type 'public static class Later { public static void Skip(object helper) { System.Threading.Tasks.Task.Run(() => { System.Threading.Thread.Sleep(2000); helper.GetType().GetMethod("Skip").Invoke(helper, null); }); } }'
        $say.Add("can skip=$($helper.CanSkip)"); [Later]::Skip($helper); $time = [Diagnostics.Stopwatch]::StartNew()
        $say.Add("skip update=$($helper.Upgrade('LocalSend.LocalSend', $heard)) after $([int]$time.Elapsed.TotalSeconds) s"); $lines | ForEach-Object { $say.Add("  $_") }
        $say.Add("skip left=$(Get-LocalSend)"); Start-Sleep 5
        $busy = @(Get-CimInstance -Namespace root/Microsoft/Windows/DeliveryOptimization -ClassName MSFT_DeliveryOptimizationFile | Where-Object { $_.PredefinedCallerApplication -eq 'Windows Package Manager' -and $_.Status -eq 0 })
        $busy | ForEach-Object { $say.Add("  still busy: $($_.TotalBytesDownloaded) of $($_.FileSize) $($_.SourceURL)") }
        $say.Add("skip still downloading=$($busy.Count)"); $lines.Clear()
        $say.Add("share update=$($helper.Upgrade('LocalSend.LocalSend', $heard))"); $lines | ForEach-Object { $say.Add("  $_") }
        Start-Sleep 20 # its installer tries in the background, so give it every chance
        $say.Add("share left=$(Get-Share)")
        $parts.GetMethod('Finish').Invoke($null, @(,$before)); $say.Add("share after=$(Get-Share)")
        $say.Add("share file=$(($parts.GetMethod('Look').Invoke($null, @()) | Where-Object Name -eq 'LocalSend.App').FileVersion)")
        $helper.Dispose()
    } catch { $say.Add("error=$($_.Exception.ToString())") }
    [IO.File]::WriteAllLines("$Answer.part", $say); Move-Item "$Answer.part" $Answer
    return
}

if (-not $env:CI) { throw 'This installs things for everyone on the PC. Set CI=1 if you really want that here.' }
if ((Test-Path $folder) -or (Get-Ready)) { throw 'The helper is already set up here.' }
function Assert-That([bool]$Condition, [string]$What) { if (-not $Condition) { throw "FAILED: $What" }; "ok    $What" }
function Get-PuTTY { (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -like 'PuTTY release*').DisplayVersion }

winget --version
winget install --id PuTTY.PuTTY --version 0.81.0.0 --exact --source winget --scope machine --silent --accept-package-agreements --accept-source-agreements --disable-interactivity
winget install --id LocalSend.LocalSend --version 1.18.2 --exact --source winget --scope machine --silent --accept-package-agreements --accept-source-agreements --disable-interactivity
# LocalSend's installer adds its part in the background, after it has finished itself
for ($i = 0; $i -lt 60 -and -not (Get-Share); $i++) { Start-Sleep 1 }
if (-not (Get-Share)) { Add-AppxPackage "$env:ProgramFiles\LocalSend\localsend_msix_helper.msix" -ExternalLocation "$env:ProgramFiles\LocalSend" }
$old = Get-PuTTY; $share = Get-Share
Assert-That ([bool]$old) "has an old PuTTY to update ($old)"
Assert-That ([bool]$share) "has an old LocalSend in the Share menu ($share)"

Assert-That ((Start-Process $Program '--allow-helper', 'S-1-5-21-1)(A;;FA;;;WD' -PassThru -Wait).ExitCode -eq 2 -and -not (Test-Path $folder)) 'refuses a user that is not one'
Assert-That ((Start-Process $Program '--allow-helper', $user -PassThru -Wait).ExitCode -eq 0) 'is set up'
Assert-That (Get-Ready) 'is found by the window'
$rights = (Get-Acl $folder).Sddl; "      $rights"
Assert-That ($rights.StartsWith('O:BAG:') -and $rights.Contains('D:P') -and -not ($rights -match '\(A;[^;]*;(?!0x1200a9)[^;]*;;;(BU|WD|AU|IU|S-1-5-21-[^)]*)\)')) 'only administrators can change its folder'
Assert-That (-not ((Get-Acl "$folder\Temp").Sddl -match ';;;(BU|WD|AU|IU|S-1-5-21-[^)]*)\)')) 'its temporary files are out of reach'
$info = Get-ScheduledTask $task
Assert-That ($info.Principal.UserId -eq 'SYSTEM' -and -not $info.Triggers) 'runs as the system, and never by itself'

# At GitHub's speed there would be no time to skip anything
$slow = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization'
New-Item $slow -Force | Out-Null; foreach ($name in 'DOMaxForegroundDownloadBandwidth', 'DOMaxBackgroundDownloadBandwidth') { Set-ItemProperty $slow $name 1000 -Type DWord }
Restart-Service DoSvc -Force
$answer = Join-Path $env:RUNNER_TEMP 'helper.txt'
runas /trustlevel:0x20000 "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \`"$PSCommandPath\`" -Program \`"$Program\`" -Answer \`"$answer\`""
for ($i = 0; $i -lt 300 -and -not (Test-Path $answer); $i++) { Start-Sleep 1 }
$said = Get-Content $answer; $said | ForEach-Object { "      $_" }; "      the task's last result: $((Get-ScheduledTaskInfo $task).LastTaskResult)"
Assert-That ($said -contains 'admin=False' -and $said -contains 'ready=True') 'can be used without admin rights'
Assert-That (@($said -eq 'kept out').Count -eq 3 -and $said -notcontains 'change task=0') 'cannot be changed without admin rights'
Assert-That ($said -contains 'bad id=-1') 'refuses anything but an app'
Assert-That ($said -contains 'update=0' -and (Get-PuTTY) -ne $old) "updates an app for everyone, without asking ($old to $(Get-PuTTY))"
Assert-That ($said -contains 'can skip=True' -and ($said -match '^skip update=-5 ') -and $said -contains 'skip left=1.18.2') 'lets go of an app that is downloading, and leaves it as it was'
Assert-That ($said -contains 'skip still downloading=0') 'and Windows stops the download too'
Assert-That ($said -contains 'share update=0' -and $said -contains "share left=$share") 'an installer without a user leaves the account part behind'
$new = Get-Share
Assert-That ($new -ne $share -and $said -contains "share after=$new" -and $said -contains "share file=$new") "the account part follows, without admin rights ($share to $new)"

Assert-That ((Start-Process $Program '--forget-helper' -PassThru -Wait).ExitCode -eq 0 -and -not (Get-Ready)) 'takes itself away'
for ($i = 0; $i -lt 150 -and (Test-Path $folder); $i++) { Start-Sleep -Milliseconds 100 }
Assert-That (-not (Test-Path $folder)) 'leaves nothing behind'
'Asking only once works.'
