using System.Runtime.InteropServices;

namespace RuEnChatCaller;

internal static class NativeMethods
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint threadId);

    private const int LangIdPrimaryMask = 0x3FF;

    // Объединено: foreground-check и чтение раскладки используют один и тот же HWND/threadId,
    // чтобы не было окна между "это окно игры" и "вот её раскладка".
    // GetWindowThreadProcessId возвращает 0 при ошибке; GetKeyboardLayout(0) в этом случае
    // незаметно вернёт раскладку ВЫЗЫВАЮЩЕГО потока (плагина), а не игры — поэтому threadId
    // проверяется явно, как и hkl.
    public static bool TryGetGameForegroundPrimaryLanguage(nint gameWindow, out int primaryLanguageId)
    {
        primaryLanguageId = 0;

        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || hwnd != gameWindow)
            return false;

        var threadId = GetWindowThreadProcessId(hwnd, out _);
        if (threadId == 0)
            return false;

        var hkl = GetKeyboardLayout(threadId);
        if (hkl == 0)
            return false;

        var langId = (int)(hkl.ToInt64() & 0xFFFF); // low word of HKL = LANGID
        primaryLanguageId = langId & LangIdPrimaryMask;
        return true;
    }
}
