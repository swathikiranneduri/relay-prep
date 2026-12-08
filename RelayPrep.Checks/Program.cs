using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using RelayPrep;

internal static class Checks
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (!args.Contains("--network-only"))
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            CheckWindow();
        }
        CheckTransportAsync().GetAwaiter().GetResult();
    }

    private static void CheckWindow()
    {
        using var window = new PrepWindow();
        Require(WindowsFeatures.IsProtected(window.Handle), "Relay Prep affinity reads back as 0x11.");
        Require(Microphone.Devices().All(device => !string.IsNullOrWhiteSpace(device.Name)), "Microphone enumeration returned valid entries.");
        Console.WriteLine($"Microphone entries: {Microphone.Devices().Count()}");
    }

    private static async Task CheckTransportAsync()
    {
        byte[] pcm = [1, 2, 3, 4];
        byte[] wave = Microphone.ToWave(pcm);
        Require(Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" &&
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)) == 16000 &&
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)) == pcm.Length &&
            wave.AsSpan(44).SequenceEqual(pcm), "WAV header and payload match 16 kHz PCM.");

        using var handler = new FakeOpenAi();
        using var http = new HttpClient(handler);
        var api = new PlatformClient(http);
        string transcript = await api.TranscribeAsync("sk-test-synthetic", wave, default);
        Require(transcript == "How did you fix the outage?", "The microphone upload returns a transcript.");
        var answer = new StringBuilder();
        var input = new AnswerInput("", transcript, "Supported network migrations.", "Requires BGP.", "Documented a safe rollback.", true, [1, 2, 3]);
        await api.AnswerAsync("sk-test-synthetic", input, delta => answer.Append(delta), default);
        Require(answer.ToString() == "I documented a safe rollback.", "Answer deltas stream in order.");
        Require(handler.TranscriptionCount == 1 && handler.AnswerCount == 1, "Transcription and explicit answer use separate requests.");
        await api.AnswerAsync("sk-test-synthetic", input with { Screenshot = null }, _ => { }, default);
        Require(!handler.LastAnswerHadImage, "A request with no attachment carries no image.");
        handler.Interrupt = true;
        try
        {
            await api.AnswerAsync("sk-test-synthetic", input, _ => { }, default);
            throw new Exception("An interrupted stream was reported as completed.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("before completion")) { }
        Console.WriteLine("PASS: truncated SSE is detected.");
    }

    private static void Require(bool success, string description)
    {
        if (!success) throw new Exception(description);
        Console.WriteLine("PASS: " + description);
    }

    private sealed class FakeOpenAi : HttpMessageHandler
    {
        internal int TranscriptionCount { get; private set; }
        internal int AnswerCount { get; private set; }
        internal bool LastAnswerHadImage { get; private set; }
        internal bool Interrupt { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Headers.Authorization?.ToString() != "Bearer sk-test-synthetic" || request.RequestUri?.Host != "api.openai.com")
                throw new Exception("Unexpected API route or authorization.");
            string body = await request.Content!.ReadAsStringAsync(token);
            if (request.RequestUri.AbsolutePath == "/v1/audio/transcriptions")
            {
                TranscriptionCount++;
                Require(body.Contains("gpt-transcribe") && body.Contains("audio/wav"), "Transcription sends audio and the selected model.");
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"text":"How did you fix the outage?"}""") };
            }
            AnswerCount++;
            using var document = JsonDocument.Parse(body);
            var json = document.RootElement;
            Require(request.RequestUri.AbsolutePath == "/v1/responses" && json.GetProperty("model").GetString() == "gpt-6-luna" &&
                json.GetProperty("stream").GetBoolean() &&
                !json.GetProperty("store").GetBoolean(), "Responses request enables streaming and disables response storage.");
            var content = json.GetProperty("input")[0].GetProperty("content");
            LastAnswerHadImage = content.GetArrayLength() > 1;
            Require(content[0].GetProperty("text").GetString()!.Contains("Documented a safe rollback.") &&
                json.GetProperty("instructions").GetString()!.Contains("STAR"), "Answer request carries context and STAR instructions.");
            if (LastAnswerHadImage)
                Require(content[1].GetProperty("image_url").GetString() == "data:image/png;base64,AQID", "Answer submission carries the selected image.");
            const string events = """
                data: {"type":"response.output_text.delta","delta":"I documented"}

                data: {"type":"response.output_text.delta","delta":" a safe rollback."}

                """;
            return new(HttpStatusCode.OK) { Content = new StringContent(events +
                (Interrupt ? "" : "\ndata: {\"type\":\"response.completed\"}\n\n")) };
        }
    }
}
