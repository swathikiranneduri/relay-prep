namespace RelayPrep;

internal sealed partial class PrepWindow
{
    private static readonly bool HighContrast = SystemInformation.HighContrast;
    private static readonly Color Background = HighContrast ? SystemColors.Window : Color.FromArgb(17, 20, 31);
    private static readonly Color Surface = HighContrast ? SystemColors.Window : Color.FromArgb(27, 32, 48);
    private static readonly Color Field = HighContrast ? SystemColors.Window : Color.FromArgb(21, 25, 39);
    private static readonly Color Ink = HighContrast ? SystemColors.WindowText : Color.FromArgb(244, 246, 255);
    private static readonly Color Muted = HighContrast ? SystemColors.WindowText : Color.FromArgb(178, 190, 213);
    private static readonly Color Line = HighContrast ? SystemColors.WindowText : Color.FromArgb(68, 77, 104);
    private static readonly Color Accent = HighContrast ? SystemColors.Highlight : Color.FromArgb(191, 182, 255);
    private static readonly Color AccentText = HighContrast ? SystemColors.HighlightText : Color.FromArgb(27, 18, 58);
    private static readonly Color Active = HighContrast ? SystemColors.WindowText : Color.FromArgb(138, 237, 200);

    private readonly Panel pageHost = new() { Dock = DockStyle.Fill };
    private readonly Panel attachment = new() { Dock = DockStyle.Fill, Height = 104, Visible = false };
    private readonly RowStyle attachmentRow = new(SizeType.Absolute, 0);
    private readonly List<Panel> pages = [];
    private readonly List<Button> pageButtons = [];

    private void BuildLayout()
    {
        var root = Grid(1, FixedRow(62), FixedRow(53), FillRow(), FixedRow(38));
        root.Padding = new Padding(24, 12, 24, 14);
        var header = Grid(2, FillRow());
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "Relay Prep", AutoSize = true, ForeColor = Ink,
            Font = new Font("Segoe UI", 23, FontStyle.Bold), Margin = new Padding(0, 2, 14, 8)
        }, 0, 0);
        var protection = Flow(captureStatus, shortcutStatus);
        protection.Margin = new Padding(0, 5, 0, 8);
        captureStatus.Padding = shortcutStatus.Padding = new Padding(10, 6, 10, 6);
        captureStatus.BackColor = shortcutStatus.BackColor = Surface;
        header.Controls.Add(protection, 1, 0);
        root.Controls.Add(header, 0, 0);

        var navigation = Grid(2, FillRow());
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var pageActions = Flow();
        pageActions.Margin = new Padding(0, 0, 0, 8);
        navigation.Controls.Add(pageActions, 0, 0);
        pin.ForeColor = Muted;
        pin.Margin = new Padding(0, 8, 0, 10);
        navigation.Controls.Add(pin, 1, 0);
        root.Controls.Add(navigation, 0, 1);
        root.Controls.Add(pageHost, 0, 2);
        message.Dock = DockStyle.Fill;
        message.Margin = new Padding(0, 12, 0, 0);
        message.MinimumSize = new Size(0, 22);
        root.Controls.Add(message, 0, 3);

        AddPage("Session", SessionPage());
        AddPage("Résumé", ContextPage("Résumé", resume));
        AddPage("Job description", ContextPage("Job description", job));
        AddPage("Notes", ContextPage("Notes", notes));
        AddPage("Settings", SettingsPage());
        Controls.Add(root);
        ShowPage(0);

        micStatus.TextChanged += (_, _) => micStatus.ForeColor = micStatus.Text == "Recording" ? Active : Muted;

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
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 272));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var listen = Card();
        listen.Margin = new Padding(0, 0, 14, 0);
        var listening = Grid(1, FixedRow(44), FixedRow(30), FixedRow(39), FixedRow(48), FixedRow(36), FillRow());
        listening.Controls.Add(Heading("Listen"), 0, 0);
        listening.Controls.Add(Label("Microphone"), 0, 1);
        StyleSelector(devices, "Microphone");
        listening.Controls.Add(devices, 0, 2);
        listening.Controls.Add(Flow(start, stop), 0, 3);
        var transcriptHeader = Grid(2, FillRow());
        transcriptHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        transcriptHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        transcriptHeader.Controls.Add(Label("Transcript"), 0, 0);
        transcriptHeader.Controls.Add(micStatus, 1, 0);
        listening.Controls.Add(transcriptHeader, 0, 4);
        listening.Controls.Add(Editor(transcript, "Start the mic to see the transcript here."), 0, 5);
        listen.Controls.Add(listening);
        workspace.Controls.Add(listen, 0, 0);

        var answerCard = Card();
        var responding = Grid(1, FixedRow(44), FillRow(), FixedRow(30), FixedRow(62),
            FixedRow(51), attachmentRow, FixedRow(51));
        responding.Controls.Add(Heading("Answer"), 0, 0);
        chat.Font = new Font("Segoe UI", 12);
        responding.Controls.Add(Editor(chat, "Generate an answer from the transcript, a question, or a screenshot."), 0, 1);
        responding.Controls.Add(Label("Question (optional)"), 0, 2);
        question.PlaceholderText = "Type a question or use the latest transcript";
        responding.Controls.Add(Editor(question), 0, 3);

        var screenshotActions = Grid(2, FillRow());
        screenshotActions.Margin = new Padding(0, 6, 0, 1);
        screenshotActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        screenshotActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        StyleSelector(displays, "Display to capture");
        displays.Margin = new Padding(0, 5, 8, 3);
        screenshotActions.Controls.Add(displays, 0, 0);
        capture.Text = "Capture screen";
        screenshotActions.Controls.Add(Flow(capture, remove), 1, 0);
        responding.Controls.Add(screenshotActions, 0, 4);
        attachment.Margin = new Padding(0, 4, 0, 6);
        preview.BackColor = Field;
        attachment.Controls.Add(preview);
        responding.Controls.Add(attachment, 0, 5);

        star.ForeColor = Ink;
        star.Margin = new Padding(4, 8, 12, 0);
        var answerActions = Grid(2, FillRow());
        answerActions.Margin = new Padding(0, 6, 0, 0);
        answerActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        answerActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        answerActions.Controls.Add(Flow(star, cancel), 0, 0);
        answerActions.Controls.Add(Flow(send), 1, 0);
        responding.Controls.Add(answerActions, 0, 6);
        answerCard.Controls.Add(responding);
        workspace.Controls.Add(answerCard, 1, 0);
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

    private static Panel Card() => new()
    {
        Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(16),
        Margin = Padding.Empty
    };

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
            hint.Dock = DockStyle.Top;
            hint.Height = 64;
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
        Text = text, AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 17, FontStyle.Bold),
        Margin = new Padding(0, 0, 0, 7)
    };

    private static Button Button(string text, bool accent = false)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat, BackColor = accent ? Accent : Surface,
            ForeColor = accent ? AccentText : Ink, Padding = new Padding(11, 5, 11, 5),
            Margin = new Padding(0, 0, 6, 0), MinimumSize = new Size(0, 34)
        };
        button.FlatAppearance.BorderColor = accent ? Accent : Line;
        button.FlatAppearance.MouseOverBackColor = accent ? Accent : Line;
        button.FlatAppearance.MouseDownBackColor = accent ? Accent : Line;
        return button;
    }
}
