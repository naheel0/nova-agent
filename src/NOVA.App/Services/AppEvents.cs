namespace NOVA.App.Services;

/// <summary>Small app-wide signals so the sidebar can refresh without a state library.</summary>
public static class AppEvents
{
    public static event Action? ConversationsChanged;
    public static event Action? PrivacyChanged;

    public static void RaiseConversationsChanged() => ConversationsChanged?.Invoke();
    public static void RaisePrivacyChanged() => PrivacyChanged?.Invoke();
}
