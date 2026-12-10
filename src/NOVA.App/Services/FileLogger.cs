using Microsoft.Extensions.Logging;

namespace NOVA.App.Services;

/// <summary>
/// WinUI has no console. This writes Blazor/MAUI logs next to the database so
/// startup failures are diagnosable instead of a blank WebView.
/// </summary>
public sealed class FileLoggerProvider(string path) : ILoggerProvider
{
    private readonly object _gate = new();

    public ILogger CreateLogger(string categoryName) => new FileLogger(path, categoryName, _gate);

    public void Dispose() { }

    private sealed class FileLogger(string path, string category, object gate) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var line = $"{DateTimeOffset.Now:HH:mm:ss.fff} [{logLevel}] {category}: {formatter(state, exception)}";
            if (exception is not null) line += Environment.NewLine + exception;

            lock (gate)
            {
                try { File.AppendAllText(path, line + Environment.NewLine); }
                catch (IOException) { }
            }
        }
    }
}
