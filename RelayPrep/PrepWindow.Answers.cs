namespace RelayPrep;

internal sealed partial class PrepWindow
{
    private readonly AnswerPages answerPages = new();
    private readonly Button previousAnswer = Button("‹");
    private readonly Button nextAnswer = Button("›");
    private readonly Label answerNumber = Label("0 / 0");
    private readonly Button diagramButton = Button("Diagram");
    private readonly Panel diagramPane = new() { Dock = DockStyle.Fill, BackColor = Field, Visible = false };
    private readonly Panel diagramViewport = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly PictureBox diagramImage = new() { SizeMode = PictureBoxSizeMode.StretchImage };
    private readonly PictureBox diagramPreview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand };
    private readonly Button expandDiagram = Button("Expand diagram");
    private readonly RowStyle previewRow = new(SizeType.Absolute, 0);
    private TableLayoutPanel? answerTextPane;
    private bool diagramExpanded;
    private int zoom = 100;
    private AnswerFlowchart? currentDiagram;

    private Control AnswerHeading()
    {
        var row = Grid(2, FillRow());
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(Heading("Answers"), 0, 0);
        previousAnswer.AccessibleName = "Previous answer";
        nextAnswer.AccessibleName = "Next answer";
        previousAnswer.Click += (_, _) => MoveAnswer(-1);
        nextAnswer.Click += (_, _) => MoveAnswer(1);
        diagramButton.Click += (_, _) => ShowDiagram(!diagramExpanded);
        diagramButton.Visible = false;
        answerNumber.Margin = new Padding(1, 8, 8, 0);
        row.Controls.Add(Flow(diagramButton, previousAnswer, answerNumber, nextAnswer), 1, 0);
        UpdateAnswerNavigation();
        return row;
    }

    private Control AnswerBody()
    {
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        answerTextPane = Grid(1, FillRow(), previewRow);
        answerTextPane.Controls.Add(Editor(chat, "Your answers appear here."), 0, 0);
        var thumbnail = Grid(2, FillRow());
        thumbnail.Margin = new Padding(0, 8, 0, 0);
        thumbnail.BackColor = Field;
        thumbnail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        thumbnail.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        thumbnail.Controls.Add(diagramPreview, 0, 0);
        thumbnail.Controls.Add(Flow(expandDiagram), 1, 0);
        diagramPreview.AccessibleName = "Diagram preview";
        diagramPreview.Visible = expandDiagram.Visible = false;
        diagramPreview.Click += (_, _) => ShowDiagram(true);
        expandDiagram.Click += (_, _) => ShowDiagram(true);
        answerTextPane.Controls.Add(thumbnail, 0, 1);
        body.Controls.Add(answerTextPane);

        var viewer = Grid(1, FixedRow(40), FillRow());
        var zoomOut = Button("−");
        var zoomIn = Button("+");
        var fit = Button("Fit");
        var back = Button("Back to answer");
        zoomOut.AccessibleName = "Zoom out";
        zoomIn.AccessibleName = "Zoom in";
        fit.AccessibleName = "Fit diagram to pane";
        zoomOut.Click += (_, _) => SetZoom(zoom - 25);
        zoomIn.Click += (_, _) => SetZoom(zoom + 25);
        fit.Click += (_, _) => SetZoom(100);
        back.Click += (_, _) => ShowDiagram(false);
        viewer.Controls.Add(Flow(back, zoomOut, zoomIn, fit), 0, 0);
        diagramViewport.Controls.Add(diagramImage);
        diagramViewport.SizeChanged += (_, _) => LayoutDiagram();
        viewer.Controls.Add(diagramViewport, 0, 1);
        diagramPane.Controls.Add(viewer);
        body.Controls.Add(diagramPane);
        return body;
    }

    private void MoveAnswer(int amount)
    {
        answerPages.Move(amount);
        RenderAnswer();
    }

    internal AnswerPages.Page BeginAnswer(string title)
    {
        var page = answerPages.Add(title);
        RenderAnswer();
        return page;
    }

    internal void FinishAnswer(AnswerPages.Page page)
    {
        page.Finished = true;
        if (!IsDisposed && answerPages.Current == page) RenderAnswer();
    }

    private void UpdateAnswerNavigation()
    {
        answerNumber.Text = $"{answerPages.Index + 1} / {answerPages.Count}";
        previousAnswer.Enabled = answerPages.Index > 0;
        nextAnswer.Enabled = answerPages.Index + 1 < answerPages.Count;
    }

    private void AppendAnswer(AnswerPages.Page page, string delta)
    {
        page.Text.Append(delta);
        if (!IsDisposed && answerPages.Current == page) chat.AppendText(delta);
    }

    private void RenderAnswer()
    {
        UpdateAnswerNavigation();
        ShowDiagram(false);
        currentDiagram = null;
        diagramImage.Image = null;
        diagramPreview.Image?.Dispose();
        diagramPreview.Image = null;
        diagramPreview.Visible = expandDiagram.Visible = false;
        previewRow.Height = 0;
        chat.Clear();
        var page = answerPages.Current;
        if (page is null)
        {
            diagramButton.Visible = false;
            return;
        }

        using var caption = new Font(chat.Font, FontStyle.Bold);
        using var code = new Font("Consolas", 11);
        AppendStyled(page.Title + Environment.NewLine + Environment.NewLine, caption, Accent, Field);
        if (page.Finished)
        {
            foreach (AnswerBlock block in AnswerBlock.Parse(page.Text.ToString()))
            {
                if (block.Language is null)
                {
                    AppendStyled(block.Text + Environment.NewLine + Environment.NewLine, chat.Font, Ink, Field);
                    continue;
                }
                if (block.Language.Equals("mermaid", StringComparison.OrdinalIgnoreCase) &&
                    currentDiagram is null && AnswerFlowchart.TryParse(block.Text, out currentDiagram))
                {
                    continue;
                }
                string name = block.Language.Length > 0 ? block.Language : "Code";
                AppendStyled(name + Environment.NewLine, caption, Accent, Surface);
                AppendStyled(block.Text + Environment.NewLine, code, Ink, Surface);
                AppendStyled(Environment.NewLine, chat.Font, Ink, Field);
            }
        }
        else
        {
            AppendStyled(page.Text.ToString(), chat.Font, Ink, Field);
        }
        chat.SelectionFont = chat.Font;
        chat.SelectionColor = Ink;
        chat.SelectionBackColor = Field;
        if (page.Finished)
        {
            chat.SelectionStart = 0;
            chat.ScrollToCaret();
        }
        diagramButton.Visible = currentDiagram is not null;
        if (currentDiagram is not null && page.Finished)
        {
            diagramPreview.Image = currentDiagram.Draw(Field, Surface, Ink, Accent, LogicalToDeviceUnits(100) / 100f);
            diagramPreview.AccessibleDescription = currentDiagram.Describe();
            diagramPreview.Visible = expandDiagram.Visible = true;
            previewRow.Height = LogicalToDeviceUnits(100);
            answerTextPane?.PerformLayout();
        }
    }

    private void AppendStyled(string text, Font font, Color color, Color background)
    {
        chat.SelectionStart = chat.TextLength;
        chat.SelectionLength = 0;
        chat.SelectionFont = font;
        chat.SelectionColor = color;
        chat.SelectionBackColor = background;
        chat.SelectedText = text;
    }

    private void ShowDiagram(bool show)
    {
        if (answerTextPane is null) return;
        diagramExpanded = show && diagramPreview.Image is not null;
        diagramPane.Visible = diagramExpanded;
        answerTextPane.Visible = !diagramExpanded;
        diagramButton.Text = diagramExpanded ? "Answer" : "Diagram";
        if (diagramExpanded)
        {
            diagramPane.AccessibleName = currentDiagram!.Describe();
            diagramImage.Image = diagramPreview.Image;
            SetZoom(100);
        }
    }

    private void SetZoom(int percent)
    {
        zoom = Math.Clamp(percent, 100, 400);
        diagramViewport.AutoScrollPosition = Point.Empty;
        LayoutDiagram();
    }

    private void LayoutDiagram()
    {
        if (!diagramExpanded || diagramImage.Image is not Image image) return;
        int width = Math.Max(1, diagramViewport.ClientSize.Width - LogicalToDeviceUnits(22));
        int height = Math.Max(1, diagramViewport.ClientSize.Height - LogicalToDeviceUnits(22));
        float fit = Math.Min(width / (float)image.Width, height / (float)image.Height);
        float scale = fit * zoom / 100;
        var size = new Size(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        Point scroll = diagramViewport.AutoScrollPosition;
        diagramImage.Bounds = new Rectangle(
            scroll.X + Math.Max(0, (width - size.Width) / 2),
            scroll.Y + Math.Max(0, (height - size.Height) / 2), size.Width, size.Height);
    }
}
