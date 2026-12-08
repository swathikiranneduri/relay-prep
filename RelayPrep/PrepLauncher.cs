using System.Drawing.Drawing2D;

namespace RelayPrep;

internal sealed class PrepLauncher : Form
{
    private static readonly Color Background = Color.FromArgb(25, 29, 44);
    private static readonly Color Foreground = Color.FromArgb(239, 242, 255);
    private static readonly Color Accent = Color.FromArgb(191, 182, 255);
    private static readonly string AppearancePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelayPrep", "appearance");

    private readonly Button launch = new() { Text = "Open session" };
    private readonly Button appearance = new() { AccessibleName = "Switch between Dark and Transparent" };
    private readonly ToolTip tips = new();
    private Point? dragOffset;
    private bool transparent;
    private PrepWindow? session;

    internal PrepLauncher(bool? startTransparent = null)
    {
        transparent = startTransparent ?? LoadAppearance();
        Text = "Relay Prep";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = SystemInformation.HighContrast ? SystemColors.Window : Background;
        ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Foreground;
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowsFeatures.ApplyAppearance(this, transparent && !SystemInformation.HighContrast, .82);
    }

    protected override void OnLoad(EventArgs e)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1,
            Padding = new Padding(12, 8, 8, 8), Margin = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 99));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        var title = new Label
        {
            Text = "Relay Prep", ForeColor = ForeColor, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 12, FontStyle.Bold), Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        bar.Controls.Add(title, 0, 0);
        Style(launch, primary: true);
        Style(appearance);
        var x = new Button { Text = "×", AccessibleName = "Exit Relay Prep" };
        Style(x);
        x.Margin = Padding.Empty;
        launch.Click += (_, _) => OpenSession();
        appearance.Click += (_, _) => ChangeAppearance();
        x.Click += (_, _) => Close();
        tips.SetToolTip(appearance, "Switch between Dark and Transparent");
        bar.Controls.Add(launch, 1, 0);
        bar.Controls.Add(appearance, 2, 0);
        bar.Controls.Add(x, 3, 0);
        Controls.Add(bar);
        foreach (Control dragHandle in new Control[] { title, bar })
        {
            dragHandle.MouseDown += (_, click) =>
            {
                if (click.Button != MouseButtons.Left) return;
                dragOffset = Cursor.Position - new Size(Location);
                dragHandle.Capture = true;
            };
            dragHandle.MouseMove += (_, _) =>
            {
                if (dragOffset is { } offset) Location = Cursor.Position - new Size(offset);
            };
            dragHandle.MouseUp += (_, _) => { dragOffset = null; dragHandle.Capture = false; };
            dragHandle.MouseCaptureChanged += (_, _) => { if (!dragHandle.Capture) dragOffset = null; };
        }
        PerformAutoScale();
        ClientSize = LogicalToDeviceUnits(new Size(395, 56));
        Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        int inset = LogicalToDeviceUnits(22);
        Location = new Point(screen.Right - Width - inset, screen.Top + inset);
        UpdateAppearanceLabel();
        ResumeLayout(true);
        base.OnLoad(e);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        int corner = LogicalToDeviceUnits(22);
        if (Width < corner || Height < corner || SystemInformation.HighContrast) return;
        using var path = new GraphicsPath();
        path.AddArc(0, 0, corner, corner, 180, 90);
        path.AddArc(Width - corner - 1, 0, corner, corner, 270, 90);
        path.AddArc(Width - corner - 1, Height - corner - 1, corner, corner, 0, 90);
        path.AddArc(0, Height - corner - 1, corner, corner, 90, 90);
        path.CloseFigure();
        Region = new Region(path);
        Invalidate();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        session?.Close();
        tips.Dispose();
        base.OnFormClosed(e);
    }

    private void OpenSession()
    {
        if (session is { IsDisposed: false })
        {
            if (session.WindowState == FormWindowState.Minimized) session.WindowState = FormWindowState.Normal;
            session.Activate();
            return;
        }

        var window = new PrepWindow(transparent, () => !Visible || WindowsFeatures.IsProtected(Handle));
        session = window;
        window.FormClosed += (_, _) =>
        {
            session = null;
            launch.Text = "Open session";
        };
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(Left, Bottom + LogicalToDeviceUnits(8));
        window.Show();
        launch.Text = "Show session";
    }

    private void ChangeAppearance()
    {
        transparent = !transparent;
        Hide();
        WindowsFeatures.ApplyAppearance(this, transparent && !SystemInformation.HighContrast, .82);
        UpdateAppearanceLabel();
        session?.SetAppearance(transparent);
        Show();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AppearancePath)!);
            File.WriteAllText(AppearancePath, transparent ? "transparent" : "dark");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void UpdateAppearanceLabel()
    {
        bool applied = Opacity < 1;
        appearance.Text = applied ? "Transparent" : "Dark";
        tips.SetToolTip(appearance, transparent && !applied
            ? "Windows is using Dark to preserve capture exclusion. Toggle appearance."
            : "Switch between Dark and Transparent");
    }

    private static bool LoadAppearance()
    {
        try { return !File.Exists(AppearancePath) || File.ReadAllText(AppearancePath) != "dark"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    private static void Style(Button button, bool primary = false)
    {
        bool contrast = SystemInformation.HighContrast;
        button.Dock = DockStyle.Fill;
        button.Margin = new Padding(0, 0, 5, 0);
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = contrast ? SystemColors.Control : primary ? Accent : Background;
        button.ForeColor = contrast ? SystemColors.ControlText : primary ? Background : Foreground;
        button.FlatAppearance.BorderColor = contrast ? SystemColors.ControlText : Color.FromArgb(91, 99, 126);
        button.FlatAppearance.MouseOverBackColor = contrast ? SystemColors.Control : primary ? Accent : Color.FromArgb(54, 63, 86);
    }
}
