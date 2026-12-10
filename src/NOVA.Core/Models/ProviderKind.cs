namespace Nova.Core.Models;

public static class ProviderKind
{
    public const string Ollama = "ollama";
    public const string OpenAI = "openai";
    public const string Anthropic = "anthropic";
    public const string Gemini = "gemini";
    public const string OpenRouter = "openrouter";
    public const string DeepSeek = "deepseek";
    public const string Groq = "groq";
    public const string Mistral = "mistral";
    public const string Custom = "custom";

    /// <summary>Presets shown in the UI. Every cloud preset speaks the OpenAI wire format.</summary>
    public static readonly (string Kind, string Label, string BaseUrl, bool IsCloud)[] BuiltIn =
    [
        (Ollama,     "Ollama (local)",           "http://localhost:11434",                                    false),
        (OpenAI,     "OpenAI",                   "https://api.openai.com/v1",                                 true),
        (Anthropic,  "Anthropic",                "https://api.anthropic.com/v1",                              true),
        (Gemini,     "Google Gemini",            "https://generativelanguage.googleapis.com/v1beta/openai",   true),
        (OpenRouter, "OpenRouter",               "https://openrouter.ai/api/v1",                              true),
        (DeepSeek,   "DeepSeek",                 "https://api.deepseek.com/v1",                               true),
        (Groq,       "Groq",                     "https://api.groq.com/openai/v1",                            true),
        (Mistral,    "Mistral",                  "https://api.mistral.ai/v1",                                 true),
        (Custom,     "Custom OpenAI-compatible", "",                                                          true),
    ];

    public static bool IsCloud(string kind) =>
        !string.Equals(kind, Ollama, StringComparison.OrdinalIgnoreCase);

    public static string DefaultBaseUrl(string kind) =>
        BuiltIn.FirstOrDefault(b => b.Kind == kind).BaseUrl ?? "";
}
