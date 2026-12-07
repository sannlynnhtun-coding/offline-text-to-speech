#ifndef PayloadDirectory
  #define PayloadDirectory "..\artifacts\payload"
#endif

[Setup]
AppId={{ADFE2014-73FB-4C32-9F62-7D46C546D73C}
AppName=Offline Speech
AppVersion=1.1.0
DefaultDirName={localappdata}\Programs\Offline Speech
DefaultGroupName=Offline Speech
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
PrivilegesRequired=lowest
OutputDir=..\artifacts
OutputBaseFilename=OfflineSpeech-1.1.0-win-x64-Setup
Compression=lzma2/fast
LZMANumBlockThreads=4
UninstallDisplayIcon={app}\OfflineSpeech.exe
SetupIconFile=..\app\Assets\OfflineSpeech.ico

[Files]
Source: "{#PayloadDirectory}\*"; DestDir: "{app}"; Excludes: "__pycache__,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\browser-extension\*"; DestDir: "{app}\browser-extension"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "NativeMessagingHost.json"; DestDir: "{app}"; Flags: ignoreversion

[Registry]
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\com.offline_speech.reader"; ValueType: string; ValueData: "{app}\NativeMessagingHost.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\com.offline_speech.reader"; ValueType: string; ValueData: "{app}\NativeMessagingHost.json"; Flags: uninsdeletekey

[Icons]
Name: "{group}\Offline Speech"; Filename: "{app}\OfflineSpeech.exe"
