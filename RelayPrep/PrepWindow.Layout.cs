using System.Drawing.Drawing2D;

namespace RelayPrep;

internal sealed partial class PrepWindow
{
    private static readonly bool HighContrast = SystemInformation.HighContrast;
    private static readonly Color Background = HighContrast ? SystemColors.Window : Color.FromArgb(16, 21, 27);
    private static readonly Color Surface = HighContrast ? SystemColors.Window : Color.FromArgb(26, 34, 43);
    private static readonly Color Field = HighContrast ? SystemColors.Window : Color.FromArgb(18, 25, 33);
    private static readonly Color Ink = HighContrast ? SystemColors.WindowText : Color.FromArgb(241, 246, 249);
    private static readonly Color Muted = HighContrast ? SystemColors.WindowText : Color.FromArgb(174, 191, 204);
    private static readonly Color Line = HighContrast ? SystemColors.WindowText : Color.FromArgb(58, 75, 91);
    private static readonly Color Accent = HighContrast ? SystemColors.Highlight : Color.FromArgb(115, 232, 199);
    private static readonly Color AccentText = HighContrast ? SystemColors.HighlightText : Color.FromArgb(12, 40, 35);
    private static readonly Color Active = HighContrast ? SystemColors.WindowText : Color.FromArgb(138, 237, 200);

    private readonly Panel pageHost = new() { Dock = DockStyle.Fill };
    private readonly Panel attachment = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ColumnStyle attachmentColumn = new(SizeType.Absolute, 0);
    private readonly List<Panel> pages = [];
    private readonly List<Button> pageButtons = [];

    private readonly Button appearance = Button("Dark");
    private readonly Button sharing = Button("Show in share");
    private readonly TrackBar opacitySlider = new() { Minimum = 35, Maximum = 95, TickFrequency = 10, Width = 315 };

