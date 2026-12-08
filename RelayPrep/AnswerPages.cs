using System.Text;

namespace RelayPrep;

internal sealed class AnswerPages
{
    private readonly List<Page> pages = [];
    internal int Index { get; private set; } = -1;
    internal int Count => pages.Count;
    internal Page? Current => Index >= 0 ? pages[Index] : null;

    internal Page Add(string title)
    {
        var page = new Page(title);
        pages.Add(page);
        Index = pages.Count - 1;
        return page;
    }

    internal void Move(int amount)
    {
        if (pages.Count > 0) Index = Math.Clamp(Index + amount, 0, pages.Count - 1);
    }

    internal sealed class Page(string title)
    {
        internal string Title { get; } = title;
        internal StringBuilder Text { get; } = new();
        internal bool Finished { get; set; }
    }
}

internal sealed record AnswerBlock(string? Language, string Text)
{
    internal static IEnumerable<AnswerBlock> Parse(string answer)
    {
        string? language = null;
        var text = new StringBuilder();
        foreach (string line in answer.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (text.Length > 0) yield return new(language, text.ToString().TrimEnd('\r', '\n'));
                text.Clear();
                language = language is null ? line.Trim()[3..].Trim() : null;
                continue;
            }
            text.AppendLine(line);
        }
        if (text.Length > 0) yield return new(language, text.ToString().TrimEnd('\r', '\n'));
    }
}
