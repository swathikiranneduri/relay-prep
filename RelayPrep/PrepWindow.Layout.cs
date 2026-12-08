using System.Drawing.Drawing2D;

namespace RelayPrep;

internal sealed partial class PrepWindow
{
    private static readonly bool HighContrast = SystemInformation.HighContrast;
    private static readonly Color Background = HighContrast ? SystemColors.Window : Color.FromArgb(18, 22, 33);
    private static readonly Color Surface = HighContrast ? SystemColors.Window : Color.FromArgb(29, 36, 51);
    private static readonly Color Field = HighContrast ? SystemColors.Window : Color.FromArgb(20, 26, 40);
    private static readonly Color Ink = HighContrast ? SystemColors.WindowText : Color.FromArgb(241, 246, 249);
    private static readonly Color Muted = HighContrast ? SystemColors.WindowText : Color.FromArgb(174, 191, 204);
    private static readonly Color Line = HighContrast ? SystemColors.WindowText : Color.FromArgb(58, 75, 91);
    private static readonly Color Accent = HighContrast ? SystemColors.Highlight : Color.FromArgb(115, 232, 199);
    private static readonly Color AccentText = HighContrast ? SystemColors.HighlightText : Color.FromArgb(12, 40, 35);
    private static readonly Color Active = HighContrast ? SystemColors.WindowText : Color.FromArgb(138, 237, 200);
    private static readonly Color GenerateColor = HighContrast ? Accent : Color.FromArgb(252, 222, 151);
    private static readonly Color SelectedColor = HighContrast ? Accent : Color.FromArgb(204, 180, 251);

    private readonly Panel pageHost = new() { Dock = DockStyle.Fill };
    private readonly RowStyle drawerRow = new(SizeType.Absolute, 0);
    private readonly RowStyle sessionRow = FillRow();
    private readonly Panel attachment = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ColumnStyle attachmentColumn = new(SizeType.Absolute, 0);
    private readonly List<Panel> pages = [];
    private readonly List<Button> pageButtons = [];

    private readonly Button appearance = Button("Dark");
    private readonly Button sharing = Button("Show in share");
    private readonly Button transcriptToggle = Button("Hide transcript");
    private int selectedPage;
    private readonly TrackBar opacitySlider = new() { Minimum = 35, Maximum = 95, TickFrequency = 10, Width = 315 };

