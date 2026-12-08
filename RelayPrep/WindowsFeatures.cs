using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RelayPrep;

internal static class WindowsFeatures
{
    internal const int HotkeyId = 1;
    internal const int HotkeyMessage = 0x312;
    private const uint ExcludeFromCapture = 0x11;
    private const uint NoCaptureAffinity = 0;
    private const int ImmersiveDarkMode = 20;
    private const int CaptionColor = 35;
    private const int CaptionTextColor = 36;
    private static readonly string KeyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelayPrep", "platform-key.dpapi");

    internal static bool Protect(IntPtr window) =>
        SetWindowDisplayAffinity(window, ExcludeFromCapture) && IsProtected(window);

    internal static bool IsProtected(IntPtr window) =>
        GetWindowDisplayAffinity(window, out uint value) && value == ExcludeFromCapture;

    internal static bool ApplyAppearance(Form window, bool transparent, double opacity, bool excludeCapture = true)
    {
        window.AllowTransparency = transparent;
        window.Opacity = transparent ? opacity : 1;
        if (!excludeCapture)
            return SetWindowDisplayAffinity(window.Handle, NoCaptureAffinity) && !IsProtected(window.Handle);
        if (Protect(window.Handle))
            return true;

        if (transparent)
        {
            // Some Windows configurations reject affinity on a layered window.
            window.Opacity = 1;
            window.AllowTransparency = false;
            return Protect(window.Handle);
        }
        return false;
    }

    internal static void UseDarkTitleBar(IntPtr window)
    {
        if (SystemInformation.HighContrast) return;
        int enabled = 1, background = 0x1B1510, foreground = 0xF9F6F1;
        DwmSetWindowAttribute(window, ImmersiveDarkMode, ref enabled, sizeof(int));
        DwmSetWindowAttribute(window, CaptionColor, ref background, sizeof(int));
        DwmSetWindowAttribute(window, CaptionTextColor, ref foreground, sizeof(int));
    }

    internal static bool RegisterShortcut(IntPtr window) =>
        RegisterHotKey(window, HotkeyId, 0x4002, (uint)Keys.Enter);

    internal static void UnregisterShortcut(IntPtr window) => UnregisterHotKey(window, HotkeyId);

    internal static async Task<byte[]> CaptureAsync(IntPtr window, Rectangle bounds, bool requireExclusion = true)
    {
        if (requireExclusion && !IsProtected(window))
            throw new InvalidOperationException("Windows capture exclusion is unavailable.");

        await Task.Run(() => DwmFlush());
        using var frame = new Bitmap(bounds.Width, bounds.Height);
        using (var canvas = Graphics.FromImage(frame))
            canvas.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);

        double scale = Math.Min(1, 1920.0 / Math.Max(bounds.Width, bounds.Height));
        using var resized = new Bitmap(frame, Math.Max(1, (int)(bounds.Width * scale)),
            Math.Max(1, (int)(bounds.Height * scale)));
        using var output = new MemoryStream();
        resized.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    internal static string? LoadKey()
    {
        if (File.Exists(KeyPath))
        {
            byte[] plaintext = TransformKey(File.ReadAllBytes(KeyPath), encrypt: false);
            try { return Encoding.UTF8.GetString(plaintext); }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
        }
        return Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    }

    internal static void SaveKey(string key)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KeyPath)!);
        string temporaryPath = KeyPath + "." + Guid.NewGuid().ToString("N");
        byte[] plaintext = Encoding.UTF8.GetBytes(key);
        try
        {
            File.WriteAllBytes(temporaryPath, TransformKey(plaintext, encrypt: true));
            File.Move(temporaryPath, KeyPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            File.Delete(temporaryPath);
        }
    }

    internal static void RemoveKey() => File.Delete(KeyPath);

    private static byte[] TransformKey(byte[] data, bool encrypt)
    {
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        DataBlob output = default;
        try
        {
            var input = new DataBlob(data.Length, pin.AddrOfPinnedObject());
            bool ok = encrypt
                ? CryptProtectData(ref input, null, 0, 0, 0, 1, out output)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, 1, out output);
            if (!ok)
                throw new InvalidOperationException("Windows could not access the saved API key.");
            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            if (output.Data != 0)
            {
                if (!encrypt)
                    for (int offset = 0; offset < output.Size; offset++) Marshal.WriteByte(output.Data, offset, 0);
                LocalFree(output.Data);
            }
            pin.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct DataBlob(int Size, IntPtr Data);

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int valueSize);
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);
    [DllImport("crypt32.dll")]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