    private void BuildLayout()
    {
        var root = Grid(1, FixedRow(62), FixedRow(52), FillRow(), FixedRow(38));
        root.Padding = new Padding(22, 12, 22, 10);
        var header = Grid(2, FillRow());
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "Relay Prep", AutoSize = true, ForeColor = Ink,
            Font = new Font("Segoe UI", 23, FontStyle.Bold), Margin = new Padding(0, 1, 10, 5)
        }, 0, 0);
        var status = Flow(captureStatus, shortcutStatus);
        status.Margin = new Padding(0, 9, 0, 0);
        captureStatus.Padding = shortcutStatus.Padding = new Padding(10, 5, 10, 5);
        captureStatus.BackColor = shortcutStatus.BackColor = Surface;
        header.Controls.Add(status, 1, 0);
        root.Controls.Add(header, 0, 0);

        var navigation = Grid(2, FillRow());
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var pageActions = Flow();
        navigation.Controls.Add(pageActions, 0, 0);
        appearance.AccessibleName = "Switch between Dark and Transparent appearance";
        appearance.Click += (_, _) => ChangeAppearance();
        sharing.Click += (_, _) => SetCaptureExcluded(!excludeCapture);
        navigation.Controls.Add(Flow(sharing, appearance), 1, 0);
        root.Controls.Add(navigation, 0, 1);
        root.Controls.Add(pageHost, 0, 2);
        message.Dock = DockStyle.Fill;
        message.Margin = new Padding(0, 10, 0, 0);
        message.AutoEllipsis = true;
        root.Controls.Add(message, 0, 3);

        AddPage("Session", SessionPage());
        AddPage("Resume", ContextPage("Resume", resume));
        AddPage("Job", ContextPage("Job description", job));
        AddPage("Notes", ContextPage("Notes", notes));
        AddPage("Settings", SettingsPage());
        Controls.Add(root);
        ShowPage(0);

        micStatus.TextChanged += (_, _) => micStatus.ForeColor = micStatus.Text == "Input detected" ? Active : Muted;

        void AddPage(string name, Panel page)
        {
            int index = pages.Count;
            var button = Button(name);
            button.Click += (_, _) => ShowPage(index);
            pageButtons.Add(button);
            pageActions.Controls.Add(button);
            pages.Add(page);
            pageHost.Controls.Add(page);
        }
    }

    private Panel SessionPage()
    {
        var session = new Panel { Dock = DockStyle.Fill };
        var workspace = Grid(2, FillRow());
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));

        var left = Card();
        left.Margin = new Padding(0, 0, 12, 0);
        var listening = Grid(1, FixedRow(40), FixedRow(31), FixedRow(38), FixedRow(42),
            FixedRow(29), FixedRow(19), FillRow(), FixedRow(30));
        listening.Controls.Add(Heading("Transcript"), 0, 0);
        listening.Controls.Add(Label("Microphone"), 0, 1);
        var sources = Grid(2, FillRow());
        sources.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sources.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleSelector(devices, "Microphone");
        devices.Margin = new Padding(0, 3, 8, 0);
        sources.Controls.Add(devices, 0, 0);
        sources.Controls.Add(Flow(refreshMic), 1, 0);
        listening.Controls.Add(sources, 0, 2);
        listening.Controls.Add(Flow(start, stop, testMic), 0, 3);
        var meterHeader = Grid(2, FillRow());
        meterHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        meterHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        meterHeader.Controls.Add(Label("Input level"), 0, 0);
        meterHeader.Controls.Add(micStatus, 1, 0);
        listening.Controls.Add(meterHeader, 0, 4);
        inputLevel.Margin = new Padding(0, 1, 0, 9);
        listening.Controls.Add(inputLevel, 0, 5);
        listening.Controls.Add(Editor(transcript, "Start the mic to transcribe speech. Use Test mic to check your input first."), 0, 6);
        transcriptionStatus.Margin = new Padding(0, 6, 0, 0);
        listening.Controls.Add(transcriptionStatus, 0, 7);
        left.Controls.Add(listening);
        workspace.Controls.Add(left, 0, 0);

        var right = Card();
        var responding = Grid(1, FixedRow(40), FillRow(), FixedRow(29), FixedRow(58), FixedRow(44), FixedRow(45));
        responding.Controls.Add(AnswerHeading(), 0, 0);
        chat.Font = new Font("Segoe UI", 12);
        responding.Controls.Add(AnswerBody(), 0, 1);
        responding.Controls.Add(Label("Question (optional)"), 0, 2);
        question.ScrollBars = ScrollBars.None;
        var composer = Grid(2, FillRow());
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        composer.ColumnStyles.Add(attachmentColumn);
        composer.Controls.Add(Editor(question), 0, 0);
        attachment.Margin = new Padding(8, 0, 0, 0);
        preview.BackColor = Field;
        attachment.Controls.Add(preview);
        composer.Controls.Add(attachment, 1, 0);
        responding.Controls.Add(composer, 0, 3);

        var captureTools = Grid(2, FillRow());
        captureTools.Margin = new Padding(0, 5, 0, 0);
        captureTools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        captureTools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        StyleSelector(displays, "Display to capture");
        displays.Margin = new Padding(0, 5, 8, 0);
        captureTools.Controls.Add(displays, 0, 0);
        capture.Text = "Capture screen";
        captureTools.Controls.Add(Flow(capture, remove), 1, 0);
        responding.Controls.Add(captureTools, 0, 4);

        star.ForeColor = Ink;
        star.Margin = new Padding(2, 8, 12, 0);
        var actions = Grid(2, FillRow());
        actions.Margin = new Padding(0, 5, 0, 0);
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.Controls.Add(Flow(star, cancel), 0, 0);
        actions.Controls.Add(Flow(send), 1, 0);
        responding.Controls.Add(actions, 0, 5);
        right.Controls.Add(responding);
        workspace.Controls.Add(right, 1, 0);
        session.Controls.Add(workspace);
        return session;
    }

    private void ShowPage(int index)
    {
        pageHost.SuspendLayout();
        for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            bool selected = pageIndex == index;
            pages[pageIndex].Visible = selected;
            Button button = pageButtons[pageIndex];
            button.BackColor = selected ? Accent : Surface;
            button.ForeColor = selected ? AccentText : Ink;
            button.AccessibleDescription = selected ? "Selected page" : null;
            button.FlatAppearance.MouseOverBackColor = selected ? Accent : Line;
            button.FlatAppearance.MouseDownBackColor = selected ? Accent : Line;
        }
        pageHost.ResumeLayout();
    }

    private static void StyleSelector(ComboBox control, string name)
    {
        control.AccessibleName = name;
        control.BackColor = Field;
        control.ForeColor = Ink;
        control.FlatStyle = FlatStyle.Flat;
        control.Margin = new Padding(0, 0, 0, 8);
    }

    private static Panel Card() => new WorkspaceCard
    {
        Dock = DockStyle.Fill, BackColor = Background, Padding = new Padding(15),
        Margin = Padding.Empty
    };

    private sealed class WorkspaceCard : Panel
    {
        internal WorkspaceCard() => DoubleBuffered = true;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            int corner = Math.Min(LogicalToDeviceUnits(20), Math.Min(Width - 1, Height - 1));
            if (corner < 2) return;
            using var path = new GraphicsPath();
            path.AddArc(0, 0, corner, corner, 180, 90);
            path.AddArc(Width - corner - 1, 0, corner, corner, 270, 90);
            path.AddArc(Width - corner - 1, Height - corner - 1, corner, corner, 0, 90);
            path.AddArc(0, Height - corner - 1, corner, corner, 90, 90);
            path.CloseFigure();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Surface);
            using var border = new Pen(Line);
            e.Graphics.FillPath(brush, path);
            e.Graphics.DrawPath(border, path);
        }
    }

    private sealed class SignalMeter : Control
    {
        private int level;

        internal SignalMeter()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            AccessibleRole = AccessibleRole.ProgressBar;
            TabStop = false;
        }

        internal void SetLevel(int value)
        {
            if (level == value) return;
            level = value;
            AccessibleDescription = $"Input level {level} percent";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var track = new SolidBrush(Line);
            using var signal = new SolidBrush(Accent);
            e.Graphics.FillRectangle(track, ClientRectangle);
            e.Graphics.FillRectangle(signal, 0, 0, Width * level / 100, Height);
        }
    }

    private static Panel Editor(TextBoxBase editor, string? emptyText = null)
    {
        var border = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Line, Margin = Padding.Empty };
        var inset = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10), BackColor = Field };
        editor.Enter += (_, _) => border.BackColor = Accent;
        editor.Leave += (_, _) => border.BackColor = Line;
        inset.Controls.Add(editor);
        if (emptyText is not null)
        {
            var hint = Label(emptyText);
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.BackColor = Field;
            inset.Controls.Add(hint);
            editor.Visible = editor.TextLength != 0;
            editor.TextChanged += (_, _) =>
            {
                hint.Visible = editor.TextLength == 0;
                editor.Visible = editor.TextLength != 0;
            };
        }
        border.Controls.Add(inset);
        return border;
    }

    private static RowStyle AutoRow() => new(SizeType.AutoSize);
    private static RowStyle FillRow() => new(SizeType.Percent, 100);
    private static RowStyle FixedRow(int height) => new(SizeType.Absolute, height);

    private static TableLayoutPanel Grid(int columns, params RowStyle[] rows)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows.Length,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize, Margin = Padding.Empty
        };
        if (columns == 1) panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (RowStyle row in rows) panel.RowStyles.Add(row);
        return panel;
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = Padding.Empty
        };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private static TextBox Box(string placeholder) => new()
    {
        Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
        PlaceholderText = placeholder, AccessibleName = placeholder,
        BackColor = Field, ForeColor = Ink, BorderStyle = BorderStyle.None, MaxLength = 24_000
    };

    private static RichTextBox Reader(string name) => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false, AccessibleName = name,
        ScrollBars = RichTextBoxScrollBars.Vertical, BackColor = Field, ForeColor = Ink,
        BorderStyle = BorderStyle.None
    };

    private static Label Label(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 2, 8, 3)
    };

    private static Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 13, FontStyle.Bold),
        Margin = new Padding(0, 0, 0, 3)
    };

    private static Button Button(string text, bool accent = false)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat, BackColor = accent ? Accent : Surface,
            ForeColor = accent ? AccentText : Ink, Padding = new Padding(9, 3, 9, 3),
            Margin = new Padding(0, 0, 6, 0), MinimumSize = new Size(0, 34)
        };
        button.FlatAppearance.BorderColor = accent ? Accent : Line;
        button.FlatAppearance.MouseOverBackColor = accent ? Accent : Line;
        button.FlatAppearance.MouseDownBackColor = accent ? Accent : Line;
        return button;
    }
}
