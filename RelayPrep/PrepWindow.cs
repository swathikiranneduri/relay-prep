using System.IO.Compression;
using System.Threading.Channels;
using System.Xml.Linq;

namespace RelayPrep;

internal sealed partial class PrepWindow : Form
{
    private readonly ComboBox devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox displays = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Label micStatus = Label("Mic off");
    private readonly Label transcriptionStatus = Label("Transcription idle");
    private readonly SignalMeter inputLevel = new() { Dock = DockStyle.Fill, AccessibleName = "Microphone input level" };
    private readonly Label captureStatus = Label("Checking capture exclusion…");
    private readonly Label shortcutStatus = Label("Checking Ctrl+Enter…");
    private readonly Label message = Label("");
    private readonly RichTextBox transcript = Reader("Recent microphone transcript");
    private readonly TextBox question = Box("Type a question or use the latest transcript");
    private readonly RichTextBox chat = Reader("Generated answers");
    private readonly TextBox resume = Box("Paste your résumé or import it");
    private readonly TextBox job = Box("Paste a job description or import it");
    private readonly TextBox noteEditor = Box("Describe how answers should sound, or add facts and examples");
    private readonly List<string> notes = [""];
    private int activeNote;
    private readonly TextBox keyInput = new() { UseSystemPasswordChar = true, Width = 240, AccessibleName = "OpenAI Platform API key" };
    private readonly CheckBox star = new() { Text = "STAR answer", AutoSize = true };
    private readonly CheckBox pin = new() { Text = "Always on top", AutoSize = true };
    private readonly CheckBox economy = new() { Text = "Economy transcription (six-second chunks)", AutoSize = true };
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Surface };
    private readonly Button start = Button("Start mic", accent: true);
    private readonly Button testMic = Button("Test mic");
    private readonly Button refreshMic = Button("Refresh");
    private readonly Button stop = Button("Stop mic");
    private readonly Button send = Button("Generate", accent: true);
    private readonly Button capture = Button("Capture");
    private readonly Button remove = Button("Remove image");
    private readonly Button cancel = Button("Cancel answer");

    private readonly CancellationTokenSource lifetime = new();
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(35) };
    private readonly PlatformClient api;
    private CancellationTokenSource? recording;
    private CancellationTokenSource? answer;
    private byte[]? screenshot;
    private string? key;
    private string? latestLiveTranscript;
    private bool hotkey;
    private bool transparent;
    private bool excludeCapture = true;
    private int opacityPercent = 70;
    private readonly System.Windows.Forms.Timer opacityApply = new() { Interval = 140 };
    private bool movingOrSizing;
    private int latestInputLevel;
    private static readonly string AppearancePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelayPrep", "appearance");
    private static readonly string TranscriptionModePath = Path.Combine(Path.GetDirectoryName(AppearancePath)!, "transcription-mode");

    internal PrepWindow(bool? startTransparent = null)
    {
        try
        {
            string saved = File.Exists(AppearancePath) ? File.ReadAllText(AppearancePath).Trim() : "";
            var parts = saved.Split(':');
            transparent = startTransparent ?? parts[0].Equals("transparent", StringComparison.Ordinal);
            if (parts.Length == 2 && int.TryParse(parts[1], out int value))
                opacityPercent = Math.Clamp(value, opacitySlider.Minimum, opacitySlider.Maximum);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { transparent = false; }
        try { economy.Checked = File.Exists(TranscriptionModePath) && File.ReadAllText(TranscriptionModePath) == "economy"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { economy.Checked = false; }
        api = new(http);
        Text = "Relay Prep";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = false;
        MinimizeBox = false;
        DoubleBuffered = true;
        BackColor = Background;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1056, 690);
        StartPosition = FormStartPosition.CenterScreen;
        stop.Enabled = remove.Enabled = cancel.Enabled = false;
        cancel.Visible = remove.Visible = false;
        pin.Checked = TopMost = true;
        FormClosed += (_, _) =>
        {
            lifetime.Cancel();
            preview.Image?.Dispose();
            diagramImage.Image = null;
            diagramPreview.Image?.Dispose();
            opacityApply.Dispose();
            http.Dispose();
        };
        opacityApply.Tick += (_, _) =>
        {
            opacityApply.Stop();
            SetAppearance(true);
            SaveAppearance();
        };
        start.Click += async (_, _) => await StartMicAsync();
        testMic.Click += async (_, _) => await StartMicAsync(testOnly: true);
        refreshMic.Click += (_, _) => RefreshMicrophones();
        stop.Click += (_, _) =>
        {
            micStatus.Text = "Stopping mic";
            stop.Enabled = false;
            recording?.Cancel();
        };
        send.Click += async (_, _) => await GenerateAsync();
        cancel.Click += (_, _) => answer?.Cancel();
        capture.Click += async (_, _) => await CaptureAsync();
        remove.Click += (_, _) => SetScreenshot(null);
        pin.CheckedChanged += (_, _) => TopMost = pin.Checked;
        economy.CheckedChanged += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TranscriptionModePath)!);
                File.WriteAllText(TranscriptionModePath, economy.Checked ? "economy" : "live");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                message.Text = "Windows could not save the transcription preference.";
            }
        };
        question.AccessibleName = "Optional typed question";

        RefreshMicrophones();
        displays.Items.Add("Relay Prep display");
        foreach (Screen screen in Screen.AllScreens) displays.Items.Add(screen.DeviceName);
        displays.SelectedIndex = 0;
        try { key = WindowsFeatures.LoadKey(); }
        catch (Exception) { message.Text = "Windows could not read the saved key. Save it again in Settings."; }
        if (string.IsNullOrWhiteSpace(key) && message.Text.Length == 0)
            message.Text = "Add an OpenAI Platform key in Settings to transcribe or generate answers.";
    }

    protected override void OnLoad(EventArgs e)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        BuildLayout();
        PerformAutoScale();
        Rectangle screen = Screen.FromPoint(Location).WorkingArea;
        MinimumSize = LimitToScreen(LogicalToDeviceUnits(new Size(470, 450)), screen.Size);
        Size preferred = LimitToScreen(SizeFromClientSize(LogicalToDeviceUnits(new Size(1040, 630))), screen.Size);
        Size = preferred;
        ResumeLayout(performLayout: true);
        Location = new Point(Math.Clamp(Left, screen.Left, screen.Right - Width),
            Math.Clamp(Top, screen.Top, screen.Bottom - Height));
        base.OnLoad(e);
    }

    private static Size LimitToScreen(Size size, Size screen) =>
        new(Math.Min(size.Width, screen.Width), Math.Min(size.Height, screen.Height));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowsFeatures.UseDarkTitleBar(Handle);
        ApplyAppearance();
        hotkey = WindowsFeatures.RegisterShortcut(Handle);
        shortcutStatus.Text = hotkey ? "Ctrl+Enter active" : "Ctrl+Enter in app only";
    }

    internal void SetAppearance(bool useTransparency)
    {
        transparent = useTransparency;
        bool switchingLayerMode = (Opacity < 1) != (transparent && !HighContrast);
        bool temporarilyHidden = switchingLayerMode && Visible;
        if (temporarilyHidden) Hide();
        ApplyAppearance();
        if (temporarilyHidden) Show();
    }

    private void ChangeAppearance()
    {
        opacityApply.Stop();
        SetAppearance(!transparent);
        SaveAppearance();
    }

    private void SaveAppearance()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AppearancePath)!);
            File.WriteAllText(AppearancePath, $"{(transparent ? "transparent" : "dark")}:{opacityPercent}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            message.Text = "Windows could not save the appearance preference.";
        }
    }

    private void ApplyAppearance()
    {
        bool applied = WindowsFeatures.ApplyAppearance(this, transparent && !HighContrast, opacityPercent / 100.0, excludeCapture);
        ShowCaptureStatus(applied);
        appearance.Text = Opacity < 1 ? "Transparent" : "Dark";
    }

    internal void SetCaptureExcluded(bool exclude)
    {
        if (excludeCapture == exclude) return;
        bool wasVisible = Visible;
        if (wasVisible) Hide();
        excludeCapture = exclude;
        ShowInTaskbar = !exclude;
        MinimizeBox = !exclude;
        ApplyAppearance();
        if (wasVisible) Show();
    }

    internal void SetOpacityPercent(int percent) =>
        opacityPercent = Math.Clamp(percent, opacitySlider.Minimum, opacitySlider.Maximum);

    private void ShowCaptureStatus(bool applied)
    {
        captureStatus.Text = !applied ? "Capture status unavailable" : excludeCapture ? "Capture exclusion on" : "Visible in screen shares";
        captureStatus.ForeColor = applied && excludeCapture ? Active : Ink;
        sharing.Text = excludeCapture ? "Show in share" : "Exclude from share";
        capture.Enabled = !excludeCapture || applied;
    }

    protected override void OnResizeBegin(EventArgs e)
    {
        movingOrSizing = true;
        base.OnResizeBegin(e);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        movingOrSizing = false;
        inputLevel.SetLevel(latestInputLevel);
        if (excludeCapture && !WindowsFeatures.IsProtected(Handle)) ShowCaptureStatus(WindowsFeatures.Protect(Handle));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (hotkey) WindowsFeatures.UnregisterShortcut(Handle);
        hotkey = false;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        // The native message must be handled synchronously. Generation posts to the UI queue.
        if (m.Msg == WindowsFeatures.HotkeyMessage && m.WParam.ToInt32() == WindowsFeatures.HotkeyId)
        {
            BeginInvoke(async () => await GenerateAsync());
            return;
        }
        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!hotkey && keyData == (Keys.Control | Keys.Enter))
        {
            BeginInvoke(async () => await GenerateAsync());
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Panel SettingsPage()
    {
        var page = Card();
        var save = Button("Save key", accent: true);
        var clear = Button("Forget saved key");
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true };
        var account = Grid(1, AutoRow(), AutoRow(), AutoRow(), AutoRow(), AutoRow(), AutoRow());
        account.Margin = new Padding(0, 0, 12, 0);
        account.Controls.Add(Heading("OpenAI Platform"), 0, 0);
        keyInput.BackColor = Field;
        keyInput.ForeColor = Ink;
        keyInput.PlaceholderText = "API key";
        keyInput.Dock = DockStyle.Top;
        account.Controls.Add(keyInput, 0, 1);
        account.Controls.Add(Flow(save, clear), 0, 2);
        account.Controls.Add(Label("Windows encrypts your saved API key."), 0, 3);
        pin.ForeColor = Ink;
        account.Controls.Add(Flow(pin), 0, 4);
        account.Controls.Add(Flow(appearance), 0, 5);
        body.Controls.Add(account);
        var controls = Grid(1, AutoRow(), FixedRow(42), AutoRow(), AutoRow(), AutoRow(), AutoRow());
        controls.Controls.Add(Heading("Microphone and display"), 0, 0);
        var mic = Grid(2, FillRow());
        mic.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mic.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleSelector(devices, "Microphone");
        mic.Controls.Add(devices, 0, 0);
        mic.Controls.Add(Flow(refreshMic, testMic), 1, 0);
        controls.Controls.Add(mic, 0, 1);
        economy.ForeColor = Ink;
        controls.Controls.Add(Flow(economy), 0, 2);
        StyleSelector(displays, "Display to capture");
        controls.Controls.Add(displays, 0, 3);
        var opacityLabel = Label($"Window opacity: {opacityPercent}%");
        opacitySlider.Value = opacityPercent;
        opacitySlider.AccessibleName = "Window opacity";
        opacitySlider.Enabled = !HighContrast;
        opacitySlider.ValueChanged += (_, _) =>
        {
            SetOpacityPercent(opacitySlider.Value);
            opacityLabel.Text = $"Window opacity: {opacityPercent}%";
            opacityApply.Stop();
            opacityApply.Start();
        };
        controls.Controls.Add(opacityLabel, 0, 4);
        controls.Controls.Add(Flow(opacitySlider), 0, 5);
        body.Controls.Add(controls);
        body.SizeChanged += (_, _) =>
        {
            int width = body.ClientSize.Width;
            int sectionWidth = width < LogicalToDeviceUnits(710)
                ? Math.Max(1, width - LogicalToDeviceUnits(22))
                : (width - LogicalToDeviceUnits(24)) / 2;
            foreach (Control section in body.Controls)
            {
                section.Dock = DockStyle.None;
                section.Size = new Size(sectionWidth, LogicalToDeviceUnits(182));
            }
        };
        page.Controls.Add(body);
        save.Click += (_, _) =>
        {
            string supplied = keyInput.Text.Trim();
            if (!supplied.StartsWith("sk-", StringComparison.Ordinal) || supplied.Length < 20 || supplied.Any(char.IsWhiteSpace))
            {
                message.Text = "Enter a valid Platform API key.";
                return;
            }
            try
            {
                WindowsFeatures.SaveKey(supplied);
                key = supplied;
                keyInput.Clear();
                message.Text = "API key saved for this Windows account.";
            }
            catch (Exception) { message.Text = "Windows could not save the API key."; }
        };
        clear.Click += (_, _) =>
        {
            try
            {
                WindowsFeatures.RemoveKey();
                key = null;
                keyInput.Clear();
                message.Text = "Saved API key removed.";
            }
            catch (Exception) { message.Text = "Windows could not remove the API key."; }
        };
        return page;
    }

    private Panel DocsPage()
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        var layout = Grid(2, FillRow());
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var left = ContextPage("Resume", resume);
        left.Margin = new Padding(0, 0, 10, 0);
        layout.Controls.Add(left, 0, 0);
        layout.Controls.Add(ContextPage("Job description", job), 1, 0);
        panel.Controls.Add(layout);
        return panel;
    }

    private Panel ContextPage(string name, TextBox editor)
    {
        var page = Card();
        var grid = Grid(1, new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.AutoSize),
            new RowStyle(SizeType.Percent, 100));
        var path = new TextBox
        {
            AccessibleName = name + " file path", PlaceholderText = "Path to a TXT, MD, or DOCX file",
            Dock = DockStyle.Top, BackColor = Field, ForeColor = Ink
        };
        var load = Button("Import");
        load.Click += (_, _) =>
        {
            string file = path.Text.Trim().Trim('"');
            if (file.Length > 0) Import(file);
        };
        void Import(string file)
        {
            try
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is not (".txt" or ".md" or ".docx")) throw new IOException();
                editor.Text = ReadContext(file);
                path.Clear();
                message.Text = $"{name} added for this session.";
            }
            catch (Exception) { message.Text = "Could not open that document. You can paste its text."; }
        }
        editor.AllowDrop = true;
        editor.DragEnter += (_, args) => args.Effect = args.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        editor.DragDrop += (_, args) =>
        {
            if (args.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files) Import(files[0]);
        };
        grid.Controls.Add(Heading(name), 0, 0);
        var import = Grid(2, FillRow());
        import.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        import.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        import.Controls.Add(path, 0, 0);
        import.Controls.Add(Flow(load), 1, 0);
        grid.Controls.Add(import, 0, 1);
        grid.Controls.Add(Editor(editor), 0, 2);
        page.Controls.Add(grid);
        return page;
    }

    private Panel NotesPage()
    {
        var page = Card();
        var layout = Grid(1, FixedRow(42), FillRow());
        var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        StyleSelector(picker, "Response note");
        var add = Button("+ Add note");
        var removeNote = Button("Remove note");
        int sequence = 1;
        picker.Items.Add("Note 1");
        picker.SelectedIndex = 0;
        removeNote.Enabled = false;
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0) return;
            activeNote = picker.SelectedIndex;
            noteEditor.Text = notes[activeNote];
        };
        noteEditor.TextChanged += (_, _) => notes[activeNote] = noteEditor.Text;
        add.Click += (_, _) =>
        {
            notes.Add("");
            picker.SelectedIndex = picker.Items.Add($"Note {++sequence}");
            removeNote.Enabled = true;
            noteEditor.Focus();
        };
        removeNote.Click += (_, _) =>
        {
            int index = activeNote;
            notes.RemoveAt(index);
            picker.Items.RemoveAt(index);
            picker.SelectedIndex = Math.Min(index, notes.Count - 1);
            activeNote = picker.SelectedIndex;
            noteEditor.Text = notes[activeNote];
            removeNote.Enabled = notes.Count > 1;
        };
        layout.Controls.Add(Flow(picker, add, removeNote), 0, 0);
        layout.Controls.Add(Editor(noteEditor), 0, 1);
        page.Controls.Add(layout);
        return page;
    }

    private static string ReadContext(string path)
    {
        if (new FileInfo(path).Length > 8_000_000) throw new IOException();
        if (!Path.GetExtension(path).Equals(".docx", StringComparison.OrdinalIgnoreCase))
            return Limit(File.ReadAllText(path), 24_000);
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("word/document.xml") ?? throw new IOException();
        if (entry.Length > 8_000_000) throw new IOException();
        using var source = entry.Open();
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var paragraphs = XDocument.Load(source).Descendants(w + "p")
            .Select(paragraph => string.Concat(paragraph.Descendants(w + "t").Select(text => text.Value)));
        return Limit(string.Join(Environment.NewLine, paragraphs), 24_000);
    }

    private void RefreshMicrophones()
    {
        string? selected = (devices.SelectedItem as MicrophoneDevice)?.Name;
        var inputs = Microphone.Devices().ToArray();
        devices.Items.Clear();
        devices.Items.AddRange(inputs);
        if (inputs.Length > 0)
            devices.SelectedIndex = Math.Max(0, Array.FindIndex(inputs, input => input.Name == selected));
        start.Enabled = testMic.Enabled = inputs.Length > 0;
        micStatus.Text = inputs.Length > 0 ? "Mic off" : "No input found";
    }

    private async Task StartMicAsync(bool testOnly = false)
    {
        if (recording is not null || devices.SelectedItem is not MicrophoneDevice device) return;
        string currentKey = "";
        if (!testOnly && !TryKey(out currentKey)) return;
        bool useLive = !testOnly && !economy.Checked;
        string transcriptBeforeRecording = transcript.Text;
        using var session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        if (testOnly) session.CancelAfter(TimeSpan.FromSeconds(7));
        recording = session;
        start.Enabled = devices.Enabled = refreshMic.Enabled = testMic.Enabled = economy.Enabled = false;
        stop.Enabled = true;
        micStatus.Text = "Opening input";
        transcriptionStatus.Text = testOnly ? "Local mic test" : useLive ? "Connecting live transcript" : "Waiting for audio";
        message.Text = testOnly ? "Speak normally for a few seconds. This test stays on your PC." : "";
        int largestPeak = 0;
        int skippedChunks = 0;
        var micReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var audio = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(useLive ? 25 : 10) { FullMode = BoundedChannelFullMode.DropOldest },
            _ =>
            {
                int skipped = Interlocked.Increment(ref skippedChunks);
                if (skipped != 1 && skipped % 5 != 0) return;
                Post(() => message.Text = "The connection fell behind. Some older microphone audio was skipped.");
            });
        Task producer = Task.Run(() =>
        {
            try
            {
                Microphone.Record(device.Id,
                    () =>
                    {
                        micReady.TrySetResult();
                        Post(() => { if (!session.IsCancellationRequested) micStatus.Text = "Listening"; });
                    },
                    peak =>
                    {
                        largestPeak = Math.Max(largestPeak, peak);
                        bool signal = largestPeak >= Microphone.SignalThreshold;
                        Post(() =>
                        {
                            if (session.IsCancellationRequested) return;
                            latestInputLevel = peak == 0 ? 0 : Math.Clamp((int)((20 * Math.Log10(peak / 32768.0) + 65) / .65), 0, 100);
                            if (!movingOrSizing) inputLevel.SetLevel(latestInputLevel);
                            micStatus.Text = signal ? "Input detected" : "No signal yet";
                        });
                    },
                    testOnly || useLive ? null : wav => audio.Writer.TryWrite(wav), session.Token,
                    useLive ? (pcm, rate, channels) => audio.Writer.TryWrite(LiveTranscriber.ToMono24k(pcm, rate, channels)) : null);
            }
            finally { audio.Writer.TryComplete(); }
        });
        try
        {
            if (useLive)
            {
                if (await Task.WhenAny(micReady.Task, producer) == producer) await producer;
                if (!session.IsCancellationRequested)
                    await new LiveTranscriber().RunAsync(currentKey, audio.Reader, line =>
                    {
                        Volatile.Write(ref latestLiveTranscript, JoinTranscript(transcriptBeforeRecording, line));
                        Post(() =>
                        {
                            string? live = Volatile.Read(ref latestLiveTranscript);
                            if (ReferenceEquals(recording, session) && live is not null)
                                ShowTranscript(live);
                        });
                    }, () => Post(() => transcriptionStatus.Text = "Live transcription"), lifetime.Token, session.Token);
                transcriptionStatus.Text = "Live transcription stopped";
            }
            else await ReadEconomyTranscriptAsync(audio.Reader, currentKey, session.Token);
            await producer;
            if (testOnly)
            {
                transcriptionStatus.Text = largestPeak >= Microphone.SignalThreshold ? "Mic test passed" : "Mic test: no signal";
                message.Text = largestPeak >= Microphone.SignalThreshold ? "Windows received audio from the selected microphone."
                    : "Windows opened the microphone but received no audible signal. Check mute or select another input.";
            }
            else if (largestPeak < Microphone.SignalThreshold)
            {
                transcriptionStatus.Text = "No signal";
                message.Text = "The input opened but was silent. Run Test mic or select a different device.";
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (OperationCanceledException) when (session.IsCancellationRequested)
        {
            transcriptionStatus.Text = useLive ? "Live transcription stopped" : "Stopped during API cooldown";
            message.Text = useLive ? "The live session stopped before all audio could be finalized."
                : "Some queued audio could not be transcribed before you stopped.";
        }
        catch (Exception error)
        {
            if (!IsDisposed)
            {
                transcriptionStatus.Text = error is PlatformLimitException limit ? limit.Status
                    : testOnly ? "Mic test failed" : "Transcription stopped";
                message.Text = Failure(error);
            }
        }
        finally
        {
            await session.CancelAsync();
            try { await producer; } catch (Exception) { /* Already reported above. */ }
            recording = null;
            if (!IsDisposed)
            {
                string? live = Interlocked.Exchange(ref latestLiveTranscript, null);
                if (live is not null) ShowTranscript(live);
                micStatus.Text = "Mic off";
                latestInputLevel = 0;
                inputLevel.SetLevel(0);
                stop.Enabled = false;
                start.Enabled = devices.Enabled = refreshMic.Enabled = testMic.Enabled = economy.Enabled = true;
            }
        }
    }

    private async Task ReadEconomyTranscriptAsync(ChannelReader<byte[]> audio, string currentKey, CancellationToken stopToken)
    {
        long nextRequestAt = 0;
        await foreach (byte[] wav in audio.ReadAllAsync(lifetime.Token))
        {
            long wait = nextRequestAt - Environment.TickCount64;
            if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait), lifetime.Token);
            transcriptionStatus.Text = "Transcribing audio";
            string line = await api.TranscribeAsync(currentKey, wav, lifetime.Token,
                delay => transcriptionStatus.Text = $"OpenAI rate limit. Retrying in {Math.Ceiling(delay.TotalSeconds):0}s",
                stopToken);
            nextRequestAt = Environment.TickCount64 + 3000;
            transcriptionStatus.Text = line.Length > 0 ? "Transcript received" : "No speech recognized";
            if (line.Length > 0) ShowTranscript(JoinTranscript(transcript.Text, line));
        }
    }

    private static string JoinTranscript(string previous, string next)
    {
        if (next.Length == 0) return previous;
        string text = previous.Length == 0 ? next : previous + Environment.NewLine + next;
        return text.Length > 15_000 ? text[^15_000..] : text;
    }

    private void ShowTranscript(string text)
    {
        if (transcript.Text == text) return;
        transcript.Text = text;
        transcript.SelectionStart = transcript.TextLength;
        transcript.ScrollToCaret();
    }

    private async Task GenerateAsync()
    {
        if (answer is not null || !TryKey(out string currentKey)) return;
        string prompt = question.Text.Trim();
        string recent = (Volatile.Read(ref latestLiveTranscript) ?? transcript.Text).Trim();
        if (recent.Length > 4000) recent = recent[^4000..];
        var image = screenshot;
        if (prompt.Length == 0 && recent.Length == 0 && image is null)
        {
            message.Text = "Type a question, start the mic, or attach a screenshot.";
            return;
        }
        string requestQuestion = prompt.Length == 0 && image is not null
            ? "Explain what is shown in the attached screenshot. Use the conversation only when it helps interpret the image."
            : prompt;
        var input = new AnswerInput(Limit(requestQuestion, 5000), recent, Limit(resume.Text, 24_000),
            Limit(job.Text, 24_000), Limit(string.Join("\n\n", notes.Where(note => !string.IsNullOrWhiteSpace(note))), 24_000), star.Checked, image);
        using var session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        session.CancelAfter(TimeSpan.FromSeconds(90));
        answer = session;
        send.Enabled = false;
        cancel.Visible = cancel.Enabled = true;
        ShowPage(0);
        var page = BeginAnswer(prompt.Length > 0 ? Limit(prompt, 5000)
            : image is not null ? "Screenshot" : "Latest transcript");
        if (image is not null && ReferenceEquals(image, screenshot)) SetScreenshot(null);
        question.Clear();
        message.Text = "Generating…";
        try
        {
            await api.AnswerAsync(currentKey, input, delta => AppendAnswer(page, delta), session.Token);
            message.Text = "Answer ready.";
        }
        catch (Exception error)
        {
            if (!IsDisposed)
            {
                message.Text = error is OperationCanceledException ? "Answer stopped." : Failure(error);
                if (question.TextLength == 0) question.Text = prompt;
                if (image is not null && screenshot is null) SetScreenshot(image);
            }
        }
        finally
        {
            answer = null;
            FinishAnswer(page);
            if (!IsDisposed) { send.Enabled = true; cancel.Visible = cancel.Enabled = false; }
        }
    }

    private async Task CaptureAsync()
    {
        capture.Enabled = false;
        bool hideForCapture = !excludeCapture && Visible;
        try
        {
            Screen target = displays.SelectedIndex == 0 ? Screen.FromHandle(Handle)
                : Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName == displays.SelectedItem as string) ?? Screen.FromHandle(Handle);
            if (hideForCapture) Hide();
            byte[] image = await WindowsFeatures.CaptureAsync(Handle, target.Bounds, requireExclusion: excludeCapture);
            if (IsDisposed) return;
            SetScreenshot(image);
            message.Text = "Preview ready. Generate sends this image to OpenAI.";
        }
        catch (Exception error) { if (!IsDisposed) message.Text = Failure(error); }
        finally
        {
            if (!IsDisposed)
            {
                if (hideForCapture) Show();
                capture.Enabled = !excludeCapture || WindowsFeatures.IsProtected(Handle);
            }
        }
    }

    private void SetScreenshot(byte[]? image)
    {
        preview.Image?.Dispose();
        preview.Image = null;
        screenshot = image;
        remove.Visible = remove.Enabled = image is not null;
        attachmentColumn.Width = image is null ? 0 : LogicalToDeviceUnits(104);
        attachment.Visible = image is not null;
        if (image is null) return;
        using var stream = new MemoryStream(image);
        using var original = Image.FromStream(stream);
        preview.Image = new Bitmap(original);
    }

    private bool TryKey(out string current)
    {
        current = key ?? "";
        if (current.Length > 0) return true;
        message.Text = "Add an OpenAI Platform key in Settings first.";
        return false;
    }

    private void Post(Action action)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(action); }
        catch (InvalidOperationException) { /* The window closed while recording stopped. */ }
    }

    private static string Failure(Exception error) => error switch
    {
        InvalidOperationException => error.Message,
        HttpRequestException or System.Net.WebSockets.WebSocketException => "Could not reach OpenAI. Check the network and try again.",
        OperationCanceledException => "The request timed out.",
        _ => "The operation failed. Try again."
    };

    private static string Limit(string value, int maximum) => value.Length > maximum ? value[..maximum] : value;
}
