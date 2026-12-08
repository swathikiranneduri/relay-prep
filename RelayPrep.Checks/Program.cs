using System.Buffers.Binary;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using RelayPrep;

internal static class Checks
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (!args.Contains("--network-only"))
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            if (args.Contains("--probe-device")) CheckNativeInput();
            if (args.Contains("--monitor-test")) CheckMonitorMoves();
            int preview = Array.IndexOf(args, "--layout-preview");
            CheckWindow(preview >= 0 ? args[preview + 1] : null);
            CheckAppearance();
        }
        CheckTransportAsync().GetAwaiter().GetResult();
        CheckLiveAsync().GetAwaiter().GetResult();
        CheckAnswerPages();
    }

    private static void CheckMonitorMoves()
    {
        Screen[] screens = Screen.AllScreens;
        Require(screens.Length >= 2, "At least two monitors are available.");
        foreach (bool transparent in new[] { false, true })
        {
            using var window = new PrepWindow(startTransparent: transparent);
            window.Show();
            var visitedDpis = new HashSet<int>();
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (Screen screen in screens)
                {
                    Rectangle area = screen.WorkingArea;
                    window.Location = new Point(area.Left + Math.Max(0, (area.Width - window.Width) / 2),
                        area.Top + Math.Max(0, (area.Height - window.Height) / 2));
                    Application.DoEvents();
                    visitedDpis.Add(window.DeviceDpi);
                    Console.WriteLine($"{(transparent ? "Transparent" : "Dark")} moved to {screen.DeviceName}: DPI {window.DeviceDpi}, size {window.Size}, minimum {window.MinimumSize}, work area {area.Size}.");
                    Require(Screen.FromHandle(window.Handle).DeviceName == screen.DeviceName &&
                        WindowsFeatures.IsProtected(window.Handle), "Monitor move preserves capture exclusion.");
                }
            }
            Require(visitedDpis.Count > 1, "The monitor test crossed different DPI scales.");
        }
    }

    private static void CheckWindow(string? previewPath)
    {
        using var window = new PrepWindow();
        Require(WindowsFeatures.IsProtected(window.Handle), "Relay Prep affinity reads back as 0x11.");
        Require(Microphone.Devices().All(device => !string.IsNullOrWhiteSpace(device.Name)), "Microphone enumeration returned valid entries.");
        Console.WriteLine($"Microphone entries: {Microphone.Devices().Count()}");

        window.Show();
        Console.WriteLine($"Layout DPI {window.DeviceDpi}, scale {window.AutoScaleDimensions}/{window.CurrentAutoScaleDimensions}, client {window.ClientSize}, minimum {window.MinimumSize}.");
        Size minimum = window.MinimumSize - (window.Size - window.ClientSize);
        var layoutErrors = new HashSet<string>();
        foreach (Size size in new[] { window.ClientSize, minimum, window.LogicalToDeviceUnits(new Size(1350, 850)) })
        {
            window.ClientSize = size;
            Application.DoEvents();
            foreach (Button page in Descendants(window).OfType<Button>().Where(button =>
                button.Visible && button.Text is "Session" or "Docs" or "Notes" or "Settings"))
            {
                page.PerformClick();
                Application.DoEvents();
                foreach (Control control in Descendants(window).Where(control => control.Visible &&
                    control is Label or Button or CheckBox or ComboBox))
                {
                    Size preferred = control.GetPreferredSize(Size.Empty);
                    int height = control is ComboBox ? control.Font.Height + 4 : preferred.Height;
                    if (control.Parent is ScrollableControl { AutoScroll: true }) continue;
                    if (control.Height < height || control.Left < 0 || control.Right > control.Parent!.ClientSize.Width ||
                        control.Top < 0 || control.Bottom > control.Parent.ClientSize.Height)
                        layoutErrors.Add($"Clipped '{control.Text}' at {size}: {control.Bounds}, preferred {preferred}, parent {control.Parent!.ClientRectangle}.");
                }
                if (page.Text == "Session")
                {
                    RichTextBox answerBox = Descendants(window).OfType<RichTextBox>().Single(box => box.AccessibleName == "Generated answers");
                    RichTextBox transcriptBox = Descendants(window).OfType<RichTextBox>().Single(box => box.AccessibleName == "Recent microphone transcript");
                    var visibility = Descendants(window).OfType<Button>().Single(button => button.Text.EndsWith(" transcript"));
                    if (visibility.Text == "Hide transcript" && transcriptBox.Parent!.RectangleToScreen(transcriptBox.Parent.ClientRectangle).Right >=
                        answerBox.Parent!.RectangleToScreen(answerBox.Parent.ClientRectangle).Left)
                        layoutErrors.Add($"Transcript and answer panes are not side by side at {size}.");
                    if (answerBox.Parent!.Height < window.LogicalToDeviceUnits(85))
                        layoutErrors.Add($"Answer pane too short at {size}: {answerBox.Parent.Height} pixels.");
                }
            }
        }
        if (layoutErrors.Count > 0) throw new Exception(string.Join(Environment.NewLine, layoutErrors));
        Console.WriteLine($"PASS: navigation, labels, and controls fit at default, minimum, and large window sizes (DPI {window.DeviceDpi}).");

        Button FindButton(string label) => Descendants(window).OfType<Button>().Single(button => button.Text == label);
        FindButton("Session").PerformClick();
        var answerPage = window.BeginAnswer("How does the request flow?");
        answerPage.Text.Append("The gateway routes requests to the service.\n\n```mermaid\nflowchart TD\nA[Client] --> B[Gateway]\nB --> C[Service]\n```");
        window.FinishAnswer(answerPage);
        Application.DoEvents();
        Require(Descendants(window).OfType<PictureBox>().Any(picture =>
            picture.AccessibleName == "Diagram preview" && picture.Visible && picture.Image is not null),
            "A completed diagram appears alongside the answer.");
        FindButton("Expand diagram").PerformClick();
        Application.DoEvents();
        Require(FindButton("Back to answer").Visible && WindowsFeatures.IsProtected(window.Handle) &&
            Application.OpenForms.Count == 1, "The expanded diagram stays inside the protected window.");
        FindButton("+").PerformClick();
        FindButton("Fit").PerformClick();
        FindButton("Back to answer").PerformClick();
        Require(FindButton("Expand diagram").Visible, "Back to answer returns to the diagram preview.");
        FindButton("Hide transcript").PerformClick();
        Require(FindButton("Show transcript").Visible, "The transcript can be hidden independently.");
        FindButton("Show transcript").PerformClick();
        Require(FindButton("Hide transcript").Visible, "The transcript can be restored.");
        FindButton("Notes").PerformClick();
        FindButton("+ Add note").PerformClick();
        var notePicker = Descendants(window).OfType<ComboBox>().Single(box => box.AccessibleName == "Response note");
        Require(notePicker.Items.Count == 2, "Additional response notes can be created.");
        FindButton("Remove note").PerformClick();
        Require(notePicker.Items.Count == 1, "An individual response note can be removed.");

        if (previewPath is not null)
        {
            Descendants(window).OfType<Button>().Single(button => button.Text == "Session").PerformClick();
            window.ClientSize = window.LogicalToDeviceUnits(new Size(1040, 630));
            Application.DoEvents();
            using var image = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(previewPath);
        }
    }

    private static void CheckAppearance()
    {
        Color baseline = Color.FromArgb(38, 119, 217);
        using var background = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Bounds = Screen.FromPoint(Cursor.Position).WorkingArea, BackColor = baseline, ShowInTaskbar = false,
            TopMost = true
        };
        background.Show();
        using var window = new PrepWindow(startTransparent: true);
        window.StartPosition = FormStartPosition.Manual;
        window.Location = background.Location;
        window.Show();
        background.Bounds = Screen.FromHandle(window.Handle).WorkingArea;
        background.Refresh();
        background.BringToFront();
        window.BringToFront();
        Application.DoEvents();
        Require(Application.OpenForms.OfType<PrepWindow>().Count() == 1, "Relay Prep uses one workspace window.");
        Require(WindowsFeatures.IsProtected(window.Handle) && !window.ShowInTaskbar,
            "Transparent mode retains capture exclusion and hides the running taskbar button.");
        var diagramPage = window.BeginAnswer("Architecture overview");
        diagramPage.Text.Append("```mermaid\nflowchart TD\nA[Client] --> B[Gateway]\nB --> C[Service]\n```");
        window.FinishAnswer(diagramPage);
        Descendants(window).OfType<Button>().Single(button => button.Text == "Expand diagram").PerformClick();
        Application.DoEvents();
        CheckCapturePixel(window, baseline);
        window.SetOpacityPercent(48);
        window.SetAppearance(true);
        Require(Math.Abs(window.Opacity - .48) < .01 && WindowsFeatures.IsProtected(window.Handle),
            "Opacity adjustment retains capture exclusion.");
        CheckCapturePixel(window, baseline);
        window.SetAppearance(false);
        Require(window.Opacity == 1 && WindowsFeatures.IsProtected(window.Handle), "Dark mode retains capture exclusion.");
        CheckCapturePixel(window, baseline);
        window.SetCaptureExcluded(false);
        window.BringToFront();
        Require(window.ShowInTaskbar && !WindowsFeatures.IsProtected(window.Handle),
            "Show in share clears capture exclusion and restores the taskbar button.");
        CheckCapturePixel(window, baseline, expectExclusion: false);
        window.SetCaptureExcluded(true);
        window.BringToFront();
        Require(!window.ShowInTaskbar && WindowsFeatures.IsProtected(window.Handle),
            "Excluding again restores capture protection and hides the taskbar button.");
        CheckCapturePixel(window, baseline);
    }

    private static void CheckNativeInput()
    {
        var device = Microphone.Devices().FirstOrDefault();
        if (device is null)
        {
            Console.WriteLine("No Windows audio devices are available in the test environment.");
            return;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        int buffers = 0;
        Microphone.Record(device.Id, () => { }, _ => buffers++, onChunk: null, timeout.Token);
        Require(buffers > 0, "Windows delivered audio buffers for the default input. No audio was saved or sent.");
    }

    private static void CheckCapturePixel(Form window, Color expected, bool expectExclusion = true)
    {
        var point = new Point(window.Left + window.Width / 2, window.Top + window.Height / 2);
        var capture = WindowsFeatures.CaptureAsync(window.Handle, new Rectangle(point, new Size(1, 1)), expectExclusion);
        long deadline = Environment.TickCount64 + 5_000;
        while (!capture.IsCompleted && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Require(capture.IsCompleted, "The desktop capture completed.");
        using var bytes = new MemoryStream(capture.GetAwaiter().GetResult());
        using var image = new Bitmap(bytes);
        Color captured = image.GetPixel(0, 0);
        // A composited display can round a color channel by one code value.
        bool showsBaseline = Math.Abs(captured.R - expected.R) <= 1 &&
            Math.Abs(captured.G - expected.G) <= 1 && Math.Abs(captured.B - expected.B) <= 1;
        Require(showsBaseline == expectExclusion,
            $"{window.Text} at {window.Opacity:P0} opacity matches the expected local capture behavior (captured #{captured.ToArgb():X8}, baseline #{expected.ToArgb():X8}).");
    }

    private static void CheckAnswerPages()
    {
        var pages = new AnswerPages();
        var first = pages.Add("First");
        first.Text.Append("One");
        var second = pages.Add("Second");
        pages.Move(-1);
        second.Text.Append("Still streamed to the second page");
        Require(pages.Current == first && first.Text.ToString() == "One", "Navigating back preserves the earlier answer.");
        pages.Move(1);
        Require(pages.Current == second && second.Text.ToString().Contains("Still streamed"), "Navigating forward shows the second answer.");
        string markup = """
            Explanation
            ```python
            def say_hi():
                print("Hi")
            ```
            ```mermaid
            flowchart TD
            A[Start] --> B{Valid?}
            B -->|Yes| C[Deploy]
            B -->|No| D[Fix]
            ```
            """;
        AnswerBlock[] blocks = AnswerBlock.Parse(markup).ToArray();
        Require(blocks.Length == 3 && blocks[1].Language == "python" && blocks[1].Text.Contains("    print"),
            "Language fences preserve indentation in the code block.");
        Require(AnswerFlowchart.TryParse(blocks[2].Text, out var diagram) &&
            diagram!.Describe().Contains("Valid? to Deploy via Yes"),
            "Flowchart parsing retains decisions and the branch labels.");
        using var image = diagram!.Draw(Color.Black, Color.DarkSlateGray, Color.White, Color.LightGreen, 1);
        Require(image.Width >= 360 && image.GetPixel(image.Width / 2, 25).ToArgb() != Color.Black.ToArgb(),
            "Flowchart draws actual diagram content.");
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            yield return control;
            foreach (Control child in Descendants(control)) yield return child;
        }
    }

    private static async Task CheckTransportAsync()
    {
        byte[] pcm = [1, 2, 3, 4];
        byte[] wave = Microphone.ToWave(pcm);
        Require(Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" &&
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)) == 16000 &&
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)) == pcm.Length &&
            wave.AsSpan(44).SequenceEqual(pcm), "WAV header and payload match 16 kHz PCM.");
        byte[] stereo = Microphone.ToWave(pcm, 48000, 2);
        Require(BinaryPrimitives.ReadInt16LittleEndian(stereo.AsSpan(22)) == 2 &&
            BinaryPrimitives.ReadInt32LittleEndian(stereo.AsSpan(24)) == 48000 &&
            BinaryPrimitives.ReadInt32LittleEndian(stereo.AsSpan(28)) == 192000 &&
            BinaryPrimitives.ReadInt16LittleEndian(stereo.AsSpan(32)) == 4,
            "WAV metadata matches a fallback stereo input.");
        Require(Microphone.Peak([0, 0]) == 0 && Microphone.Peak([0, 128]) == 32768 &&
            Microphone.Peak([25, 0]) >= Microphone.SignalThreshold, "Level measurement distinguishes quiet input from silence.");

        using var handler = new FakeOpenAi();
        using var http = new HttpClient(handler);
        var api = new PlatformClient(http);
        string transcript = await api.TranscribeAsync("sk-test-synthetic", wave, default);
        Require(transcript == "How did you fix the outage?", "The microphone upload returns a transcript.");
        var answer = new StringBuilder();
        var input = new AnswerInput("", transcript, "Supported network migrations.", "Requires BGP.", "Documented a safe rollback.", true, [1, 2, 3]);
        await api.AnswerAsync("sk-test-synthetic", input, delta => answer.Append(delta), default);
        Require(answer.ToString() == "I documented a safe rollback.", "Answer deltas stream in order.");
        Require(handler.TranscriptionCount == 1 && handler.AnswerCount == 1, "Transcription and explicit answer use separate requests.");
        await api.AnswerAsync("sk-test-synthetic", input with { Screenshot = null }, _ => { }, default);
        Require(!handler.LastAnswerHadImage, "A request with no attachment carries no image.");
        handler.Interrupt = true;
        try
        {
            await api.AnswerAsync("sk-test-synthetic", input, _ => { }, default);
            throw new Exception("An interrupted stream was reported as completed.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("before completion")) { }
        Console.WriteLine("PASS: truncated SSE is detected.");

        int originalCount = handler.TranscriptionCount;
        handler.Limits.Enqueue(("insufficient_quota", 0));
        try
        {
            await api.TranscribeAsync("sk-test-synthetic", wave, default);
            throw new Exception("Quota exhaustion was reported as success.");
        }
        catch (PlatformLimitException error)
        {
            Require(!error.IsTemporary && error.Status == "API quota unavailable" &&
                handler.TranscriptionCount == originalCount + 1, "Quota errors show the billing status without retrying.");
        }

        originalCount = handler.TranscriptionCount;
        handler.Limits.Enqueue(("rate_limit_exceeded", 0));
        handler.Limits.Enqueue(("rate_limit_exceeded", 0));
        handler.Limits.Enqueue(("rate_limit_exceeded", 0));
        int retryNotifications = 0;
        string recovered = await api.TranscribeAsync("sk-test-synthetic", wave, default, _ => retryNotifications++);
        Require(recovered == transcript && handler.TranscriptionCount == originalCount + 4 && retryNotifications == 3,
            "Transcription resumes after more than two throttled requests.");

        originalCount = handler.TranscriptionCount;
        handler.Limits.Enqueue(("slow_down", 30));
        using var stopRecording = new CancellationTokenSource();
        TimeSpan requestedDelay = TimeSpan.Zero;
        try
        {
            await api.TranscribeAsync("sk-test-synthetic", wave, default, delay =>
            {
                requestedDelay = delay;
                stopRecording.Cancel();
            }, stopRecording.Token);
            throw new Exception("Stopping the mic did not cancel the cooldown.");
        }
        catch (OperationCanceledException) when (stopRecording.IsCancellationRequested)
        {
            Require(requestedDelay == TimeSpan.FromSeconds(30) && handler.TranscriptionCount == originalCount + 1,
                "Transcription honors Retry-After and Stop cancels a pending retry.");
        }
    }

    private static async Task CheckLiveAsync()
    {
        byte[] stereo = new byte[4800 * 4];
        for (int index = 0; index < stereo.Length; index += 4)
        {
            BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(index), 4000);
            BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(index + 2), 2000);
        }
        byte[] mono = LiveTranscriber.ToMono24k(stereo, 48000, 2);
        Require(mono.Length == 2400 * 2 && BinaryPrimitives.ReadInt16LittleEndian(mono) == 3000,
            "Live input converts 48 kHz stereo to 24 kHz mono.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var socket = new FakeRealtime();
        await LiveTranscriber.ConfigureAsync(socket, timeout.Token);
        var audio = Channel.CreateUnbounded<byte[]>();
        var partial = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string shown = "";
        var streaming = LiveTranscriber.StreamAsync(socket, audio.Reader, text =>
        {
            shown = text;
            if (text == "How did") partial.TrySetResult();
        }, timeout.Token);
        await audio.Writer.WriteAsync(mono, timeout.Token);
        await partial.Task.WaitAsync(timeout.Token);
        Require(!socket.Committed, "A partial transcript is displayed before the audio turn is committed.");
        audio.Writer.Complete();
        await streaming;
        Require(socket.Committed && shown == "How did you migrate the VPC?",
            "Stopping commits the final audio and replaces its partial transcript.");

        using var merged = new LiveTranscript();
        Apply("""{"type":"input_audio_buffer.committed","item_id":"a","previous_item_id":null}""");
        Apply("""{"type":"input_audio_buffer.committed","item_id":"b","previous_item_id":"a"}""");
        Apply("""{"type":"conversation.item.input_audio_transcription.completed","item_id":"b","transcript":"second"}""");
        Apply("""{"type":"conversation.item.input_audio_transcription.completed","item_id":"a","transcript":"first"}""");
        Require(merged.Text == "first" + Environment.NewLine + "second",
            "Out-of-order completions keep the conversation in speech order.");

        void Apply(string payload)
        {
            using var json = JsonDocument.Parse(payload);
            merged.Apply(json.RootElement);
        }
    }

    private sealed class FakeRealtime : WebSocket
    {
        private readonly Channel<byte[]> events = Channel.CreateUnbounded<byte[]>();
        private byte[]? pending;
        private int offset;
        internal bool Committed { get; private set; }
        public override WebSocketState State => WebSocketState.Open;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => null;

        public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage,
            CancellationToken cancellationToken = default)
        {
            using var message = JsonDocument.Parse(buffer);
            JsonElement payload = message.RootElement;
            switch (payload.GetProperty("type").GetString())
            {
                case "session.update":
                    JsonElement input = payload.GetProperty("session").GetProperty("audio").GetProperty("input");
                    Require(input.GetProperty("transcription").GetProperty("model").GetString() == "gpt-live-transcribe" &&
                        input.GetProperty("format").GetProperty("rate").GetInt32() == 24_000 &&
                        input.GetProperty("turn_detection").ValueKind == JsonValueKind.Null,
                        "Realtime opens a 24 kHz live transcription session with manual commits.");
                    Emit("""{"type":"session.updated"}""");
                    break;
                case "input_audio_buffer.append":
                    Emit("""{"type":"conversation.item.input_audio_transcription.delta","item_id":"one","delta":"How did"}""");
                    break;
                case "input_audio_buffer.commit":
                    Committed = true;
                    Emit("""{"type":"input_audio_buffer.committed","item_id":"one","previous_item_id":null}""");
                    Emit("""{"type":"conversation.item.input_audio_transcription.completed","item_id":"one","transcript":"How did you migrate the VPC?"}""");
                    break;
            }
            return ValueTask.CompletedTask;
        }

        public override async ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            pending ??= await events.Reader.ReadAsync(cancellationToken);
            int length = Math.Min(17, pending.Length - offset);
            pending.AsSpan(offset, length).CopyTo(buffer.Span);
            offset += length;
            bool end = offset == pending.Length;
            if (end) { pending = null; offset = 0; }
            return new ValueWebSocketReceiveResult(length, WebSocketMessageType.Text, end);
        }

        private void Emit(string text) => events.Writer.TryWrite(Encoding.UTF8.GetBytes(text));
        public override void Abort() => events.Writer.TryComplete();
        public override void Dispose() => Abort();
        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) => throw new NotSupportedException();
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static void Require(bool success, string description)
    {
        if (!success) throw new Exception(description);
        Console.WriteLine("PASS: " + description);
    }

    private sealed class FakeOpenAi : HttpMessageHandler
    {
        internal int TranscriptionCount { get; private set; }
        internal int AnswerCount { get; private set; }
        internal bool LastAnswerHadImage { get; private set; }
        internal bool Interrupt { get; set; }
        internal Queue<(string Code, int RetryAfter)> Limits { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Headers.Authorization?.ToString() != "Bearer sk-test-synthetic" || request.RequestUri?.Host != "api.openai.com")
                throw new Exception("Unexpected API route or authorization.");
            string body = await request.Content!.ReadAsStringAsync(token);
            if (request.RequestUri.AbsolutePath == "/v1/audio/transcriptions")
            {
                TranscriptionCount++;
                Require(body.Contains("gpt-transcribe") && body.Contains("audio/wav"), "Transcription sends audio and the selected model.");
                if (Limits.TryDequeue(out var limit))
                {
                    var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new { error = new { code = limit.Code } }))
                    };
                    limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(limit.RetryAfter));
                    return limited;
                }
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"text":"How did you fix the outage?"}""") };
            }
            AnswerCount++;
            using var document = JsonDocument.Parse(body);
            var json = document.RootElement;
            Require(request.RequestUri.AbsolutePath == "/v1/responses" && json.GetProperty("model").GetString() == "gpt-6-luna" &&
                json.GetProperty("stream").GetBoolean() &&
                !json.GetProperty("store").GetBoolean(), "Responses request enables streaming and disables response storage.");
            var content = json.GetProperty("input")[0].GetProperty("content");
            LastAnswerHadImage = content.GetArrayLength() > 1;
            string instructions = json.GetProperty("instructions").GetString()!;
            Require(content[0].GetProperty("text").GetString()!.Contains("Documented a safe rollback.") &&
                instructions.Contains("STAR") && instructions.Contains("Follow the user's candidate_notes"),
                "The request carries STAR and follows custom Notes instructions.");
            if (LastAnswerHadImage)
                Require(content[1].GetProperty("image_url").GetString() == "data:image/png;base64,AQID", "Answer submission carries the selected image.");
            const string events = """
                data: {"type":"response.output_text.delta","delta":"I documented"}

                data: {"type":"response.output_text.delta","delta":" a safe rollback."}

                """;
            return new(HttpStatusCode.OK) { Content = new StringContent(events +
                (Interrupt ? "" : "\ndata: {\"type\":\"response.completed\"}\n\n")) };
        }
    }
}
