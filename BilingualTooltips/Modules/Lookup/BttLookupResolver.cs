using BilingualTooltips.Modules.Dialogue;
using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Lookup;

public sealed class BttLookupResolver
{
    public const string HistoryConsumer = "lookup-history";
    public const string ShowcaseConsumer = "history-showcase";
    private static readonly DialogueShardRequirement DialogueRequirement = DialogueShardRequirement.ForLookupHistory();
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly Dictionary<string, BttLookupKind> _consumers = new(StringComparer.Ordinal);

    public BttLookupResolver(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    public BttLookupResolvedItem Resolve(BttLookupKey key) => key.Kind switch
    {
        BttLookupKind.Item => ResolveItem(key),
        BttLookupKind.Action => ResolveAction(key),
        BttLookupKind.Content => ResolveContent(key),
        BttLookupKind.NpcDialogue => ResolveNpcDialogue(key),
        _ => BttLookupDisplay.Unavailable(key, BttLookupDisplay.UnsupportedLookupKindMessage),
    };

    public void SetRequirement(string consumer, BttLookupKind kind)
    {
        if (_consumers.TryGetValue(consumer, out var current) && current == kind) return;
        _consumers[consumer] = kind;
        if (kind == BttLookupKind.NpcDialogue)
        {
            _plugin.GameTextStoreProvider.ClearRequirement(consumer);
            _plugin.DialogueStoreProvider.SetRequirement(consumer, DialogueRequirement);
            return;
        }

        _plugin.GameTextStoreProvider.SetRequirement(consumer, BttLanguageExtensions.AllLanguages);
        _plugin.DialogueStoreProvider.ClearRequirement(consumer);
    }

    public void ClearRequirement(string consumer)
    {
        if (!_consumers.Remove(consumer)) return;
        _plugin.GameTextStoreProvider.ClearRequirement(consumer);
        _plugin.DialogueStoreProvider.ClearRequirement(consumer);
    }

    public int Generation(BttLookupKind kind) => kind == BttLookupKind.NpcDialogue
        ? _plugin.DialogueStoreProvider.Generation
        : _plugin.GameTextStoreProvider.Generation;

    private BttLookupResolvedItem ResolveItem(BttLookupKey key)
    {
        if (!key.TryGetItem(out var itemId))
            return BttLookupDisplay.Unavailable(key, BttLookupDisplay.InvalidItemKeyMessage);

        var lines = BttLanguageExtensions.AllLanguages
            .Select(language =>
                ResolveGameTextLine(language, () => GameTextResolver.TryGetItemTooltip(itemId, language, out var text)
                    ? text
                    : null))
            .ToArray();

        return new BttLookupResolvedItem(
            key,
            BttLookupDisplay.KindLabel(key),
            BttLookupDisplay.BestTitle(lines, BttLookupDisplay.FallbackTitle(key), ClientGameTextReader.CurrentLanguage),
            BttLookupDisplay.DisplayId(key),
            lines);
    }

    private BttLookupResolvedItem ResolveAction(BttLookupKey key)
    {
        if (!key.TryGetAction(out var action))
            return BttLookupDisplay.Unavailable(key, BttLookupDisplay.InvalidActionKeyMessage);

        var lines = BttLanguageExtensions.AllLanguages
            .Select(language =>
                ResolveGameTextLine(language, () => GameTextResolver.TryGetActionTooltip(action, language, out var text)
                    ? text
                    : null))
            .ToArray();
        return new BttLookupResolvedItem(
            key,
            BttLookupDisplay.KindLabel(key),
            BttLookupDisplay.BestTitle(lines, BttLookupDisplay.FallbackTitle(key), ClientGameTextReader.CurrentLanguage),
            BttLookupDisplay.DisplayId(key),
            lines);
    }

    private BttLookupResolvedLine ResolveGameTextLine(
        BttLanguage language,
        Func<GameTextResolver.TooltipText?> resolve)
    {
        try
        {
            var text = resolve();
            if (text == null)
                return UnavailableGameTextLine(language);

            var body = BttLookupDisplay.JoinNameAndDescription(text.Value.Name, text.Value.Description);
            return string.IsNullOrWhiteSpace(body)
                ? UnavailableGameTextLine(language)
                : new BttLookupResolvedLine(language, body, true);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, $"[Lookup] Failed to read game text in {language.ToPackageCode()}");
            return new BttLookupResolvedLine(language, BttLookupDisplay.FailedToReadLanguageMessage, false);
        }
    }

