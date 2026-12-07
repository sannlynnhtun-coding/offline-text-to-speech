# Offline Speech

Offline Speech is a Windows x64 text-to-speech app built with WinUI 3. It uses the Shoon voice from Nara Mini v1 for Burmese and English.

## Install and use

Run `OfflineSpeech-1.0.1-win-x64-Setup.exe` on Windows 10 version 2004 or later, or Windows 11. The installer carries the app, runtimes and model. It installs for the current user.

- Enter text in the app, then select **အသံထုတ်ပြီး ဖတ်ပြရန်**. Shoon plays the first chunk while the remaining chunks are generated. Select **WAV သိမ်းရန်** once the whole WAV is ready.
- Copy text in another app and press **Ctrl+Alt+R** to hear it. The tray menu offers the same action. If the shortcut is occupied, choose another letter in the main window.
- Closing the main window keeps the tray and shortcut available. Select **App မှထွက်ရန်** from the tray to exit.

## Build the installer

On a Windows x64 build machine, install the .NET SDK, Python 3.12 x64 with pip, and the Visual Studio C++ desktop tools with the redistributable x64 CRT. Run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer/Build.ps1
```

The build machine needs internet access to acquire dependencies. The script verifies the packaged Nara files against the pinned release checksums. It discovers Inno Setup, Python, and the Visual C++ runtime or accepts explicit paths through `-InnoCompiler`, `-PythonBuilder`, and `-VCRuntimeDirectory`. The installer is written to `artifacts/`.

Nara Mini v1 is by the Nara contributors. The bundle contains the model's Apache 2.0 license and notices. Python and its packages carry their own license files. The installer also includes the eSpeak NG, eSpeak NG loader, and Phonemizer Fork source archives under `third-party-source/`.
