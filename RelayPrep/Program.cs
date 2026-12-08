namespace RelayPrep;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--version-file", var path])
        {
            File.WriteAllText(path, typeof(Program).Assembly.GetName().Version!.ToString(3));
            return;
        }
        ApplicationConfiguration.Initialize();
        using var window = new PrepLauncher();
        Application.Run(window);
    }
}
