# IPC

Game text in any of seven languages, whichever client the player is on. You give a sheet, row ID, field and language. Languages the client has are read from the client, the others come from the BilingualTooltips resource package.

The Chinese, Korean and Traditional Chinese clients only have their own language, so on those this is where English or Japanese names come from. On the global client it reads ja/en/de/fr from the client and adds zh-Hans, zh-Hant and ko. Either way it's the same call.

```csharp
var initialized = pi.GetIpcSubscriber<object>("BilingualTooltips.Initialized");
var disposed = pi.GetIpcSubscriber<object>("BilingualTooltips.Disposed");
var changed = pi.GetIpcSubscriber<string[], string[], object>("BilingualTooltips.GameTextChanged");
var request = pi.GetIpcSubscriber<string, string, string[], object>("BilingualTooltips.RequestGameText");
var release = pi.GetIpcSubscriber<string, object>("BilingualTooltips.ReleaseGameText");
var state = pi.GetIpcSubscriber<string, string, string, string>("BilingualTooltips.GetGameTextState");
var text = pi.GetIpcSubscriber<string, uint, string, string, string?>("BilingualTooltips.GetGameText");
var texts = pi.GetIpcSubscriber<string, uint[], string, string, string?[]?>("BilingualTooltips.GetGameTexts");

string?[]? names = null;

// also sent after a reload, requests don't survive it
initialized.Subscribe(Connect);
disposed.Subscribe(() => names = null);
changed.Subscribe((sheets, languages) => Refresh());
Connect();

void Connect()
{
    try
    {
        request.InvokeAction("MyPlugin", "Item", ["en"]);
        Refresh();
    }
    catch (IpcNotReadyError)
    {
        // not loaded yet, Initialized comes later
    }
}

void Refresh()
{
    if (state.InvokeFunc("Item", "Name", "en") != "Ready") return;
    names = texts.InvokeFunc("Item", itemIds, "Name", "en");
}
```

## Notes

- Use these generic types exactly. On a mismatch Dalamud converts through JSON instead of throwing.
- `consumer` is your InternalName. A request replaces your last one for that sheet, an empty array drops it, and `ReleaseGameText` drops all of yours. They also go when your plugin unloads.
- Request every language you read. For a language the client has, the request does nothing and the state is always `Ready`.
- A request can make BilingualTooltips open its Resources tab, when the player's resource package is missing or outdated.
- States are `Ready`, `Loading`, `NotRequested`, `Unavailable` (no package, failed to load, or the package is too old for this field) and `Unsupported`. Treat anything else as not available.
- `null` is no text right now, `""` is an empty text. `GetGameTexts` gives one entry per row ID, in order.
- Calls work from any thread and don't throw. Messages come on the framework thread. Don't throw from a handler, Dalamud stops delivering that message to the subscribers after yours.
- Names, types and the behaviour here won't change. New versions only add sheets, fields, languages, states and calls.

## Sheets

Languages: `ja`, `en`, `de`, `fr`, `zh-Hans`, `zh-Hant`, `ko`.

`Name` and `Description`: `Item`, `EventItem`, `Action`, `GeneralAction`, `Trait`, `MainCommand`, `Companion`, `Mount`, `DeepDungeonItem`, `DeepDungeonEquipment`, `DeepDungeonMagicStone`, `DeepDungeonDemiclone`, `DeepDungeon4GimmickEffect`, `MKDTrait`.

`Name` only: `ContentFinderCondition`, `ContentRoulette`, `WKSMissionUnit`, `Stain`.

`Item` also takes HQ and collectable IDs. Event item IDs belong to `EventItem`. The text is the game's own, flattened to plain text, so casing follows the source column: the English `Mount` name is "company chocobo".
