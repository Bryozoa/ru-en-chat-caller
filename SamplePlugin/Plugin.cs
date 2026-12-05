using System;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace RuEnChatCaller;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const int LangIdRussian = 0x19;
    private const int LangIdEnglish = 0x09;

    private bool _wasChatActive;
    private int? _lastLangId;
    private bool _loggedTickError;
    private readonly ChatSounds _sounds;

    public Plugin()
    {
        _sounds = new ChatSounds(PluginInterface.AssemblyLocation.DirectoryName!);
        Framework.Update += OnFrameworkUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnFrameworkUpdate;
        _sounds.Dispose();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        try
        {
            Tick();
            _loggedTickError = false;
        }
        catch (Exception ex)
        {
            // try/catch не перехватывает AccessViolationException — при неверном layout
            // структур процесс (игра) просто упадёт, а не попадёт сюда. Лог ограничен одним
            // сообщением до следующего успешного тика, иначе будет флуд на каждый Framework.Update.
            if (!_loggedTickError)
            {
                Log.Error(ex, "RuEnChatCaller: unhandled error in framework update");
                _loggedTickError = true;
            }
        }
    }

    private unsafe void Tick()
    {
        if (!ClientState.IsLoggedIn)
        {
            _wasChatActive = false;
            _lastLangId = null;
            return;
        }

        var isChatActive = IsChatInputActive();
        if (!isChatActive)
        {
            _wasChatActive = false;
            _lastLangId = null;
            return;
        }

        // Сброс, а не просто return: иначе "чат активен, но окно не в фокусе" (Alt+Tab) и затем
        // возврат в игру с тем же языком не даст нового сигнала, т.к. _wasChatActive останется true.
        if (!NativeMethods.TryGetGameForegroundPrimaryLanguage(PluginInterface.UiBuilder.WindowHandlePtr, out var langId))
        {
            _wasChatActive = false;
            _lastLangId = null;
            return;
        }

        var justFocused = !_wasChatActive;
        var languageChanged = _lastLangId.HasValue && _lastLangId.Value != langId;

        if (justFocused || languageChanged)
            PlaySoundFor(langId);

        _wasChatActive = true;
        _lastLangId = langId;
    }

    private static unsafe bool IsChatInputActive()
    {
        var stage = AtkStage.Instance();
        if (stage == null)
            return false;

        var inputManager = stage->AtkInputManager;
        if (inputManager == null || inputManager->TextInput == null)
            return false;

        var chatLog = GameGui.GetAddonByName<AddonChatLog>("ChatLog");
        if (chatLog == null || chatLog->TextInput == null)
            return false;

        // inputManager->TextInput — общий AtkTextInput (чей получатель событий сейчас активен);
        // chatLog->TextInput->AtkTextInputEventInterface — встроенный интерфейс конкретно
        // компонента чата (сгенерирован через [Inherits<AtkTextInput.AtkTextInputEventInterface>]).
        // Совпадение указателей = именно поле чата сейчас получает текстовый ввод.
        return inputManager->IsTextInputActive
            && inputManager->TextInput->TargetTextInputEventInterface
               == &chatLog->TextInput->AtkTextInputEventInterface;
    }

    private void PlaySoundFor(int langId)
    {
        switch (langId)
        {
            case LangIdRussian:
                _sounds.PlayRussian(Log);
                break;
            case LangIdEnglish:
                _sounds.PlayEnglish(Log);
                break;
            // другой язык — тишина
        }
    }
}
