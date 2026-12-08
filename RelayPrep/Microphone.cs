using System.Runtime.InteropServices;

namespace RelayPrep;

internal sealed record MicrophoneDevice(uint Id, string Name)
{
    public override string ToString() => Name;
}

internal static class Microphone
{
    internal const int SignalThreshold = 12;
    internal const int TranscriptionChunkSeconds = 6;
    private const uint Done = 1;
    private const uint CallbackEvent = 0x00050000;
    private const uint BadFormat = 32;
    private static readonly int[] SampleRates = [16000, 48000, 44100, 32000];
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();

    internal static IEnumerable<MicrophoneDevice> Devices()
    {
        uint count = waveInGetNumDevs();
        if (count > 0) yield return new(uint.MaxValue, "Windows default microphone");
        for (uint id = 0; id < count; id++)
        {
            if (waveInGetDevCaps((UIntPtr)id, out DeviceCaps caps, (uint)Marshal.SizeOf<DeviceCaps>()) == 0)
                yield return new(id, caps.Name);
        }
    }

    internal static void Record(uint device, Action started, Action<int> onLevel,
        Action<byte[]>? onChunk, CancellationToken token, Action<byte[], int, int>? onFrame = null)
    {
        using var audioReady = new AutoResetEvent(false);
        var (handle, sampleRate, channels) = Open(device, audioReady.SafeWaitHandle.DangerousGetHandle(), onFrame is not null);
        WaitHandle[] wake = [audioReady, token.WaitHandle];
        int bytesPerSecond = sampleRate * channels * 2;
        var buffers = new List<AudioBuffer>();
        using var pending = new MemoryStream();
        int peak = 0;
        int nextBuffer = 0;
        try
        {
            for (int index = 0; index < 4; index++)
            {
                var buffer = new AudioBuffer(bytesPerSecond / 5);
                buffers.Add(buffer);
                Check(waveInPrepareHeader(handle, buffer.Pointer, HeaderSize));
                buffer.Prepared = true;
                Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
            }
            Check(waveInStart(handle));
            started();
            long lastBuffer = Environment.TickCount64;
            while (!token.IsCancellationRequested)
            {
                var buffer = buffers[nextBuffer];
                var header = Marshal.PtrToStructure<Header>(buffer.Pointer);
                if ((header.Flags & Done) == 0)
                {
                    if (Environment.TickCount64 - lastBuffer > 4_000)
                        throw new InvalidOperationException("Windows opened the microphone but delivered no audio. Try another input or check Windows microphone access.");
                    WaitHandle.WaitAny(wake, 120);
                    continue;
                }
                Append(header);
                lastBuffer = Environment.TickCount64;
                Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
                nextBuffer = (nextBuffer + 1) % buffers.Count;
                if (pending.Length >= bytesPerSecond * TranscriptionChunkSeconds) Emit();
            }
            Check(waveInReset(handle));
            for (int offset = 0; offset < buffers.Count; offset++)
                Append(Marshal.PtrToStructure<Header>(buffers[(nextBuffer + offset) % buffers.Count].Pointer));
            Emit();
        }
        finally
        {
            waveInReset(handle);
            foreach (AudioBuffer buffer in buffers)
            {
                if (buffer.Prepared) waveInUnprepareHeader(handle, buffer.Pointer, HeaderSize);
                buffer.Dispose();
            }
            waveInClose(handle);
        }

        void Append(Header header)
        {
            if (header.BytesRecorded == 0) return;
            int length = (int)header.BytesRecorded / (channels * 2) * (channels * 2);
            if (length == 0) return;
            var pcm = new byte[length];
            Marshal.Copy(header.Data, pcm, 0, pcm.Length);
            int bufferPeak = Peak(pcm);
            onLevel(bufferPeak);
            onFrame?.Invoke(pcm, sampleRate, channels);
            if (onChunk is null) return;
            peak = Math.Max(peak, bufferPeak);
            pending.Write(pcm);
        }

        void Emit()
        {
            if (onChunk is not null && pending.Length >= bytesPerSecond / 4 && peak >= SignalThreshold)
                onChunk(ToWave(pending.ToArray(), sampleRate, channels));
            pending.SetLength(0);
            peak = 0;
        }
    }

    private static (IntPtr Handle, int SampleRate, int Channels) Open(uint device, IntPtr signal, bool live)
    {
        foreach (int channels in new[] { 1, 2 })
        {
            foreach (int rate in live ? new[] { 24000, 48000, 44100, 16000, 32000 } : SampleRates)
            {
                var format = new Format { Tag = 1, Channels = (ushort)channels, SamplesPerSecond = (uint)rate,
                    AverageBytesPerSecond = (uint)(rate * channels * 2), BlockAlign = (ushort)(channels * 2), BitsPerSample = 16 };
                uint result = waveInOpen(out IntPtr handle, (UIntPtr)device, ref format, signal, 0, CallbackEvent);
                if (result == 0) return (handle, rate, channels);
                if (result != BadFormat) Check(result);
            }
        }
        throw new InvalidOperationException("This microphone rejected the available PCM formats. Select another Windows input.");
    }

    internal static int Peak(byte[] pcm)
    {
        int maximum = 0;
        for (int index = 0; index + 1 < pcm.Length; index += 2)
            maximum = Math.Max(maximum, Math.Abs((int)BitConverter.ToInt16(pcm, index)));
        return maximum;
    }

    internal static byte[] ToWave(byte[] pcm, int sampleRate = 16000, int channels = 1)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8);
        writer.Write(pcm.Length + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        return output.ToArray();
    }

    private static void Check(uint error)
    {
        if (error != 0)
            throw new InvalidOperationException($"Windows microphone error {error}. Check device access and microphone privacy settings.");
    }

    private sealed class AudioBuffer : IDisposable
    {
        internal IntPtr Pointer { get; }
        internal bool Prepared { get; set; }
        private readonly IntPtr data;

        internal AudioBuffer(int bufferBytes)
        {
            data = Marshal.AllocHGlobal(bufferBytes);
            Pointer = Marshal.AllocHGlobal((int)HeaderSize);
            Marshal.StructureToPtr(new Header { Data = data, BufferLength = (uint)bufferBytes }, Pointer, false);
        }
        public void Dispose()
        {
            Marshal.FreeHGlobal(Pointer);
            Marshal.FreeHGlobal(data);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Format
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, AverageBytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public IntPtr Data;
        public uint BufferLength, BytesRecorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceCaps
    {
        public ushort Manufacturer, Product;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Formats;
        public ushort Channels, Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint waveInGetDevCaps(UIntPtr id, out DeviceCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr device, UIntPtr id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr device);
}
