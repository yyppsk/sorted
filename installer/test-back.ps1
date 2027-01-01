<#
  Takes real apps back a version, the way the window does: an app for everyone through the admin helper, and an app for one
  user without it. Run it as admin on a PC you can throw away, such as GitHub's.
#>
param([Parameter(Mandatory)][string]$Program)
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This installs things on the PC. Set CI=1 if you really want that here.' }
$Program = (Resolve-Path $Program).Path

# Sorted finds winget's interface beside the program that runs, so this has to be a program there too
$folder = Join-Path ([IO.Path]::GetTempPath()) "sorted-back-$PID"
New-Item -ItemType Directory $folder | Out-Null
Copy-Item $Program, (Join-Path (Split-Path $Program) 'Microsoft.Management.Deployment.winmd') $folder
@'
using System; using System.Collections.Generic; using System.Reflection; using Sorted;
static class Back {
    static int Main(string[] a) {
        var sorted = typeof(IEngine).Assembly;
        // The helper is always a second copy of the program that asks for it, so here that is this one
        if (a[0] == "--helper") return (int)sorted.GetType("Sorted.Helper").GetMethod("Serve").Invoke(null, new object[] { a[1] });
        var engine = (IEngine)Activator.CreateInstance(sorted.GetType("Sorted.WingetEngine"), true);
        var plan = engine.PlanBack(a[0], a[0], a[1]);
        if (plan.App == null) { Console.WriteLine("plan: " + plan.Problem); return 2; }
        var app = plan.App; Console.WriteLine("plan: " + app.From + " to " + app.To + ", everyone " + app.AllUsers + ", any scope " + app.AnyScope);
        if (app.AllUsers && !engine.Elevate(new List<AppItem> { app })) { Console.WriteLine("no permission"); return 3; }
        var result = engine.Upgrade(app, o => Console.WriteLine("  " + o), d => { }); engine.EndRun();
        Console.WriteLine("result: " + result.Outcome + " " + result.Problem + " " + result.Detail);
        return result.Outcome == Outcome.Updated ? 0 : 1;
    }
}
'@ | Out-File "$folder\Back.cs" -Encoding utf8
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 "/out:$folder\Back.exe" "/r:$folder\Sorted.exe" "$folder\Back.cs"
if ($LASTEXITCODE) { throw 'The test program did not compile.' }

# Goes on after a failure, because the apps have nothing to do with each other
$failed = New-Object Collections.Generic.List[string]
function Assert-That([bool]$Condition, [string]$What) { if ($Condition) { "ok    $What" } else { $failed.Add($What); "FAILED: $What" } }
# Every copy, for everyone and for this user, because going back must never leave two
function Get-Copies([string]$Name) {
    $keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    (Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object DisplayName -like $Name | ForEach-Object DisplayVersion) -join ' and '
}
function Install([string]$Id, [string]$Scope) { winget install --id $Id --exact --source winget --scope $Scope --silent --accept-package-agreements --accept-source-agreements --disable-interactivity | Select-Object -Last 2 }

# The helper test may have slowed downloads down
Remove-Item 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' -Recurse -ErrorAction SilentlyContinue; Restart-Service DoSvc -Force

Install 'LocalSend.LocalSend' 'machine'; $new = Get-Copies 'LocalSend*'
Assert-That ($new -and $new -ne '1.18.2') "has a new LocalSend for everyone ($new)"
& "$folder\Back.exe" 'LocalSend.LocalSend' '1.18.2'; $code = $LASTEXITCODE
Assert-That ($code -eq 0 -and (Get-Copies 'LocalSend*') -eq '1.18.2') "goes back through the helper, and is there once ($new to $(Get-Copies 'LocalSend*'))"
& "$folder\Back.exe" 'LocalSend.LocalSend' '1.18.2'; $code = $LASTEXITCODE
Assert-That ($code -eq 2) 'does nothing when it is already there'

Install 'FiloSottile.age' 'user'; $new = Get-Copies 'age*'
Assert-That ($new -and $new -ne '1.3.1') "has a new age for this user ($new)"
& "$folder\Back.exe" 'FiloSottile.age' '1.3.1'; $code = $LASTEXITCODE
Assert-That ($code -eq 0 -and (Get-Copies 'age*') -eq '1.3.1') "goes back without admin rights ($new to $(Get-Copies 'age*'))"

# Windows Installer packages mostly refuse. Whichever way it goes, Sorted has to say what really happened
Install 'GitHub.cli' 'machine'; $new = Get-Copies 'GitHub CLI*'
& "$folder\Back.exe" 'GitHub.cli' '2.95.0'; $code = $LASTEXITCODE; $now = Get-Copies 'GitHub CLI*'
Assert-That (($code -eq 0 -and $now -eq '2.95.0') -or ($code -eq 1 -and $now -eq $new)) "tells the truth about an installer that may refuse ($new to $now, answer $code)"
if ($failed.Count) { throw "$($failed.Count) failed" }
'Going back a version works.'
exit 0 # the last app may have refused, and its answer isn't this script's
