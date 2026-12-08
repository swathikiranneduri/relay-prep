using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace RelayPrep;

internal sealed class AnswerFlowchart
{
    private const string NodePattern = """[A-Za-z_][\w-]*(?:\s*(?:\[[^\]]+\]|\{[^}]+\}|\([^)]+\)))?""";
    private static readonly Regex NodeSyntax = new("""^(?<id>[A-Za-z_][\w-]*)(?:\s*(?<shape>[\[{(])(?<label>.*)[\]})])?$""",
        RegexOptions.CultureInvariant);
    private static readonly Regex EdgeSyntax = new("^(" + NodePattern + @")\s*-->\s*(?:\|([^|]+)\|\s*)?(" + NodePattern + ")$",
        RegexOptions.CultureInvariant);
    private readonly Dictionary<string, Node> nodes = new(StringComparer.Ordinal);
    private readonly List<Edge> edges = [];

    internal static bool TryParse(string source, out AnswerFlowchart? chart)
    {
        chart = null;
        string[] lines = source.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2 || lines.Length > 65 || !Regex.IsMatch(lines[0], @"^(?:flowchart|graph)\s+(?:TD|TB)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return false;
        var parsed = new AnswerFlowchart();
        foreach (string sourceLine in lines.Skip(1))
        {
            string line = sourceLine.TrimEnd(';');
            if (line.StartsWith("%%", StringComparison.Ordinal)) continue;
            var edge = EdgeSyntax.Match(line);
            if (edge.Success)
            {
                if (!parsed.AddNode(edge.Groups[1].Value, out string from) ||
                    !parsed.AddNode(edge.Groups[3].Value, out string to)) return false;
                parsed.edges.Add(new(from, to, edge.Groups[2].Value.Trim('"')));
            }
            else if (!parsed.AddNode(line, out _)) return false;
        }
        if (parsed.nodes.Count is < 2 or > 24 || parsed.edges.Count == 0) return false;
        chart = parsed;
        return true;
    }

    private bool AddNode(string descriptor, out string id)
    {
        Match node = NodeSyntax.Match(descriptor.Trim());
        id = node.Groups["id"].Value;
        if (!node.Success) return false;
        string label = node.Groups["label"].Value.Trim().Trim('"');
        if (label.Length > 100) label = label[..97] + "...";
        if (label.Length != 0 || !nodes.ContainsKey(id))
            nodes[id] = new(label.Length == 0 ? id : label, node.Groups["shape"].Value == "{");
        return true;
    }

    internal Bitmap Draw(Color background, Color card, Color text, Color accent, float scale)
    {
        const int boxWidth = 178, boxHeight = 65, gap = 34, pitch = 105, padding = 22;
        var levels = RankNodes();
        int widest = levels.Max(row => row.Count);
        int width = Math.Max(360, widest * (boxWidth + gap) - gap + padding * 2);
        int height = levels.Count * pitch - (pitch - boxHeight) + padding * 2;
        var bitmap = new Bitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(background);
        graphics.ScaleTransform(scale, scale);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var connector = new Pen(accent, 1.7f);
        using var arrow = new AdjustableArrowCap(4, 5);
        connector.CustomEndCap = arrow;
        using var outline = new Pen(accent, 1);
        using var surface = new SolidBrush(card);
        using var foreground = new SolidBrush(text);
        using var nodeFont = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        using var edgeFont = new Font("Segoe UI", 11, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
        var positions = new Dictionary<string, Rectangle>();
        for (int level = 0; level < levels.Count; level++)
        {
            var row = levels[level];
            int left = (width - (row.Count * (boxWidth + gap) - gap)) / 2;
            for (int column = 0; column < row.Count; column++)
                positions[row[column]] = new Rectangle(left + column * (boxWidth + gap), padding + level * pitch, boxWidth, boxHeight);
        }

        foreach (Edge edge in edges)
        {
            Rectangle from = positions[edge.From];
            Rectangle to = positions[edge.To];
            int x1 = from.Left + from.Width / 2, x2 = to.Left + to.Width / 2;
            if (from.Top < to.Top)
            {
                int mid = from.Bottom + (to.Top - from.Bottom) / 2;
                graphics.DrawLines(connector, new Point[] { new(x1, from.Bottom), new(x1, mid), new(x2, mid), new(x2, to.Top - 2) });
                if (edge.Label.Length > 0)
                    graphics.DrawString(edge.Label, edgeFont, foreground, Math.Max(0, x2 + 5), mid - 14);
            }
            else
            {
                int right = Math.Max(from.Right, to.Right) + 11;
                int y1 = from.Top + from.Height / 2, y2 = to.Top + to.Height / 2;
                if (y1 == y2) y1 -= 12;
                graphics.DrawLines(connector, new Point[] { new(from.Right, y1), new(right, y1), new(right, y2), new(to.Right + 2, y2) });
                if (edge.Label.Length > 0)
                    graphics.DrawString(edge.Label, edgeFont, foreground, Math.Max(0, right - 28), Math.Min(y1, y2) - 16);
            }
        }
        foreach ((string id, Rectangle box) in positions)
        {
            Node node = nodes[id];
            using var shape = new GraphicsPath();
            if (node.Decision)
            {
                int inset = 17, middle = box.Top + box.Height / 2;
                shape.AddPolygon(new Point[] { new(box.Left, middle), new(box.Left + inset, box.Top), new(box.Right - inset, box.Top),
                    new(box.Right, middle), new(box.Right - inset, box.Bottom), new(box.Left + inset, box.Bottom) });
            }
            else
            {
                shape.AddArc(box.Left, box.Top, 16, 16, 180, 90);
                shape.AddArc(box.Right - 16, box.Top, 16, 16, 270, 90);
                shape.AddArc(box.Right - 16, box.Bottom - 16, 16, 16, 0, 90);
                shape.AddArc(box.Left, box.Bottom - 16, 16, 16, 90, 90);
                shape.CloseFigure();
            }
            graphics.FillPath(surface, shape);
            graphics.DrawPath(outline, shape);
            graphics.DrawString(node.Label, nodeFont, foreground, Rectangle.Inflate(box, -18, -7), center);
        }
        return bitmap;
    }

    internal string Describe() => string.Join(". ", edges.Select(edge =>
        nodes[edge.From].Label + " to " + nodes[edge.To].Label + (edge.Label.Length > 0 ? " via " + edge.Label : "")));

    private List<List<string>> RankNodes()
    {
        var remaining = new HashSet<string>(nodes.Keys, StringComparer.Ordinal);
        var rows = new List<List<string>>();
        while (remaining.Count > 0)
        {
            var ready = nodes.Keys.Where(id => remaining.Contains(id) &&
                !edges.Any(edge => edge.To == id && remaining.Contains(edge.From))).ToList();
            if (ready.Count == 0) ready.Add(nodes.Keys.First(remaining.Contains));
            foreach (string id in ready) remaining.Remove(id);
            // Keep each row narrow enough to read in the answer pane.
            rows.AddRange(ready.Chunk(2).Select(row => row.ToList()));
        }
        return rows;
    }

    private sealed record Node(string Label, bool Decision);
    private sealed record Edge(string From, string To, string Label);
}