    private void BuildLayout()
    {
        var root = Grid(1, FixedRow(48), sessionRow, drawerRow, FixedRow(46), FixedRow(28));
        root.Padding = new Padding(16, 10, 16, 8);
        var header = Grid(2, FillRow());
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "Relay Prep", AutoSize = true, ForeColor = Ink,
            Font = new Font("Segoe UI", 20, FontStyle.Bold), Margin = new Padding(0, 1, 10, 5)
        }, 0, 0);
        var status = Flow(captureStatus, sharing);
        status.Margin = new Padding(0, 3, 0, 0);
        captureStatus.Padding = shortcutStatus.Padding = new Padding(10, 5, 10, 5);
        captureStatus.BackColor = shortcutStatus.BackColor = Surface;
        header.Controls.Add(status, 1, 0);
        root.Controls.Add(header, 0, 0);

        var navigation = Grid(2, FillRow());
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        navigation.Margin = new Padding(0, 7, 0, 0);
        var pageActions = Flow();
        navigation.Controls.Add(pageActions, 0, 0);
        appearance.AccessibleName = "Switch between Dark and Transparent appearance";
        appearance.Click += (_, _) => ChangeAppearance();
        sharing.Click += (_, _) => SetCaptureExcluded(!excludeCapture);
        navigation.Controls.Add(Flow(shortcutStatus), 1, 0);
        root.Controls.Add(SessionPage(), 0, 1);
        root.Controls.Add(pageHost, 0, 2);
        root.Controls.Add(navigation, 0, 3);
        message.Dock = DockStyle.Fill;
        message.Margin = new Padding(0, 4, 0, 0);
        message.AutoEllipsis = true;
        root.Controls.Add(message, 0, 4);
        root.SizeChanged += (_, _) => SizeDrawer();

        AddPage("Session", new Panel());
        AddPage("Docs", DocsPage());
        AddPage("Notes", NotesPage());
        AddPage("Settings", SettingsPage());
        transcriptToggle.Padding = new Padding(5, 3, 5, 3);
        pageActions.Controls.Add(transcriptToggle);
        Controls.Add(root);
        ShowPage(0);

        micStatus.TextChanged += (_, _) => micStatus.ForeColor = micStatus.Text == "Input detected" ? Active : Muted;

        void AddPage(string name, Panel page)
        {
            int index = pages.Count;
            var button = Button(name);
            button.Padding = new Padding(5, 3, 5, 3);
            button.Click += (_, _) => ShowPage(selectedPage == index ? 0 : index);
            pageButtons.Add(button);
            pageActions.Controls.Add(button);
            pages.Add(page);
            pageHost.Controls.Add(page);
        }
    }

    private Panel SessionPage()
    {
        var session = new Panel { Dock = DockStyle.Fill };
        var workspace = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };

        var left = Card(Color.FromArgb(103, 153, 225));
        var transcriptPane = new Panel { Dock = DockStyle.Left };
        transcriptPane.Controls.Add(left);
        var listening = Grid(1, FixedRow(34), FixedRow(43), FixedRow(30), FixedRow(9), FillRow(), FixedRow(31));
        listening.Controls.Add(Heading("Transcript"), 0, 0);
        listening.Controls.Add(Flow(start, stop), 0, 1);
        var meterHeader = Grid(2, FillRow());
        meterHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        meterHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        meterHeader.Controls.Add(Label("Input level"), 0, 0);
        meterHeader.Controls.Add(micStatus, 1, 0);
        listening.Controls.Add(meterHeader, 0, 2);
        inputLevel.Margin = new Padding(0, 1, 0, 5);
        listening.Controls.Add(inputLevel, 0, 3);
        listening.Controls.Add(Editor(transcript, "Start the mic to transcribe speech."), 0, 4);
        transcriptionStatus.Margin = new Padding(0, 6, 0, 0);
        listening.Controls.Add(transcriptionStatus, 0, 5);
        left.Controls.Add(listening);

        var right = Card(Color.FromArgb(180, 140, 220));
        var responding = Grid(1, FixedRow(42), FillRow(), FixedRow(53), FixedRow(46));
        responding.Controls.Add(AnswerHeading(), 0, 0);
        chat.Font = new Font("Segoe UI", 12);
        responding.Controls.Add(AnswerBody(), 0, 1);
        question.ScrollBars = ScrollBars.None;
        var composer = Grid(3, FillRow());
        composer.Margin = new Padding(0, 8, 0, 0);
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        composer.ColumnStyles.Add(attachmentColumn);
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        composer.Controls.Add(Editor(question), 0, 0);
        attachment.Margin = new Padding(8, 0, 0, 0);
        preview.BackColor = Field;
        attachment.Controls.Add(preview);
        composer.Controls.Add(attachment, 1, 0);
        send.Text = "Generate";
        send.AccessibleDescription = "Ctrl+Enter";
        send.BackColor = send.FlatAppearance.BorderColor = send.FlatAppearance.MouseOverBackColor =
            send.FlatAppearance.MouseDownBackColor = GenerateColor;
        send.Margin = new Padding(8, 0, 0, 0);
        send.Dock = DockStyle.Fill;
        composer.Controls.Add(send, 2, 0);
        responding.Controls.Add(composer, 0, 2);
        capture.Text = "Capture screen";
        remove.Text = "Remove";
        cancel.Text = "Cancel";
        star.ForeColor = Ink;
        star.Margin = new Padding(2, 8, 8, 0);
        var actions = Flow(capture, remove, star, cancel);
        actions.Margin = new Padding(0, 7, 0, 0);
        responding.Controls.Add(actions, 0, 3);
        right.Controls.Add(responding);
        workspace.Controls.Add(right);
        workspace.Controls.Add(transcriptPane);
        bool? showTranscript = null;
        void Reflow()
        {
            int width = workspace.ClientSize.Width;
            bool compact = width < LogicalToDeviceUnits(690);
            bool show = showTranscript ?? !compact;
            workspace.SuspendLayout();
            transcriptPane.Dock = compact ? DockStyle.Top : DockStyle.Left;
            if (compact)
            {
                transcriptPane.Height = LogicalToDeviceUnits(179);
                transcriptPane.Padding = new Padding(0, 0, 0, LogicalToDeviceUnits(8));
            }
            else
            {
                transcriptPane.Width = width / 3;
                transcriptPane.Padding = new Padding(0, 0, LogicalToDeviceUnits(12), 0);
            }
            transcriptPane.Visible = show;
            right.Padding = compact && show ? new Padding(LogicalToDeviceUnits(12)) : new Padding(LogicalToDeviceUnits(15));
            shortcutStatus.Visible = !compact;
            transcriptToggle.Text = show ? "Hide transcript" : "Show transcript";
            workspace.ResumeLayout(true);
        }
        workspace.SizeChanged += (_, _) => Reflow();
        transcriptToggle.Click += (_, _) =>
        {
            showTranscript = transcriptToggle.Text == "Show transcript";
            Reflow();
        };
        session.Controls.Add(workspace);
        return session;
    }

    private void ShowPage(int index)
    {
        selectedPage = index;
        SizeDrawer();
        pageHost.Visible = index != 0;
        pageHost.Parent?.PerformLayout();
        pageHost.SuspendLayout();
        for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            bool selected = pageIndex == index;
            pages[pageIndex].Visible = selected;
            Button button = pageButtons[pageIndex];
            button.BackColor = selected ? SelectedColor : Surface;
            button.ForeColor = selected ? AccentText : Ink;
            button.AccessibleDescription = selected ? "Selected page" : null;
            button.FlatAppearance.MouseOverBackColor = selected ? SelectedColor : Line;
            button.FlatAppearance.MouseDownBackColor = selected ? SelectedColor : Line;
        }
        pageHost.ResumeLayout();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (HighContrast || ClientSize.Width == 0 || ClientSize.Height == 0)
        {
            base.OnPaintBackground(e);
            return;
        }
        using var backdrop = new LinearGradientBrush(ClientRectangle, Color.FromArgb(40, 45, 58), Background, 70f);
        e.Graphics.FillRectangle(backdrop, e.ClipRectangle);
    }

    private void SizeDrawer()
    {
        bool compactDrawer = selectedPage != 0 && ClientSize.Height < LogicalToDeviceUnits(565);
        float height = selectedPage == 0 || compactDrawer ? 0 :
            Math.Min(LogicalToDeviceUnits(245), Math.Max(LogicalToDeviceUnits(152), ClientSize.Height / 2));
        sessionRow.SizeType = compactDrawer ? SizeType.Absolute : SizeType.Percent;
        sessionRow.Height = compactDrawer ? 0 : 100;
        if (pageHost.Parent is TableLayoutPanel root && root.GetControlFromPosition(0, 1) is Control session)
            session.Visible = !compactDrawer;
        drawerRow.SizeType = compactDrawer ? SizeType.Percent : SizeType.Absolute;
        if (compactDrawer) height = 100;
        if (drawerRow.Height != height) drawerRow.Height = height;
    }

    private static void StyleSelector(ComboBox control, string name)
    {
        control.AccessibleName = name;
        control.BackColor = Field;
        control.ForeColor = Ink;
        control.FlatStyle = FlatStyle.Flat;
        control.Margin = new Padding(0, 0, 0, 8);
    }

    private static Panel Card(Color? edge = null) => new WorkspaceCard(HighContrast ? Line : edge ?? Line)
    {
        Dock = DockStyle.Fill, BackColor = Background, Padding = new Padding(15),
        Margin = Padding.Empty
    };

    private sealed class WorkspaceCard : Panel
    {
        private readonly Color edge;

        internal WorkspaceCard(Color edge)
        {
            this.edge = edge;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            int corner = Math.Min(LogicalToDeviceUnits(34), Math.Min(Width - 1, Height - 1));
            if (corner < 2) return;
            using var path = new GraphicsPath();
            path.AddArc(0, 0, corner, corner, 180, 90);
            path.AddArc(Width - corner - 1, 0, corner, corner, 270, 90);
            path.AddArc(Width - corner - 1, Height - corner - 1, corner, corner, 0, 90);
            path.AddArc(0, Height - corner - 1, corner, corner, 90, 90);
            path.CloseFigure();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using Brush brush = HighContrast
                ? new SolidBrush(Surface)
                : new LinearGradientBrush(ClientRectangle, Color.FromArgb(45, 52, 68), Surface, 75f);
            using var border = new Pen(HighContrast ? edge : Color.FromArgb(135, edge));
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
        var button = new RoundedButton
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

    private sealed class RoundedButton : Button
    {
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (HighContrast || Width < 2 || Height < 2) return;
            int diameter = Math.Min(LogicalToDeviceUnits(15), Math.Min(Width, Height));
            using var path = new GraphicsPath();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            path.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            path.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            Region? previous = Region;
            Region = new Region(path);
            previous?.Dispose();
        }
    }
}
