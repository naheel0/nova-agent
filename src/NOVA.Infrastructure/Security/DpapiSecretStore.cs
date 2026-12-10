using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nova.Core.Abstractions;

namespace Nova.Infrastructure.Security;

/// <summary>
/// API keys encrypted with Windows DPAPI (CurrentUser scope) and stored in
/// %LOCALAPPDATA%\NOVA\secrets.json. The file alone is useless on another machine
/// or another user account, and nothing is ever written in plaintext.
/// </summary>
public sealed class DpapiSecretStore : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("NOVA.Secrets.v1");
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DpapiSecretStore(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA", "secrets.json");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public async Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var all = Load();
            all[key] = Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(value)));
            Save(all);
        }
        finally { _gate.Release(); }
    }

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var all = Load();
            if (!all.TryGetValue(key, out var b64)) return null;
            return Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(b64)));
        }
        finally { _gate.Release(); }
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var all = Load();
            if (all.Remove(key)) Save(all);
        }
        finally { _gate.Release(); }
    }

    public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(Load().Keys.OrderBy(k => k).ToList());

    private static byte[] Protect(byte[] data) =>
        ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    private static byte[] Unprotect(byte[] data) =>
        ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);

    private Dictionary<string, string> Load()
    {
        if (!File.Exists(_path)) return new(StringComparer.Ordinal);
        try
        {
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new(StringComparer.Ordinal);
        }
        catch (Exception)
        {
            // Corrupt secret store should never take the app down.
            return new(StringComparer.Ordinal);
        }
    }

    private void Save(Dictionary<string, string> all) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
}
