namespace NOVA.App.Services;

/// <summary>
/// WinUI has no console. One shared file next to the database is enough to see
/// startup and window-sizing diagnostics.
/// </summary>
public static class UiLog
{
    private static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NOVA", "ui.log");

    public static void Write(string message)
    {
        try
        {
            System.IO.File.AppendAllText(Path, $"{DateTimeOffset.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
    }
}