    private BttLookupResolvedLine UnavailableGameTextLine(BttLanguage language)
    {
        var message = _plugin.GameTextStoreProvider.GetState(language) switch
        {
            PackageDataState.Loading => BttLookupDisplay.GameTextDataLoadingMessage,
            PackageDataState.PackageMissing => BttLookupDisplay.NoGameTextPackageMessage,
            PackageDataState.Failed => BttLookupDisplay.GameTextDataFailedMessage,
            _ => BttLookupDisplay.NoTextInLanguageMessage,
        };
        return new BttLookupResolvedLine(language, message, false);
    }

    private BttLookupResolvedItem ResolveContent(BttLookupKey key)
    {
        if (!key.TryGetContent(out var content))
            return BttLookupDisplay.Unavailable(key, BttLookupDisplay.InvalidContentKeyMessage);

        var lines = BttLanguageExtensions.AllLanguages
            .Select(language => ResolveGameTextLine(language, () => GameTextResolver.TryGetContentName(content, language, out var name)
                ? new GameTextResolver.TooltipText(name, string.Empty)
                : null))
            .ToArray();

        return new BttLookupResolvedItem(
            key,
            BttLookupDisplay.KindLabel(key),
            BttLookupDisplay.BestTitle(lines, BttLookupDisplay.FallbackTitle(key), ClientGameTextReader.CurrentLanguage),
            BttLookupDisplay.DisplayId(key),
            lines);
    }

    private BttLookupResolvedItem ResolveNpcDialogue(BttLookupKey key)
    {
        if (!key.TryGetNpcDialogue(out var dialogueKey))
            return BttLookupDisplay.Unavailable(key, BttLookupDisplay.InvalidNpcDialogueKeyMessage);

        var profile = DialogueRenderProfile.Current(_plugin.Config);
        var lines = BttLanguageExtensions.AllLanguages
            .Select(language => ResolveNpcDialogueLine(dialogueKey, language, profile))
            .ToArray();

        return new BttLookupResolvedItem(
            key,
            BttLookupDisplay.KindLabel(key),
            BttLookupDisplay.BestTitle(lines, BttLookupDisplay.FallbackTitle(key), ClientGameTextReader.CurrentLanguage),
            dialogueKey,
            lines);
    }

    private BttLookupResolvedLine ResolveNpcDialogueLine(
        string key,
        BttLanguage language,
        DialogueRenderProfile profile)
    {
        try
        {
            if (!_plugin.DialogueStoreProvider.TryGetStore(DialogueRequirement, out var store))
            {
                var message = _plugin.DialogueStoreProvider.IsPreparing
                    ? BttLookupDisplay.DialogueDataLoadingMessage
                    : BttLookupDisplay.NoDialogueDataMessage;
                return new BttLookupResolvedLine(language, message, false);
            }

            return store.TryGetEntryText(key, language, profile, out var text)
                ? new BttLookupResolvedLine(language, text.Trim(), true)
                : new BttLookupResolvedLine(language, BttLookupDisplay.NoTextInLanguageMessage, false);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, $"[Lookup] Failed to read dialogue {key} in {language.ToPackageCode()}");
            return new BttLookupResolvedLine(language, BttLookupDisplay.FailedToReadLanguageMessage, false);
        }
    }
}
