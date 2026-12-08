using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using RelayPrep;

internal static class Checks
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (!args.Contains("--network-only"))
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            int preview = Array.IndexOf(args, "--layout-preview");
            CheckWindow(preview >= 0 ? args[preview + 1] : null);
            CheckLauncher();
        }
        CheckTransportAsync().GetAwaiter().GetResult();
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
                button.Visible && button.Text is "Session" or "Résumé" or "Job" or "Notes" or "Settings"))
            {
                page.PerformClick();
                Application.DoEvents();
                foreach (Control control in Descendants(window).Where(control => control.Visible &&
                    control is Label or Button or CheckBox or ComboBox))
                {
                    Size preferred = control.GetPreferredSize(Size.Empty);
                    int height = control is ComboBox ? control.Font.Height + 4 : preferred.Height;
                    if (control.Height < height || control.Left < 0 || control.Right > control.Parent!.ClientSize.Width ||
                        control.Top < 0 || control.Bottom > control.Parent.ClientSize.Height)
                        layoutErrors.Add($"Clipped '{control.Text}' at {size}: {control.Bounds}, preferred {preferred}, parent {control.Parent!.ClientRectangle}.");
                }
                if (page.Text == "Session")
                {
                    RichTextBox answerBox = Descendants(window).OfType<RichTextBox>().Single(box => box.AccessibleName == "Generated answers");
                    if (answerBox.Parent!.Height < window.LogicalToDeviceUnits(85))
                        layoutErrors.Add($"Answer pane too short at {size}: {answerBox.Parent.Height} pixels.");
                }
            }
        }
        if (layoutErrors.Count > 0) throw new Exception(string.Join(Environment.NewLine, layoutErrors));
        Console.WriteLine($"PASS: navigation, labels, and controls fit at default, minimum, and large window sizes (DPI {window.DeviceDpi}).");

        if (previewPath is not null)
        {
            Descendants(window).OfType<Button>().Single(button => button.Text == "Session").PerformClick();
            window.ClientSize = window.LogicalToDeviceUnits(new Size(658, 640));
            Application.DoEvents();
            using var image = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(previewPath);
        }
    }

    private static void CheckLauncher()
    {
        Color baseline = Color.FromArgb(38, 119, 217);
        using var background = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Bounds = Screen.FromPoint(Cursor.Position).WorkingArea, BackColor = baseline, ShowInTaskbar = false
        };
        background.Show();
        using var launcher = new PrepLauncher(startTransparent: true);
        launcher.Show();
        Application.DoEvents();
        Require(WindowsFeatures.IsProtected(launcher.Handle), "The launcher retains capture exclusion.");
        Console.WriteLine($"Launcher opacity: {launcher.Opacity:F2}.");
        Descendants(launcher).OfType<Button>().Single(button => button.Text == "Open session").PerformClick();
        Application.DoEvents();
        var session = Application.OpenForms.OfType<PrepWindow>().Single();
        Require(session.Visible && WindowsFeatures.IsProtected(session.Handle), "Opening a session shows a second protected window.");
        Console.WriteLine($"Session opacity: {session.Opacity:F2}.");
        CheckCapturePixel(launcher, baseline);
        CheckCapturePixel(session, baseline);
        session.SetAppearance(false);
        Require(session.Opacity == 1 && WindowsFeatures.IsProtected(session.Handle), "Dark mode retains capture exclusion.");
        CheckCapturePixel(session, baseline);
        session.SetAppearance(true);
        Require(WindowsFeatures.IsProtected(session.Handle), "Switching back to Transparent retains capture exclusion.");
        session.Close();
        Require(launcher.Visible, "Closing a session returns to the launcher.");
        launcher.Close();
    }

    private static void CheckCapturePixel(Form window, Color expected)
    {
        var point = new Point(window.Left + window.Width / 2, window.Top + window.Height / 2);
        var capture = WindowsFeatures.CaptureAsync(window.Handle, new Rectangle(point, new Size(1, 1)));
        long deadline = Environment.TickCount64 + 5_000;
        while (!capture.IsCompleted && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Require(capture.IsCompleted, "The desktop capture completed.");
        using var bytes = new MemoryStream(capture.GetAwaiter().GetResult());
        using var image = new Bitmap(bytes);
        Require(image.GetPixel(0, 0).ToArgb() == expected.ToArgb(),
            $"{window.Text} at {window.Opacity:P0} opacity is absent from the local capture over a blue baseline.");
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

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Headers.Authorization?.ToString() != "Bearer sk-test-synthetic" || request.RequestUri?.Host != "api.openai.com")
                throw new Exception("Unexpected API route or authorization.");
            string body = await request.Content!.ReadAsStringAsync(token);
            if (request.RequestUri.AbsolutePath == "/v1/audio/transcriptions")
            {
                TranscriptionCount++;
                Require(body.Contains("gpt-transcribe") && body.Contains("audio/wav"), "Transcription sends audio and the selected model.");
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
            Require(content[0].GetProperty("text").GetString()!.Contains("Documented a safe rollback.") &&
                json.GetProperty("instructions").GetString()!.Contains("STAR"), "Answer request carries context and STAR instructions.");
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
