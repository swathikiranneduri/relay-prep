using System.IO.Compression;
using System.Threading.Channels;
using System.Xml.Linq;

namespace RelayPrep;

internal sealed class PrepWindow : Form
{
    private static readonly Color Ink = Color.FromArgb(25, 50, 45);
    private static readonly Color Muted = Color.FromArgb(67, 91, 81);
    private static readonly Color Paper = Color.FromArgb(242, 246, 235);
    private static readonly Color Mint = Color.FromArgb(208, 237, 181);
    private readonly ComboBox devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 315 };
    private readonly ComboBox displays = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly Label micStatus = Label("Mic off");
    private readonly Label captureStatus = Label("Checking capture exclusion…");
    private readonly Label shortcutStatus = Label("Checking Ctrl+Enter…");
    private readonly Label message = Label("");
    private readonly TextBox transcript = Box("Recent microphone transcript", readOnly: true);
    private readonly TextBox question = Box("Type a question or use the latest transcript");
    private readonly TextBox chat = Box("Answers appear here", readOnly: true);
    private readonly TextBox resume = Box("Paste your résumé or import it");
    private readonly TextBox job = Box("Paste a job description or import it");
    private readonly TextBox notes = Box("Add facts and examples you want to use in your answers");
    private readonly TextBox keyInput = new() { UseSystemPasswordChar = true, Width = 320, AccessibleName = "OpenAI Platform API key" };
    private readonly CheckBox star = new() { Text = "STAR answer", AutoSize = true };
    private readonly CheckBox pin = new() { Text = "Always on top", AutoSize = true };
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Paper };
    private readonly Button start = Button("Start mic", accent: true);
    private readonly Button stop = Button("Stop mic");
    private readonly Button send = Button("Generate", accent: true);
    private readonly Button capture = Button("Capture");
    private readonly Button remove = Button("Remove image");
    private readonly Button cancel = Button("Cancel answer");
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly CancellationTokenSource lifetime = new();
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(35) };
    private readonly PlatformClient api;
    private CancellationTokenSource? recording;
    private CancellationTokenSource? answer;
    private byte[]? screenshot;
    private string? key;
    private bool hotkey;

    internal PrepWindow()
    {
        api = new(http);
        Text = "Relay Prep";
        Icon = SystemIcons.Application;
        BackColor = Paper;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        MinimumSize = new Size(870, 675);
        ClientSize = new Size(990, 745);
        StartPosition = FormStartPosition.CenterScreen;
        stop.Enabled = remove.Enabled = cancel.Enabled = false;
        FormClosed += (_, _) =>
        {
            lifetime.Cancel();
            preview.Image?.Dispose();
            http.Dispose();
        };
        start.Click += async (_, _) => await StartMicAsync();
        stop.Click += (_, _) =>
        {
            micStatus.Text = "Finishing transcription…";
            stop.Enabled = false;
            recording?.Cancel();
        };
        send.Click += async (_, _) => await GenerateAsync();
        cancel.Click += (_, _) => answer?.Cancel();
        capture.Click += async (_, _) => await CaptureAsync();
        remove.Click += (_, _) => SetScreenshot(null);
        pin.CheckedChanged += (_, _) => TopMost = pin.Checked;
        question.AccessibleName = "Optional typed question";

        var root = Grid(1, new Padding(22, 16, 22, 12));
        root.RowStyles.Add(new(SizeType.Absolute, 68));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Absolute, 48));
        var header = Grid(2);
        header.ColumnStyles.Add(new(SizeType.Percent, 54));
        header.ColumnStyles.Add(new(SizeType.Percent, 46));
        var title = Label("Relay Prep");
        title.Font = new Font("Segoe UI", 25, FontStyle.Bold);
        header.Controls.Add(title, 0, 0);
        var flags = Flow(captureStatus, shortcutStatus, pin);
        flags.FlowDirection = FlowDirection.RightToLeft;
        header.Controls.Add(flags, 1, 0);
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(tabs, 0, 1);
        root.Controls.Add(message, 0, 2);
        message.MaximumSize = new Size(810, 43);
        Controls.Add(root);

        var session = new TabPage("Session") { BackColor = Paper };
        var workspace = Grid(2, new Padding(10));
        workspace.ColumnStyles.Add(new(SizeType.Percent, 45));
        workspace.ColumnStyles.Add(new(SizeType.Percent, 55));
        var listening = Grid(1, new Padding(10));
        foreach (int size in new[] { 30, 37, 41, 27, 0 })
            listening.RowStyles.Add(new(size == 0 ? SizeType.Percent : SizeType.Absolute, size == 0 ? 100 : size));
        listening.Controls.Add(Heading("Listen"), 0, 0);
        listening.Controls.Add(devices, 0, 1);
        listening.Controls.Add(Flow(start, stop, micStatus), 0, 2);
        listening.Controls.Add(Label("Recent transcript"), 0, 3);
        listening.Controls.Add(transcript, 0, 4);
        workspace.Controls.Add(listening, 0, 0);

        var responding = Grid(1, new Padding(10));
        foreach (int size in new[] { 30, 0, 27, 66, 39, 110, 40 })
            responding.RowStyles.Add(new(size == 0 ? SizeType.Percent : SizeType.Absolute, size == 0 ? 100 : size));
        responding.Controls.Add(Heading("Answer"), 0, 0);
        responding.Controls.Add(chat, 0, 1);
        responding.Controls.Add(Label("Question (optional)"), 0, 2);
        responding.Controls.Add(question, 0, 3);
        responding.Controls.Add(Flow(displays, capture, remove), 0, 4);
        responding.Controls.Add(preview, 0, 5);
        responding.Controls.Add(Flow(send, star, cancel), 0, 6);
        workspace.Controls.Add(responding, 1, 0);
        session.Controls.Add(workspace);
        tabs.TabPages.Add(session);
        tabs.TabPages.Add(ContextTab("Résumé", resume));
        tabs.TabPages.Add(ContextTab("Job description", job));
        tabs.TabPages.Add(ContextTab("Notes", notes));
        tabs.TabPages.Add(SettingsTab());

        foreach (var device in Microphone.Devices()) devices.Items.Add(device);
        if (devices.Items.Count > 0) devices.SelectedIndex = 0;
        else { start.Enabled = false; micStatus.Text = "No microphone found"; }
        displays.Items.Add("Relay Prep display");
        foreach (Screen screen in Screen.AllScreens) displays.Items.Add(screen.DeviceName);
        displays.SelectedIndex = 0;
        try { key = WindowsFeatures.LoadKey(); }
        catch (Exception) { message.Text = "Windows could not read the saved key. Save it again in Settings."; }
        if (string.IsNullOrWhiteSpace(key) && message.Text.Length == 0)
            message.Text = "Add an OpenAI Platform key in Settings to transcribe or generate answers.";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        bool protectedWindow = WindowsFeatures.Protect(Handle);
        captureStatus.Text = protectedWindow ? "Capture exclusion on" : "Capture exclusion unavailable";
        capture.Enabled = protectedWindow;
        hotkey = WindowsFeatures.RegisterShortcut(Handle);
        shortcutStatus.Text = hotkey ? "Ctrl+Enter active" : "Ctrl+Enter in app only";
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

    private TabPage SettingsTab()
    {
        var page = new TabPage("Settings") { BackColor = Paper };
        var save = Button("Save key", accent: true);
        var clear = Button("Forget saved key");
        var body = Grid(1, new Padding(20));
        foreach (int size in new[] { 33, 43, 40, 50, 0 })
            body.RowStyles.Add(new(size == 0 ? SizeType.Percent : SizeType.Absolute, size == 0 ? 100 : size));
        body.Controls.Add(Heading("OpenAI Platform"), 0, 0);
        body.Controls.Add(Flow(keyInput, save, clear), 0, 1);
        body.Controls.Add(Label("Windows encrypts the saved key for your account."), 0, 2);
        body.Controls.Add(Label("Mic audio is sent while recording. Context and screenshots are sent when you generate."), 0, 3);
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

    private TabPage ContextTab(string name, TextBox editor)
    {
        var page = new TabPage(name) { BackColor = Paper };
        var grid = Grid(1, new Padding(20));
        grid.RowStyles.Add(new(SizeType.Absolute, 45));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        var load = Button("Import text or DOCX");
        load.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Context files|*.txt;*.md;*.docx", CheckFileExists = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                editor.Text = ReadContext(picker.FileName);
                message.Text = $"{name} added for this session.";
            }
            catch (Exception) { message.Text = "Could not open that document. You can paste its text."; }
        };
        grid.Controls.Add(Flow(load), 0, 0);
        grid.Controls.Add(editor, 0, 1);
        page.Controls.Add(grid);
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

    private async Task StartMicAsync()
    {
        if (recording is not null || devices.SelectedItem is not MicrophoneDevice device || !TryKey(out string currentKey))
            return;
        using var session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        recording = session;
        start.Enabled = devices.Enabled = false;
        stop.Enabled = true;
        micStatus.Text = "Starting mic…";
        var audio = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(5) { FullMode = BoundedChannelFullMode.DropOldest });
        Task producer = Task.Run(() =>
        {
            try
            {
                Microphone.Record(device.Id,
                    () => Post(() => { if (!session.IsCancellationRequested) micStatus.Text = "Recording"; }),
                    wav => audio.Writer.TryWrite(wav), session.Token);
            }
            finally { audio.Writer.TryComplete(); }
        });
        try
        {
            await foreach (byte[] wav in audio.Reader.ReadAllAsync(lifetime.Token))
            {
                string line = await api.TranscribeAsync(currentKey, wav, lifetime.Token);
                if (line.Length > 0)
                {
                    string text = transcript.Text + (transcript.TextLength == 0 ? "" : Environment.NewLine) + line;
                    transcript.Text = text.Length > 15_000 ? text[^15_000..] : text;
                    transcript.SelectionStart = transcript.TextLength;
                    transcript.ScrollToCaret();
                }
            }
            await producer;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { if (!IsDisposed) message.Text = Failure(error); }
        finally
        {
            await session.CancelAsync();
            try { await producer; } catch (Exception) { /* Already reported above. */ }
            recording = null;
            if (!IsDisposed)
            {
                micStatus.Text = "Mic off";
                stop.Enabled = false;
                start.Enabled = devices.Enabled = true;
            }
        }
    }

    private async Task GenerateAsync()
    {
        if (answer is not null || !TryKey(out string currentKey)) return;
        string prompt = question.Text.Trim();
        string recent = transcript.Text.Trim();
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
            Limit(job.Text, 24_000), Limit(notes.Text, 24_000), star.Checked, image);
        using var session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        session.CancelAfter(TimeSpan.FromSeconds(90));
        answer = session;
        send.Enabled = false;
        cancel.Enabled = true;
        tabs.SelectedIndex = 0;
        if (chat.TextLength > 30_000) chat.Text = chat.Text[^20_000..];
        chat.AppendText((chat.TextLength == 0 ? "" : "\r\n\r\n") + (prompt.Length > 0
            ? "You: " + prompt : image is not null ? "You: Screenshot" : "You: Latest transcript") + "\r\nRelay Prep: ");
        if (image is not null && ReferenceEquals(image, screenshot)) SetScreenshot(null);
        question.Clear();
        message.Text = "Generating…";
        try
        {
            await api.AnswerAsync(currentKey, input, delta => chat.AppendText(delta), session.Token);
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
            if (!IsDisposed) { send.Enabled = true; cancel.Enabled = false; }
        }
    }

    private async Task CaptureAsync()
    {
        capture.Enabled = false;
        try
        {
            Screen target = displays.SelectedIndex == 0 ? Screen.FromHandle(Handle)
                : Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName == displays.SelectedItem as string) ?? Screen.FromHandle(Handle);
            byte[] image = await WindowsFeatures.CaptureAsync(Handle, target.Bounds);
            if (IsDisposed) return;
            SetScreenshot(image);
            message.Text = "Preview ready. Generate sends this image to OpenAI.";
        }
        catch (Exception error) { if (!IsDisposed) message.Text = Failure(error); }
        finally { if (!IsDisposed) capture.Enabled = WindowsFeatures.IsProtected(Handle); }
    }

    private void SetScreenshot(byte[]? image)
    {
        preview.Image?.Dispose();
        preview.Image = null;
        screenshot = image;
        remove.Enabled = image is not null;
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

    private static string Failure(Exception error) => error is InvalidOperationException or HttpRequestException
        ? error is HttpRequestException ? "Could not reach OpenAI. Check the network and try again." : error.Message
        : error is OperationCanceledException ? "The request timed out." : "The operation failed. Try again.";

    private static string Limit(string value, int maximum) => value.Length > maximum ? value[..maximum] : value;
    private static TableLayoutPanel Grid(int columns, Padding padding = default) =>
        new() { Dock = DockStyle.Fill, ColumnCount = columns, Padding = padding };
    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        panel.Controls.AddRange(controls);
        return panel;
    }
    private static TextBox Box(string placeholder, bool readOnly = false) =>
        new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            PlaceholderText = placeholder, AccessibleName = placeholder, ReadOnly = readOnly, BackColor = Color.White,
            ForeColor = Ink, MaxLength = 24_000 };
    private static Label Label(string text) =>
        new() { Text = text, AutoSize = true, ForeColor = Muted, Margin = new Padding(3, 8, 5, 2) };
    private static Label Heading(string text)
    {
        var label = Label(text);
        label.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        label.ForeColor = Ink;
        label.Margin = new Padding(3, 0, 3, 0);
        return label;
    }
    private static Button Button(string text, bool accent = false)
    {
        var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat,
            BackColor = accent ? Mint : Color.White, ForeColor = Ink, Padding = new Padding(6, 1, 6, 1) };
        button.FlatAppearance.BorderColor = Color.FromArgb(179, 199, 175);
        return button;
    }
}
