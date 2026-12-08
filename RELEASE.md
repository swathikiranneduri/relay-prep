Run **RelayPrep-Setup-win-x64.exe** to install Relay Prep 0.7.0 for your Windows account. This installer is unsigned.

- The resizable workspace gives more room to Answers and puts Docs, Notes, and Settings along the bottom. Hide the transcript for more room. It folds away by default in narrow windows and can be restored above Answers.
- Requested flowcharts and architecture overviews appear as previews beside the response. Click to expand, zoom, fit, or go back inside the same window. Capture exclusion starts on for the entire workspace.
- Add or remove individual response notes. Docs includes separate editors for your resume and job description. Paste text, drop a supported file, or enter its path.

- Every answer gets a page. Use the arrows above Answers to revisit previous responses. Code gets syntax labels and monospace formatting. Supported flowcharts render as diagrams with a text view.
- Use Notes to set response preferences such as length, tone, and format.
- The title bar is dark and the app has a custom icon. Transparent mode uses the opacity slider in Settings.
- Capture exclusion starts on. Use the header toggle to show Relay Prep in a share and restore its taskbar button, or turn exclusion back on. The app has no notification-area icon. Capture exclusion depends on how the sharing app captures the display.

The app includes a microphone picker, rolling transcription, Ctrl+Enter, brief and STAR answers, context tabs, and screenshot previews. Add an OpenAI Platform key in Settings to use the live API.

The meeting test report in the repository lists the capture modes observed on the native probe. Live API requests need a configured key.

Relay Prep opens directly to a single workspace, with the transcript on the left and answers on the right. The appearance control switches between Dark and Transparent.

Refresh the Windows input list and use **Test mic** to check the selected device without an API key or an upload. The input meter and transcription status report audio capture and OpenAI requests independently. Recording now tries additional PCM formats when an input rejects the preferred format.

Live transcription uses one Realtime connection and shows partial text as OpenAI returns it. Ctrl+Enter can use partial text immediately. Answers stream with the existing low-latency model and begin directly with the answer. Settings retains an optional Economy transcription mode with six-second chunks.
