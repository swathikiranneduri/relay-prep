namespace RelayPrep;

internal sealed partial class PrepWindow
{
    private readonly AnswerPages answerPages = new();
    private readonly Button previousAnswer = Button("‹");
    private readonly Button nextAnswer = Button("›");
    private readonly Label answerNumber = Label("0 / 0");
    private readonly Button diagramButton = Button("Diagram");
    private readonly Panel diagramPane = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Field, Visible = false };
    private readonly PictureBox diagramImage = new() { SizeMode = PictureBoxSizeMode.AutoSize };
    private Panel? answerTextPane;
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
        diagramButton.Click += (_, _) => ShowDiagram(!diagramPane.Visible);
        diagramButton.Visible = false;
        answerNumber.Margin = new Padding(1, 8, 8, 0);
        row.Controls.Add(Flow(diagramButton, previousAnswer, answerNumber, nextAnswer), 1, 0);
        UpdateAnswerNavigation();
        return row;
    }

    private Control AnswerBody()
    {
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        answerTextPane = Editor(chat, "Generate an answer from your transcript, a typed question, or a screenshot.");
        body.Controls.Add(answerTextPane);
        diagramPane.Controls.Add(diagramImage);
        body.Controls.Add(diagramPane);
        return body;
    }

    private void MoveAnswer(int amount)
    {
        answerPages.Move(amount);
        RenderAnswer();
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
                    AppendStyled("Flowchart available in Diagram above." + Environment.NewLine + Environment.NewLine,
                        chat.Font, Muted, Field);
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
        if (currentDiagram is not null && page.Finished) ShowDiagram(true);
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
        diagramImage.Image?.Dispose();
        diagramImage.Image = null;
        diagramPane.Visible = show && currentDiagram is not null;
        answerTextPane.Visible = !diagramPane.Visible;
        diagramButton.Text = diagramPane.Visible ? "Text" : "Diagram";
        if (diagramPane.Visible)
        {
            diagramPane.AccessibleName = currentDiagram!.Describe();
            diagramImage.Image = currentDiagram!.Draw(Field, Surface, Ink, Accent, LogicalToDeviceUnits(100) / 100f);
        }
    }
}
