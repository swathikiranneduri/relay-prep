Run **RelayPrep-Setup-win-x64.exe** to install Relay Prep 0.4.2 for your Windows account. This installer is unsigned.

The app includes a microphone picker, rolling transcription, Ctrl+Enter, brief and STAR answers, context tabs, and screenshot previews. Add an OpenAI Platform key in Settings to use the live API.

The meeting test report in the repository lists the capture modes observed on the native probe. Live API requests need a configured key.

Relay Prep opens directly to a single workspace, with the transcript on the left and answers on the right. The appearance control switches between Dark and Transparent.

Refresh the Windows input list and use **Test mic** to check the selected device without an API key or an upload. The input meter and transcription status report audio capture and OpenAI requests independently. Recording now tries additional PCM formats when an input rejects the preferred format.

Transcription now groups live audio into six-second segments. Temporary rate limits pause requests while the microphone keeps capturing. Relay Prep follows the server's retry timing, keeps up to about one minute of queued audio, and reports if older audio is skipped. The window and its panels use buffered painting to reduce flicker during monitor moves.
