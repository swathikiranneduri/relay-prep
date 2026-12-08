using System.Text.Json;

namespace RelayPrep;

internal sealed class LiveTranscript : IDisposable
{
    private const int TextLimit = 15_000;
    private readonly List<Turn> turns = [];
    private readonly Dictionary<string, Turn> byId = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim completion = new(0);
    private int completed;

    internal int CompletedCount => Volatile.Read(ref completed);

    internal string Text
    {
        get
        {
            var lines = new List<string>();
            int length = 0;
            for (int index = turns.Count - 1; index >= 0 && length < TextLimit; index--)
            {
                string text = turns[index].Text.Trim();
                if (text.Length == 0) continue;
                lines.Add(text);
                length += text.Length + Environment.NewLine.Length;
            }
            lines.Reverse();
            string transcript = string.Join(Environment.NewLine, lines);
            return Tail(transcript);
        }
    }

    internal bool Apply(JsonElement payload)
    {
        string? type = LiveTranscriber.Field(payload, "type");
        if (type is not ("input_audio_buffer.committed" or "conversation.item.input_audio_transcription.delta" or
            "conversation.item.input_audio_transcription.completed"))
            return false;
        string? id = LiveTranscriber.Field(payload, "item_id");
        if (string.IsNullOrEmpty(id)) return false;

        if (!byId.TryGetValue(id, out Turn? turn))
        {
            turn = new Turn(id);
            byId.Add(id, turn);
            turns.Add(turn);
        }
        if (type == "input_audio_buffer.committed")
        {
            string? previous = LiveTranscriber.Field(payload, "previous_item_id");
            if (previous is not null && byId.TryGetValue(previous, out var parent) && parent != turn)
            {
                turns.Remove(turn);
                turns.Insert(turns.IndexOf(parent) + 1, turn);
            }
            else if (previous is null && payload.TryGetProperty("previous_item_id", out _))
            {
                turns.Remove(turn);
                turns.Insert(0, turn);
            }
            return turn.Text.Length != 0;
        }
        if (turn.Completed) return false;
        if (type == "conversation.item.input_audio_transcription.delta")
        {
            string? delta = LiveTranscriber.Field(payload, "delta");
            if (string.IsNullOrEmpty(delta)) return false;
            turn.Text = Tail(turn.Text + delta);
            return true;
        }

        turn.Text = Tail(LiveTranscriber.Field(payload, "transcript") ?? turn.Text);
        turn.Completed = true;
        Interlocked.Increment(ref completed);
        completion.Release();
        while (turns.Count > 220 && turns[0].Completed)
        {
            byId.Remove(turns[0].Id);
            turns.RemoveAt(0);
        }
        return true;
    }

    internal async Task WaitForCompletionsAsync(int count, CancellationToken token)
    {
        while (CompletedCount < count)
            await completion.WaitAsync(token).ConfigureAwait(false);
    }

    public void Dispose() => completion.Dispose();

    private static string Tail(string text) => text.Length > TextLimit ? text[^TextLimit..] : text;

    private sealed class Turn(string id)
    {
        internal string Id { get; } = id;
        internal string Text { get; set; } = "";
        internal bool Completed { get; set; }
    }
}
