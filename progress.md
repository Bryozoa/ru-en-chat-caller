# Прогресс по plan.md — состояние на 2026-12-03

Статус: сниппеты применены к проекту (`SamplePlugin/Plugin.cs`, `SamplePlugin/NativeMethods.cs`,
`SamplePlugin/SamplePlugin.csproj`), файлы шаблона `Configuration.cs`, `Windows/ConfigWindow.cs`,
`Windows/MainWindow.cs`, `Data/goat.png` удалены. Сборка НЕ выполнена — в этой среде не установлен
.NET SDK (`dotnet --version` → "No .NET SDKs were found"). Собрать и проверить в IDE
(Visual Studio/Rider) — следующий шаг, затем тестирование по п.6 plan.md.

## Проверено

В установленном `FFXIVClientStructs.dll` (v7.58.1.9524, `%AppData%\XIVLauncher\addon\Hooks\dev\`)
строковым поиском по метаданным подтверждено только наличие идентификаторов `AddonChatLog`,
`AtkTextInput`, `IsTextInputActive`, `TargetTextInputEventInterface`, `PlayChatSoundEffect` в
сборке — это НЕ подтверждает, какой структуре принадлежит поле, его тип и layout. Именно это
допущение привело к ошибке ниже (п. «Исправление 2026-12-03»).

Позже сверено напрямую с исходниками `aers/FFXIVClientStructs` (GitHub, через content API,
без авторизации):
- `AddonChatLog.TextInput` → `AtkComponentTextInput*` (`AddonChatLog.cs`, offset `0x260`).
- `IsTextInputActive` → `bool` на `AtkInputManager` (`AtkInputManager.cs`, offset `0x1896`),
  рядом `AtkInputManager.TextInput` → `AtkTextInput*` (offset `0`).
- `TargetTextInputEventInterface` → указатель на `AtkTextInput` (`AtkTextInput.cs`, offset `0x8`),
  тип `AtkTextInput.AtkTextInputEventInterface*`.
- `AtkComponentTextInput` объявлен с `[Inherits<AtkTextInput.AtkTextInputEventInterface>]` —
  по генератору интеропа (`InteropGenerator.Rendering.Inheritance.cs`) это даёт встроенное поле
  с именем самого интерфейса, т.е. `AtkComponentTextInput.AtkTextInputEventInterface`.
- `AtkStage.Instance()->AtkInputManager` подтверждён в `AtkStage.cs` (offset `0x28`).
- `UIGlobals.PlayChatSoundEffect(uint effectId)` — допустимый диапазон 1–16, иначе
  `ArgumentException`; значения 1 и 2 валидны, сигнатура не блокер.

Layout проверен по исходникам aers/FFXIVClientStructs (main branch), а не только по IntelliSense;
соответствие установленной DLL (v7.58.1.9524) ещё не подтверждено, как и поведение в реальной
игре (п.6 plan.md).

## Исправление 2026-12-03 — IsChatInputActive() обращался к неправильным структурам

Старая версия брала `chatLog->TextInput` (на деле `AtkComponentTextInput*`) и читала у него
`IsTextInputActive` и `TargetTextInputEventInterface` — оба поля принадлежат другим структурам
(`AtkInputManager` и `AtkTextInput` соответственно), так что код не скомпилировался бы. См. раздел
«Проверено» выше для точных offset'ов. Исправленный вариант — в сниппете `Plugin.cs` ниже.

## Исправление 2026-12-03 — четыре мелких замечания по сниппетам

1. После неудачного `TryGetGameForegroundPrimaryLanguage()` в `Tick()` теперь сброс состояния
   (`_wasChatActive = false; _lastLangId = null;`), а не просто `return`. Иначе сценарий
   «чат EN → Alt+Tab → возврат в игру с EN» не даёт нового сигнала, т.к. `_wasChatActive` остаётся
   `true` с прошлого тика.
2. В `IsChatInputActive()` указатель `AtkStage.Instance()` разыменовывался до проверки на `null`
   (`AtkStage.Instance()->AtkInputManager`). Добавлена проверка `stage == null` первой.
3. Дескриптор окна игры больше не кэшируется в поле при создании плагина
   (`Process.GetCurrentProcess().MainWindowHandle`, который в момент конструктора может ещё быть
   `0` и остаться так навсегда). Используется `PluginInterface.UiBuilder.WindowHandlePtr` —
   подтверждено в исходнике Dalamud (`UiBuilder.cs`): "HWND of the main game window, or 0 if it is
   not available yet", то есть само API рассчитано на чтение при каждой проверке, а не на
   кэширование. Поле `_gameWindow` и `using System.Diagnostics` убраны.
4. `GameGui.GetAddonByName("ChatLog")` заменён на типизированный `GameGui.GetAddonByName<AddonChatLog>("ChatLog")`.
   Нетипизированный метод возвращает обёртку `AtkUnitBasePtr` (`Dalamud/Game/NativeWrapper/AtkUnitBasePtr.cs`),
   у которой есть только `implicit operator nint` — нет прямого преобразования в `AddonChatLog*`.
   Типизированная перегрузка `T* GetAddonByName<T>(string, int)` (`IGameGui.cs`) возвращает
   нужный указатель напрямую и для этого и предусмотрена. Проверка на `null` не изменилась.

## Решение по UI шаблона

Договорились убрать из SamplePlugin всё, что не нужно для прототипа без UI:
`Windows/ConfigWindow.cs`, `Windows/MainWindow.cs`, `Configuration.cs`, `Data/goat.png`,
а также соответствующий `ItemGroup`/`Content Include` в `.csproj` и command handler `/pmycommand`.

## Сниппеты для применения

### `SamplePlugin.csproj` — манифест
```xml
<PropertyGroup>
  <Version>0.0.0.1</Version>
  <Author>your name here</Author>
  <Name>Ru/En Chat Caller</Name>
  <Punchline>Chat ping sound on RU/EN keyboard layout switch.</Punchline>
  <Description>Plays a sound when the chat input gains focus and when the keyboard layout changes while typing.</Description>
  <RepoUrl>https://github.com/yourname/ru-en-chat-caller</RepoUrl>
  <Tags>chat;keyboard;sound</Tags>
</PropertyGroup>
<!-- удалить ItemGroup с Content Include="..\Data\goat.png" -->
```

### Новый файл `NativeMethods.cs`
```csharp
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
```

### `Plugin.cs` — убрать окна, добавить сервисы и state machine
```csharp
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

    public Plugin()
    {
        Framework.Update += OnFrameworkUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnFrameworkUpdate;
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

    private static void PlaySoundFor(int langId)
    {
        switch (langId)
        {
            case LangIdRussian:
                UIGlobals.PlayChatSoundEffect(1);
                break;
            case LangIdEnglish:
                UIGlobals.PlayChatSoundEffect(2);
                break;
            // другой язык — тишина
        }
    }
}
```

## Открытые вопросы на завтра

1. ~~`IsGameForeground()` — заглушка `true`~~ — исправлено: объединено с чтением раскладки в
   `NativeMethods.TryGetGameForegroundPrimaryLanguage(gameWindow, …)`, сравнивает foreground HWND
   с `PluginInterface.UiBuilder.WindowHandlePtr` (не кэшируется, см. «Исправление 2026-12-03» ниже).
2. ~~`IsChatInputActive()` обращался к `AtkComponentTextInput` как к `AtkInputManager`/`AtkTextInput`~~
   — исправлено по исходникам FFXIVClientStructs (см. «Проверено» и «Исправление 2026-12-03»).
   Тем не менее это ещё не проверено компиляцией и в реальной игре (п.6 plan.md) — главная
   оставшаяся техническая неопределённость.
3. `UIGlobals.PlayChatSoundEffect(uint)` — сигнатура подтверждена по исходнику, не блокер.
4. После применения сниппетов — удалить неиспользуемые файлы шаблона (см. выше) и собрать проект.
   Первым шагом (как предложено в ревью) — проверить только `IsChatInputActive()`/фокус с логом
   смены состояния, и только потом подключать звук.
5. Далее — тестирование по шагам plan.md п.6 (Enter/мышь, RU/EN, Escape, Alt+Tab, Direct Chat,
   длительный набор текста, Chat2 отдельно — у него своё поле ввода), и отдельно — Market Board и
   поле поиска `/xlplugins`, чтобы исключить ложные срабатывания на других текстовых полях.

## Также обсуждено (не требует правок кода)

Конфликты с другими плагинами оценены как маловероятные — план не использует hooks/детуры,
только чтение адона и штатный `Framework.Update`. Единственная добавленная защитная мера —
try/catch в `OnFrameworkUpdate` (включён в сниппет выше). Способы проверки на живых других
плагинах расписаны в истории чата, при необходимости — повторить тот анализ.

# Текущее состояние на 2026-12-04

Все сниппеты и правки, согласованные выше, применены к файлам проекта (не только записаны в
этот документ). Код не собирался — в среде, где это делалось, нет .NET SDK.

## Применено к файлам проекта

- `SamplePlugin/Plugin.cs` — заменён целиком на финальную версию сниппета выше (state machine,
  исправленный `IsChatInputActive()`, сброс состояния при потере фокуса, лимит на повторный лог
  ошибки).
- `SamplePlugin/NativeMethods.cs` — новый файл, финальная версия сниппета выше
  (`TryGetGameForegroundPrimaryLanguage`).
- `SamplePlugin/SamplePlugin.csproj` — обновлены поля манифеста (`Name`, `Punchline`,
  `Description`, `RepoUrl`, `Tags`) по сниппету выше; убран `ItemGroup` с
  `Content Include="..\Data\goat.png"`.
- Удалены файлы шаблона, не нужные прототипу без UI: `SamplePlugin/Configuration.cs`,
  `SamplePlugin/Windows/ConfigWindow.cs`, `SamplePlugin/Windows/MainWindow.cs`, `Data/goat.png`
  (и опустевшие папки `SamplePlugin/Windows`, `Data`).
- Неймспейс в обоих `.cs`-файлах переименован `SamplePlugin` → `RuEnChatCaller` (так же обновлены
  сниппеты в этом документе выше, чтобы не расходились с кодом). Проверено отдельным поиском по
  `SamplePlugin/*.cs` — других вхождений `SamplePlugin` как идентификатора не было.

## Явно НЕ сделано (осталось вне скоупа)

- Полное переименование проекта (имя файла/папки `SamplePlugin.csproj` → `RuEnChatCaller.csproj`,
  `.slnx`, `AssemblyName`/`RootNamespace`) — пользователь просил переименовать только неймспейс.
  `RootNamespace` по умолчанию остаётся `SamplePlugin` (берётся из имени `.csproj`), но на
  компиляцию не влияет, т.к. каждый файл объявляет `namespace` явно.
- Сборка проекта — не выполнена, нет .NET SDK в этой среде. Нужно собрать в Visual Studio/Rider.
- Тестирование в реальной игре по п.6 plan.md — не проводилось.

## Следующий шаг

Открыть `SamplePlugin.slnx` в IDE, собрать, затем проверить по п.6 plan.md — начиная с
`IsChatInputActive()`/фокуса с логом смены состояния (как и предлагалось раньше), и только потом
звук.
