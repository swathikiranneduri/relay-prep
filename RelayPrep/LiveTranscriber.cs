using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace RelayPrep;

internal sealed class LiveTranscriber
{
    private const int SampleRate = 24000;
    private static readonly Uri Endpoint = new("wss://api.openai.com/v1/realtime?intent=transcription");

    internal async Task RunAsync(string key, ChannelReader<byte[]> audio, Action<string> display,
        Action ready, CancellationToken token, CancellationToken stopToken)
    {
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + key);
        socket.Options.CollectHttpResponseDetails = true;
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(token, stopToken);
        startup.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            await socket.ConnectAsync(Endpoint, startup.Token).ConfigureAwait(false);
            await ConfigureAsync(socket, startup.Token).ConfigureAwait(false);
        }
        catch (WebSocketException) when (socket.HttpStatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            or HttpStatusCode.TooManyRequests)
        {
            string message = socket.HttpStatusCode switch
            {
                HttpStatusCode.Unauthorized => "OpenAI rejected the API key. Check it in Settings.",
                HttpStatusCode.Forbidden => "This project could not open live transcription. Check model access or select Economy in Settings.",
                _ => "OpenAI declined the live session (429). Check Platform limits or select Economy in Settings."
            };
            throw new InvalidOperationException(message);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && !stopToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("OpenAI did not open the live transcription session in time.");
        }
        ready();
        using var drain = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var stop = stopToken.Register(() => drain.CancelAfter(TimeSpan.FromSeconds(4)));
        await StreamAsync(socket, audio, display, drain.Token).ConfigureAwait(false);
    }

    internal static async Task ConfigureAsync(WebSocket socket, CancellationToken token)
    {
        await SendAsync(socket, new
        {
            type = "session.update",
            session = new
            {
                type = "transcription",
                audio = new { input = new
                {
                    format = new { type = "audio/pcm", rate = SampleRate },
                    transcription = new { model = "gpt-live-transcribe", delay = "low" },
                    turn_detection = (object?)null
                } }
            }
        }, token).ConfigureAwait(false);
        while (true)
        {
            using var message = await ReadAsync(socket, token).ConfigureAwait(false);
            if (message is null) throw Closed();
            var payload = message.RootElement;
            string? type = Field(payload, "type");
            if (type == "session.updated") return;
            if (type == "error") throw ServiceError(payload);
        }
    }

    internal static async Task StreamAsync(WebSocket socket, ChannelReader<byte[]> audio,
        Action<string> display, CancellationToken token)
    {
        using var run = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task<int> sending = SendAudioAsync(socket, audio, run.Token);
        using var transcript = new LiveTranscript();
        Task receiving = ReceiveTranscriptAsync(socket, transcript, display, run.Token);
        try
        {
            if (await Task.WhenAny(sending, receiving).ConfigureAwait(false) == receiving)
            {
                await receiving.ConfigureAwait(false);
                if (!sending.IsCompleted) throw Closed();
            }
            int commits = await sending.ConfigureAwait(false);
            if (receiving.IsCompleted) await receiving.ConfigureAwait(false);
            if (commits > transcript.CompletedCount)
            {
                Task timeout = Task.Delay(TimeSpan.FromMilliseconds(1800), token);
                Task finished = await Task.WhenAny(receiving, transcript.WaitForCompletionsAsync(commits, run.Token), timeout)
                    .ConfigureAwait(false);
                await finished.ConfigureAwait(false);
            }
        }
        finally
        {
            await run.CancelAsync().ConfigureAwait(false);
            await IgnoreShutdownAsync(sending).ConfigureAwait(false);
            await IgnoreShutdownAsync(receiving).ConfigureAwait(false);
        }
    }

    private static async Task IgnoreShutdownAsync(Task task)
    {
        try { await task.ConfigureAwait(false); }
        catch (Exception) { /* The primary task has already reported any session failure. */ }
    }

    private static async Task<int> SendAudioAsync(WebSocket socket, ChannelReader<byte[]> audio, CancellationToken token)
    {
        int samples = 0;
        int quietSamples = 0;
        int commits = 0;
        bool heardSpeech = false;
        await foreach (byte[] frame in audio.ReadAllAsync(token).ConfigureAwait(false))
        {
            int peak = Microphone.Peak(frame);
            // Keep a small amount of quiet audio after speech so the model can finish the final word.
            if (samples == 0 && peak < Microphone.SignalThreshold) continue;
            await SendAsync(socket, new { type = "input_audio_buffer.append", audio = Convert.ToBase64String(frame) }, token)
                .ConfigureAwait(false);
            samples += frame.Length / 2;
            if (peak >= Microphone.SignalThreshold)
            {
                heardSpeech = true;
                quietSamples = 0;
            }
            else quietSamples += frame.Length / 2;
            if ((heardSpeech && quietSamples >= SampleRate / 2) || samples >= SampleRate * 15)
            {
                await SendAsync(socket, new { type = "input_audio_buffer.commit" }, token).ConfigureAwait(false);
                commits++;
                samples = quietSamples = 0;
                heardSpeech = false;
            }
        }
        if (heardSpeech && samples >= SampleRate / 10)
        {
            await SendAsync(socket, new { type = "input_audio_buffer.commit" }, token).ConfigureAwait(false);
            commits++;
        }
        return commits;
    }

    private static async Task ReceiveTranscriptAsync(WebSocket socket, LiveTranscript transcript, Action<string> display,
        CancellationToken token)
    {
        while (true)
        {
            using var message = await ReadAsync(socket, token).ConfigureAwait(false);
            if (message is null) return;
            JsonElement payload = message.RootElement;
            string? type = Field(payload, "type");
            if (type is "error" or "conversation.item.input_audio_transcription.failed")
                throw ServiceError(payload);
            if (transcript.Apply(payload)) display(transcript.Text);
        }
    }

    internal static byte[] ToMono24k(byte[] pcm, int sampleRate, int channels)
    {
        if (sampleRate == SampleRate && channels == 1) return pcm;
        int samples = pcm.Length / (2 * channels);
        int outputSamples = (int)Math.Round(samples * (double)SampleRate / sampleRate);
        byte[] result = new byte[outputSamples * 2];
        for (int index = 0; index < outputSamples; index++)
        {
            double source = index * (double)sampleRate / SampleRate;
            int first = Math.Min((int)source, samples - 1);
            int second = Math.Min(first + 1, samples - 1);
            int start = ReadSample(first);
            short value = (short)(start + (ReadSample(second) - start) * (source - first));
            result[index * 2] = (byte)value;
            result[index * 2 + 1] = (byte)(value >> 8);
        }
        return result;

        int ReadSample(int index)
        {
            int offset = index * channels * 2;
            int first = BitConverter.ToInt16(pcm, offset);
            return channels == 1 ? first : (first + BitConverter.ToInt16(pcm, offset + 2)) / 2;
        }
    }

    private static async Task SendAsync(WebSocket socket, object payload, CancellationToken token) =>
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(payload).AsMemory(), WebSocketMessageType.Text, true, token)
            .ConfigureAwait(false);

    private static async Task<JsonDocument?> ReadAsync(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            message.Write(buffer, 0, result.Count);
            if (message.Length > 512_000) throw new InvalidOperationException("OpenAI sent an oversized live transcript event.");
        } while (!result.EndOfMessage);
        return JsonDocument.Parse(message.ToArray());
    }

    internal static string? Field(JsonElement payload, string property) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static InvalidOperationException Closed() => new("The live transcription connection closed. Start the mic to reconnect.");

    private static InvalidOperationException ServiceError(JsonElement payload)
    {
        string? code = payload.TryGetProperty("error", out var error) ? Field(error, "code") : null;
        return code switch
        {
            "insufficient_quota" or "credit_balance_exhausted" =>
                new("OpenAI API quota is unavailable. Check Platform billing."),
            "rate_limit_exceeded" or "slow_down" =>
                new("OpenAI limited the live session. Wait briefly before reconnecting."),
            _ => new("OpenAI could not continue live transcription. Check your project's model access or select Economy in Settings.")
        };
    }
}
