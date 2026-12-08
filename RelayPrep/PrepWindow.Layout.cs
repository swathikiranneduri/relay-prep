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
    private readonly Panel attachment = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ColumnStyle attachmentColumn = new(SizeType.Absolute, 0);
    private readonly List<Panel> pages = [];
    private readonly List<Button> pageButtons = [];

    private void BuildLayout()
    {
        var root = Grid(1, FixedRow(42), FixedRow(48), FillRow(), FixedRow(35));
        root.Padding = new Padding(16, 9, 16, 10);
        var header = Grid(2, FillRow());
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "Session", AutoSize = true, ForeColor = Ink,
            Font = new Font("Segoe UI", 17, FontStyle.Bold), Margin = new Padding(0, 0, 6, 2)
        }, 0, 0);
        var protection = Flow(captureStatus, shortcutStatus);
        protection.Margin = new Padding(0, 1, 0, 0);
        captureStatus.Padding = shortcutStatus.Padding = new Padding(7, 3, 7, 3);
        captureStatus.BackColor = shortcutStatus.BackColor = Surface;
        header.Controls.Add(protection, 1, 0);
        root.Controls.Add(header, 0, 0);

        var navigation = Grid(1, FillRow());


        var pageActions = Flow();
        pageActions.Margin = new Padding(0, 0, 0, 8);
        navigation.Controls.Add(pageActions, 0, 0);
        pin.ForeColor = Muted;
        pin.Margin = new Padding(0, 8, 0, 0);

        root.Controls.Add(navigation, 0, 1);
        root.Controls.Add(pageHost, 0, 2);
        message.Dock = DockStyle.Fill;
        message.Margin = new Padding(0, 12, 0, 0);
        message.MinimumSize = new Size(0, 22);
        root.Controls.Add(message, 0, 3);

        AddPage("Session", SessionPage());
        AddPage("Résumé", ContextPage("Résumé", resume));
        AddPage("Job", ContextPage("Job description", job));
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
        var session = Card();
        var workspace = Grid(1, FixedRow(33), FixedRow(43), FixedRow(69), FixedRow(35), FillRow(),
            FixedRow(30), FixedRow(52), FixedRow(45), FixedRow(44));

        var transcriptHeader = Grid(2, FillRow());
        transcriptHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        transcriptHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        transcriptHeader.Controls.Add(Heading("Transcript"), 0, 0);
        transcriptHeader.Controls.Add(micStatus, 1, 0);
        workspace.Controls.Add(transcriptHeader, 0, 0);

        var audio = Grid(2, FillRow());
        audio.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        audio.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleSelector(devices, "Microphone");
        devices.Margin = new Padding(0, 6, 10, 0);
        audio.Controls.Add(devices, 0, 0);
        audio.Controls.Add(Flow(start, stop), 1, 0);
        workspace.Controls.Add(audio, 0, 1);
        workspace.Controls.Add(Editor(transcript, "Start the mic to see the transcript here."), 0, 2);

        var answerTitle = Heading("Answer");
        answerTitle.Margin = new Padding(0, 4, 0, 0);
        workspace.Controls.Add(answerTitle, 0, 3);
        chat.Font = new Font("Segoe UI", 12);
        workspace.Controls.Add(Editor(chat, "Generate an answer from the transcript, a question, or a screenshot."), 0, 4);
        workspace.Controls.Add(Label("Question (optional)"), 0, 5);
        question.PlaceholderText = "Type a question or use the latest transcript";
        var composer = Grid(2, FillRow());
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        composer.ColumnStyles.Add(attachmentColumn);
        composer.Controls.Add(Editor(question), 0, 0);
        attachment.Margin = new Padding(8, 0, 0, 0);
        preview.BackColor = Field;
        attachment.Controls.Add(preview);
        composer.Controls.Add(attachment, 1, 0);
        workspace.Controls.Add(composer, 0, 6);

        var captureTools = Grid(2, FillRow());
        captureTools.Margin = new Padding(0, 5, 0, 0);
        captureTools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        captureTools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        StyleSelector(displays, "Display to capture");
        displays.Margin = new Padding(0, 5, 8, 0);
        captureTools.Controls.Add(displays, 0, 0);
        capture.Text = "Capture screen";
        captureTools.Controls.Add(Flow(capture, remove), 1, 0);
        workspace.Controls.Add(captureTools, 0, 7);

        star.ForeColor = Ink;
        star.Margin = new Padding(4, 8, 12, 0);
        var answerActions = Grid(2, FillRow());
        answerActions.Margin = new Padding(0, 4, 0, 0);
        answerActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        answerActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        answerActions.Controls.Add(Flow(star, cancel), 0, 0);
        answerActions.Controls.Add(Flow(send), 1, 0);
        workspace.Controls.Add(answerActions, 0, 8);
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
        Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(12),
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
