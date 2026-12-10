namespace NOVA.App.Services;

/// <summary>
/// Minimal .env reader for local development. Keys already present in the real
/// environment always win, so deployment config is never overridden by a file.
/// </summary>
public static class DotEnv
{
    public static void LoadFromAncestors()
    {
        foreach (var path in CandidatePaths())
        {
            if (!File.Exists(path)) continue;

            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;

                var split = line.IndexOf('=');
                if (split <= 0) continue;

                var key = line[..split].Trim();
                var value = line[(split + 1)..].Trim().Trim('"', '\'');

                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                {
                    Environment.SetEnvironmentVariable(key, value);
                }
            }

            return;
        }
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            yield return Path.Combine(dir.FullName, ".env");
        }

        yield return Path.Combine(Directory.GetCurrentDirectory(), ".env");
    }
}
