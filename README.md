# Relay Prep

Relay Prep is a native Windows desktop assistant. Its single workspace shows the rolling microphone transcript beside on-demand answers. The window requests Windows capture exclusion.

## Install and run

1. Download the Windows x64 installer from [GitHub Releases](https://github.com/swathikiranneduri/relay-prep/releases).
2. Launch Relay Prep. The appearance button switches between **Transparent** and **Dark**. Open **Settings** and enter a key from the [OpenAI Platform API keys page](https://platform.openai.com/api-keys). Windows encrypts the saved key for your account. A configured process-level `OPENAI_API_KEY` also works.
3. Add résumé, job description, or notes in their tabs. Paste PDF text, or import TXT, Markdown, or DOCX files. Context stays in memory until you close the app. Each context field sends up to 24,000 characters.
4. Select a microphone. **Test mic** measures the input locally without an upload. **Start mic** streams audio to OpenAI and displays partial results as they arrive. **Stop mic** releases the device and lets the final words finish. **Refresh** reloads the Windows input list. Enable **Economy transcription** in Settings to use roughly six-second uploads and retry short-lived API throttling.
5. Press **Ctrl+Enter** or click **Generate**. If Windows cannot register the shortcut globally, the header reads **Ctrl+Enter in app only**. Choose **STAR answer** for a structured format. You can type a question to override the transcript.
6. To ask about your screen, select a display and click **Capture screen**. Review the thumbnail or remove it. **Generate** submits the attached image with your optional question. The app applies exclusion before showing the window and checks Windows affinity before taking a screenshot.

Use the arrows above **Answers** to browse your current session. Answers can include code blocks and diagrams. Notes can set preferences for tone, length, and format.

Use **Window opacity** in Settings to adjust Transparent mode. **Always on top** controls whether the session stays above other windows. Capture exclusion starts on. Use the header toggle to switch whether Relay Prep is available to supported screen capture. The app hides its running taskbar button while exclusion is on and has no notification-area icon. Chat, transcript, context, and previews stay in app memory. OpenAI receives the inputs needed for the requested operation.

## Capture checks

Tests used a synthetic blue background and a pink native window with Windows display affinity `WDA_EXCLUDEFROMCAPTURE` on Windows 11 26H2, build 26300.10075.

| App | Share mode | What was observed |
|---|---|---|
| Google Meet in Brave | Entire display | The phone participant saw the blue baseline and Brave's sharing strip. No pink probe pixels appeared. |
| Google Meet in Brave | A specific window, the blue baseline | The phone participant saw the blue baseline window. No pink probe pixels appeared. |
| Relay Prep native probe | Local GDI display sampling | The baseline RGB value replaced the probe pixel after capture exclusion was enabled. |

The pink probe's title appeared in Brave's window picker. The viewer tests used the minimal probe. The desktop app uses the same Windows affinity and passed local affinity readback. Other meeting apps and Windows builds have no viewer-side verification. [Microsoft API reference](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)

HuddleMate's public feature descriptions informed the workflow. Relay Prep uses its own interface and Windows implementation. REA 6.4.0 could not load HuddleMate in the prior browser capture. [HuddleMate features](https://huddlemate.ai/features) · [REA](https://github.com/morluto/rea)

## API costs

Downloading the installer and hosting the project on GitHub are free. OpenAI charges your Platform project separately for API usage. Live transcription uses `gpt-live-transcribe` (listed at US$0.017 per submitted audio minute). Economy uses `gpt-transcribe` (listed at about US$0.0045 per submitted audio minute). Answers and screenshot analysis use `gpt-6-luna`. Images count as model input. [OpenAI pricing](https://platform.openai.com/pricing/)

## Build and checks

Use the .NET 10 SDK on Windows.

```powershell
dotnet build RelayPrep -c Release
dotnet run --project RelayPrep.Checks -c Release
pwsh -File .\tools\Test-CaptureExclusion.ps1 -LocalCheck
```

The client checks use simulated API responses. The capture probe shows a colored overlay and blue test background when run without `-LocalCheck`. The release workflow makes a self-contained Windows x64 build, compiles the installer with Inno Setup, tests installation and uninstallation, and publishes a SHA-256 checksum.
