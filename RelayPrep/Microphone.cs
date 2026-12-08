using System.Runtime.InteropServices;

namespace RelayPrep;

internal sealed record MicrophoneDevice(uint Id, string Name)
{
    public override string ToString() => Name;
}

internal static class Microphone
{
    private const int SampleRate = 16000;
    private const int BytesPerSecond = SampleRate * 2;
    private const int ChunkBytes = BytesPerSecond * 3;
    private const int BufferBytes = BytesPerSecond / 5;
    private const uint Done = 1;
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

    internal static void Record(uint device, Action started, Action<byte[]> onChunk, CancellationToken token)
    {
        var format = new Format { Tag = 1, Channels = 1, SamplesPerSecond = SampleRate,
            AverageBytesPerSecond = BytesPerSecond, BlockAlign = 2, BitsPerSample = 16 };
        Check(waveInOpen(out IntPtr handle, device, ref format, 0, 0, 0));
        var buffers = new List<AudioBuffer>();
        using var pending = new MemoryStream();
        int nextBuffer = 0;
        try
        {
            for (int index = 0; index < 4; index++)
            {
                var buffer = new AudioBuffer();
                buffers.Add(buffer);
                Check(waveInPrepareHeader(handle, buffer.Pointer, HeaderSize));
                buffer.Prepared = true;
                Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
            }
            Check(waveInStart(handle));
            started();
            while (!token.IsCancellationRequested)
            {
                var buffer = buffers[nextBuffer];
                var header = Marshal.PtrToStructure<Header>(buffer.Pointer);
                if ((header.Flags & Done) == 0)
                {
                    token.WaitHandle.WaitOne(30);
                    continue;
                }
                Append(header);
                Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
                nextBuffer = (nextBuffer + 1) % buffers.Count;
                if (pending.Length >= ChunkBytes) Emit();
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
            var pcm = new byte[header.BytesRecorded];
            Marshal.Copy(header.Data, pcm, 0, pcm.Length);
            pending.Write(pcm);
        }

        void Emit()
        {
            var pcm = pending.ToArray();
            pending.SetLength(0);
            if (pcm.Length < BytesPerSecond / 4 || !ContainsSound(pcm)) return;
            onChunk(ToWave(pcm));
        }
    }

    private static bool ContainsSound(byte[] pcm)
    {
        for (int index = 0; index + 1 < pcm.Length; index += 2)
            if (Math.Abs((int)BitConverter.ToInt16(pcm, index)) > 110) return true;
        return false;
    }

    internal static byte[] ToWave(byte[] pcm)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8);
        writer.Write(pcm.Length + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(BytesPerSecond);
        writer.Write((short)2);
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
        private readonly IntPtr data = Marshal.AllocHGlobal(BufferBytes);

        internal AudioBuffer()
        {
            Pointer = Marshal.AllocHGlobal((int)HeaderSize);
            Marshal.StructureToPtr(new Header { Data = data, BufferLength = BufferBytes }, Pointer, false);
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
    [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr device);
}
