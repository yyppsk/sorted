<#
  Builds Sorted with the C# compiler that comes with Windows. Nothing needs installing.
    .\build.ps1          builds dist\Sorted.exe
    .\build.ps1 -Test    also builds and runs the tests
    .\build.ps1 -Zip     also packs the zip, with its checksum
    .\build.ps1 -Setup   also makes the installer, with its checksum. This one needs Inno Setup 6.7 or later:
                         winget install JRSoftware.InnoSetup, or set INNO_SETUP to its folder
  -Out builds somewhere else, so two builds never share files.
  -Build is added to the version, so a build that isn't a release can't be mistaken for one. Releases pass ''.
#>
param([switch]$Test, [switch]$Zip, [switch]$Setup, [string]$Out = "$PSScriptRoot\dist", [string]$Build = 'local')
$ErrorActionPreference = 'Stop'

$version = (Get-Content "$PSScriptRoot\VERSION" -Raw).Trim()
if ($version -notmatch '^(\d+\.\d+\.\d+)(-beta\.[1-9]\d*)?$') { throw "VERSION should look like 1.2.3 or 1.2.3-beta.4, not '$version'." }
$number = $Matches[1]
if ($Build) { $version += "+$Build" }
if ($version -notmatch '^[0-9A-Za-z.+-]+$') { throw '-Build can only have letters, digits, dots and dashes.' }

$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$system = "$env:WINDIR\System32\WinMetadata"
$references = @(
    'System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Xml.Linq.dll', 'System.Runtime.Serialization.dll', 'System.Management.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Xaml.dll', 'Microsoft.CSharp.dll',
    'System.Runtime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll', 'System.Runtime.WindowsRuntime.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
    'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationTypes.dll' | ForEach-Object { "/r:$net\$_" }
) + "/r:$system\Windows.Foundation.winmd" + "/r:$system\Windows.Data.winmd" + "/r:$system\Windows.UI.winmd" + "/r:$system\Windows.ApplicationModel.winmd" + "/r:$system\Windows.Management.winmd" + "/r:$system\Windows.System.winmd" + "/r:$PSScriptRoot\lib\Microsoft.Management.Deployment.winmd"

# Every file in src that isn't code is built into the program under its own name
$resources = @(Get-ChildItem "$PSScriptRoot\src" -File | Where-Object Extension -ne '.cs' | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" })
$source = @(Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName)

# Windows shows these in the file's properties, in Task Manager and in the permission prompt
New-Item -ItemType Directory -Force "$Out\obj" | Out-Null
@"
using System.Reflection;
[assembly: AssemblyTitle("Sorted")]
[assembly: AssemblyProduct("Sorted")]
[assembly: AssemblyCopyright("MIT licence")]
[assembly: AssemblyVersion("$number.0")]
[assembly: AssemblyFileVersion("$number.0")]
[assembly: AssemblyInformationalVersion("$version")]
"@ | Out-File "$Out\obj\Version.cs" -Encoding utf8
$source += "$Out\obj\Version.cs"

function Invoke-Compiler([string]$Folder, [string[]]$Arguments) {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    & "$net\csc.exe" /nologo /noconfig /platform:x64 /optimize+ /warn:4 /warnaserror+ /codepage:65001 "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\src\Sorted.ico" "/out:$Folder\Sorted.exe" @references @resources @Arguments
    if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
    Copy-Item "$PSScriptRoot\lib\Microsoft.Management.Deployment.winmd" $Folder -Force
}

Invoke-Compiler $Out (@('/target:winexe', '/main:Sorted.Program') + $source)
"Built $Out\Sorted.exe, version $version"

if ($Test) {
    # Same assembly name as the app, so windows load in tests exactly as they do for real
    $tests = @(Get-ChildItem "$PSScriptRoot\tests\*.cs" | ForEach-Object FullName)
    Invoke-Compiler "$Out\tests" (@('/target:exe', '/main:Sorted.Tests.Runner') + $source + $tests)
    & "$Out\tests\Sorted.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Some tests failed.' }
}

# The format that sha256sum and most download tools read
function Write-Checksum([string]$File) {
    $hash = (Get-FileHash $File -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$File.sha256", "$hash  $(Split-Path $File -Leaf)`n")
    "Packed $File"
}

if ($Zip) {
    $file = "$Out\Sorted-$version.zip"
    Compress-Archive -Force -DestinationPath $file -Path "$Out\Sorted.exe", "$Out\Microsoft.Management.Deployment.winmd", "$PSScriptRoot\LICENSE", "$PSScriptRoot\THIRD-PARTY.md"
    Write-Checksum $file
}

if ($Setup) {
    $folders = if ($env:INNO_SETUP) { $env:INNO_SETUP } else { "${env:ProgramFiles(x86)}\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6" }
    $inno = $folders | ForEach-Object { "$_\ISCC.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $inno) { throw 'The installer needs Inno Setup 6.7 or later. Get it with: winget install JRSoftware.InnoSetup' }
    $full = (Resolve-Path $Out).Path
    & $inno /Q "/DVersion=$version" "/DNumber=$number" "/DSource=$full" "/DOut=$full" "$PSScriptRoot\installer\Sorted.iss"
    if ($LASTEXITCODE -ne 0) { throw 'The installer could not be made.' }
    Write-Checksum "$full\Sorted-$version-setup.exe"
}
