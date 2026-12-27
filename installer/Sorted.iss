; The installer. build.ps1 -Setup runs this with Inno Setup 6.7 or later and passes Version, Number, Source and Out.
; It installs for one person, without admin rights, and never closes Sorted by itself.

#ifndef Data
  #define Data "{localappdata}\Sorted"
#endif

[Setup]
; Never change this. Windows uses it to see that a newer Sorted replaces the one already installed.
AppId={{6F0C2D1B-5E0B-4B53-9C7A-3D1E8A42F7C5}
AppName=Sorted
AppVersion={#Version}
AppVerName=Sorted {#Version}
AppPublisher=Pranjal Pratap Singh
AppPublisherURL=https://github.com/yyppsk/sorted
AppSupportURL=https://github.com/yyppsk/sorted/issues
AppUpdatesURL=https://github.com/yyppsk/sorted/releases
VersionInfoVersion={#Number}.0
VersionInfoProductTextVersion={#Version}

PrivilegesRequired=lowest
DefaultDirName={userpf}\Sorted
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The oldest Windows 10 that winget runs on
MinVersion=10.0.17763

; Sorted holds this while its window is open. Setup and uninstall ask the user to close it, because an update may be running.
AppMutex=Local\Sorted.Running,Local\Sorted.Daily
CloseApplications=no
SetupMutex=Local\Sorted.Setup

DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
WizardStyle=modern dynamic
WizardSmallImageFile=logo.png
WizardSmallImageFileDynamicDark=logo.png
WizardImageFile=side.png
WizardImageFileDynamicDark=side.png
SetupIconFile=..\src\Sorted.ico
UninstallDisplayName=Sorted
UninstallDisplayIcon={app}\Sorted.exe
OutputDir={#Out}
OutputBaseFilename=Sorted-{#Version}-setup
Compression=lzma2/max
SolidCompression=yes

[Messages]
WizardSelectTasks=Install Sorted
SelectTasksDesc=It installs just for you, so Windows won't ask for permission.
SelectTasksLabel2=Sorted will be in your Start menu.
FinishedHeadingLabel=Sorted is installed
FinishedLabel=You'll find it in your Start menu.
ClickFinish=

[Tasks]
Name: desktop; Description: "Add a shortcut to the desktop"; Flags: unchecked

[Files]
Source: "{#Source}\Sorted.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\Microsoft.Management.Deployment.winmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Sorted"; Filename: "{app}\Sorted.exe"; Comment: "Update your apps"
Name: "{userdesktop}\Sorted"; Filename: "{app}\Sorted.exe"; Comment: "Update your apps"; Tasks: desktop

[Run]
Filename: "{app}\Sorted.exe"; Description: "Open Sorted"; Flags: postinstall nowait skipifsilent
; Sorted's own "Update now" closed it, so open it again
Filename: "{app}\Sorted.exe"; Parameters: "--updated"; Flags: nowait; Check: IsUpdate

[Code]
var Installed: Boolean;

{ Started by "Update now" in Sorted }
function IsUpdate: Boolean;
var I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do if CompareText(ParamStr(I), '/UPDATE') = 0 then Result := True;
end;

{ That Sorted is closing right now. If it doesn't, the usual check for an open Sorted ends this. }
function InitializeSetup: Boolean;
var I: Integer;
begin
  if IsUpdate then for I := 1 to 150 do if CheckForMutexes('Local\Sorted.Running,Local\Sorted.Daily') then Sleep(100);
  Result := True;
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step = ssPostInstall then Installed := True;
end;

{ Nobody should be left without the Sorted they had open }
procedure DeinitializeSetup;
var Code: Integer; Old: String;
begin
  Old := ExpandConstant('{userpf}\Sorted\Sorted.exe');
  if IsUpdate and not Installed and FileExists(Old) then Exec(Old, '--not-updated', '', SW_SHOWNORMAL, ewNoWait, Code);
end;
{ The first page is also the last one before installing, so its button should say so. }
procedure CurPageChanged(Page: Integer);
begin
  if Page = wpSelectTasks then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

{ Settings and history stay unless the user says otherwise. A silent uninstall never asks, so it always keeps them. }
procedure CurUninstallStepChanged(Step: TUninstallStep);
var Code: Integer;
begin
  { The helper for "Ask for permission only once", if there is one. It removes itself, so Windows doesn't ask. }
  if Step = usUninstall then Exec(ExpandConstant('{app}\Sorted.exe'), '--forget-helper', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if Step = usUninstall then Exec(ExpandConstant('{app}\Sorted.exe'), '--forget-daily', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if (Step = usPostUninstall) and not UninstallSilent and DirExists(ExpandConstant('{#Data}')) then
    if MsgBox('Do you also want to delete your Sorted settings, skipped apps and history?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{#Data}'), True, True, True);
end;
