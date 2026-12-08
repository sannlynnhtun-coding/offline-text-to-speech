# Offline Speech

<img src="app/Assets/OfflineSpeech.png" alt="Offline Speech logo" width="112" height="112">

Offline Speech reads Burmese and English text aloud on Windows using the Shoon voice from Nara Mini v1. The WinUI 3 app runs speech generation on the local CPU. The offline installer includes Python, the speech model, and the Windows runtimes.

## Install and use

Download `OfflineSpeech-1.1.0-win-x64-Setup.exe` and run it on Windows x64. The installer works without an internet connection and installs for the current user. The installer is unsigned. [Download from GitHub Releases](https://github.com/sannlynnhtun-coding/offline-text-to-speech/releases/tag/v1.1.0)

- Enter text in the app, then select **အသံထုတ်ပြီး ဖတ်ပြရန်**. Shoon plays the first chunk while the remaining chunks are generated. Select **WAV သိမ်းရန်** once the whole WAV is ready.
- The main window opens maximized. You can resize it with the standard Windows controls.
- Copy text in another app and press **Ctrl+Alt+R** to hear it. The tray menu offers the same action. If the shortcut is occupied, choose another letter in the main window.
- Select **ရပ်ရန်** to stop playback and cancel speech generation in progress.
- Closing the main window keeps the tray and shortcut available. Select **Exit** from the tray to exit.

## Read selected text in Chrome or Edge

If your installer offers **Open the Chrome Web Store (optional)**, select it to open the Offline Speech listing. Open the listing in Chrome and select **Add to Chrome**. Installing from the store requires internet access. Speech generation uses the local app and model. [Privacy policy](PRIVACY.md)

To set up the bundled extension offline in Chrome or Edge, follow these steps.

1. Install Offline Speech with the Windows installer.
2. In Chrome open `chrome://extensions`, or in Edge open `edge://extensions`. Turn on **Developer mode** and choose **Load unpacked**.
3. Select the `browser-extension` folder inside the Offline Speech installation directory. The default path is `%LOCALAPPDATA%\Programs\Offline Speech\browser-extension`. The browser extension ZIP on GitHub Releases also contains this folder's files.
4. Reload an open webpage, select text on it, then click **Read aloud** beside the selection. Shoon reads in the background. Use **Stop** on the popup or in the Windows tray menu.

The popup works on regular HTTP and HTTPS webpages. It passes the selected text to the Windows app only when you click **Read aloud**. Browser settings pages, built-in PDF viewers, and text entry fields are outside the popup's scope. Use the clipboard shortcut for text you can copy from those surfaces.

## How it works

1. The WinUI 3 app takes text from the main window or reads the clipboard when you use the shortcut or tray menu.
2. The app sends the text as UTF-8 to its bundled Python process. The Nara text frontend normalizes numbers and prepares pronunciation before the Shoon ONNX model generates audio in chunks.
3. WinUI 3 starts playing as soon as the first chunk is ready. Python keeps generating the rest in the background.
4. The app also writes the audio to a temporary file. Once synthesis completes, **WAV သိမ်းရန်** exports the complete 24 kHz, 16-bit mono WAV to a location you choose.

The app uses local files and does not require a database. The clipboard is read on demand.

## Build the installer

On a Windows x64 build machine, install the .NET 10 SDK, Python 3.12 x64 with pip, and the Visual Studio C++ desktop tools with the redistributable x64 CRT. Then run the build script.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer/Build.ps1
```

The build machine needs internet access to acquire dependencies. The script verifies the packaged Nara files against the pinned release checksums, publishes the self-contained WinUI 3 app, and uses Inno Setup to produce the installer in `artifacts/`. Use `-InnoCompiler`, `-PythonBuilder`, or `-VCRuntimeDirectory` to provide a tool or runtime path.

### Build for the Chrome Web Store

Run `installer/PackChromeExtension.ps1` to create the Web Store upload ZIP in `artifacts/`. The ZIP uses the same extension code as the offline bundle and leaves the signing identity to the store.

After Google assigns the item ID, pass it to `installer/Build.ps1` using `-ChromeWebStoreId`. The installer then includes the optional store link and allows both the store and bundled extensions to connect to the local app. Verify that the listing is available and that selecting **Read aloud** in the store-installed extension plays audio before releasing that installer. [Chrome Web Store publishing guide](https://developer.chrome.com/docs/webstore/publish)

## Credits

Offline Speech uses Nara Mini v1 by the Nara contributors at Nara Audio. Nara Mini v1 is a Kokoro-based Burmese and English speech model distributed under Apache 2.0. The installer includes its license and attribution notices. [Nara Mini v1 on Hugging Face](https://huggingface.co/YeeNyunn/nara-mini-v1) · [Nara Audio](https://naraaudio.app) · [Model license](engine/licenses/nara-mini-v1/LICENSE) · [Model notices](engine/licenses/nara-mini-v1/NOTICE)

The installer also includes the eSpeak NG, eSpeak NG loader, and Phonemizer Fork source archives under `third-party-source/`.
