using System.Text.Json;
using Nova.Core.Abstractions;
using Nova.Core.Settings;

namespace Nova.Infrastructure.Storage;

public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NovaSettings _current = new();
    private bool _loaded;

    public JsonSettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public NovaSettings Current => _current;
    public event Action<NovaSettings>? Changed;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (_loaded) return;
        await _gate.WaitAsync(ct);
        try
        {
            if (_loaded) return;
            if (File.Exists(_path))
            {
                try
                {
                    _current = JsonSerializer.Deserialize<NovaSettings>(await File.ReadAllTextAsync(_path, ct)) ?? new();
                }
                catch (JsonException)
                {
                    _current = new NovaSettings();
                }
            }
            _loaded = true;
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(NovaSettings settings, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _current = settings;
            _loaded = true;
            await File.WriteAllTextAsync(_path, JsonSerializer.Serialize(settings, Options), ct);
        }
        finally { _gate.Release(); }

        Changed?.Invoke(settings);
    }
}
