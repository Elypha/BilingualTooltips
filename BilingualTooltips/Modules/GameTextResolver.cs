using Dalamud.Game.Gui;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using BilingualTooltips.Modules.Actions;
using BilingualTooltips.Modules.GameText;

namespace BilingualTooltips.Modules;

public static class GameTextResolver
{
    public enum ContentType
    {
        Unknown = 0,
        Duty = 1,
        Roulette = 2,
        CosmicMission = 3,
    }

    public readonly record struct TooltipText(string Name, string Description);

    public readonly record struct ActionReference(DetailKind Kind, uint RowId);

    public readonly record struct ContentReference(ContentType Type, uint RowId);

    private sealed record ActionTooltipRule(
        Func<HoveredAction, uint> Id,
        ActionTextKind Source,
        Func<uint, BttLanguage, string?> Name,
        Func<uint, BttLanguage, string?> Description
    );

    private static readonly Dictionary<DetailKind, ActionTooltipRule> ActionRules = new()
    {
        [DetailKind.Action] = new(
            static action => action.ActionId,
            ActionTextKind.Action,
            static (id, language) => ReadClientText<Lumina.Excel.Sheets.Action>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<ActionTransient>(id, language, static row => row.Description)),
        [DetailKind.GeneralAction] = new(
            static action => action.BaseActionId,
            ActionTextKind.GeneralAction,
            static (id, language) => ReadClientText<GeneralAction>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<GeneralAction>(id, language, static row => row.Description)),
        [DetailKind.Trait] = new(
            static action => action.ActionId,
            ActionTextKind.Trait,
            static (id, language) => ReadClientText<Trait>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<TraitTransient>(id, language, static row => row.Description)),
        [DetailKind.MainCommand] = new(
            static action => action.ActionId,
            ActionTextKind.MainCommand,
            static (id, language) => ReadClientText<MainCommand>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<MainCommand>(id, language, static row => row.Description)),
        [DetailKind.Companion] = new(
            static action => action.ActionId,
            ActionTextKind.Companion,
            static (id, language) => ReadClientText<Companion>(id, language, static row => row.Singular),
            static (id, language) => ReadClientText<CompanionTransient>(id, language, static row => row.Description)),
        [DetailKind.Mount] = new(
            static action => action.ActionId,
            ActionTextKind.Mount,
            static (id, language) => ReadClientText<Mount>(id, language, static row => row.Singular),
            static (id, language) => ReadClientText<MountTransient>(id, language, static row => row.Description)),

        // DeepDungeon
        [DetailKind.DeepDungeonItem] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeonItem,
            static (id, language) => ReadClientText<DeepDungeonItem>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<DeepDungeonItem>(id, language, static row => row.Tooltip)),
        // extra deep-dungeon, Bozja/Zadnor, Eureka and Occult Crescent tooltip sources, pending test
        [DetailKind.DeepDungeonEquipment] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeonEquipment,
            static (id, language) => ReadClientText<DeepDungeonEquipment>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<DeepDungeonEquipment>(id, language, static row => row.Description)),
        [DetailKind.DeepDungeonEquipment2] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeonEquipment,
            static (id, language) => ReadClientText<DeepDungeonEquipment>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<DeepDungeonEquipment>(id, language, static row => row.Description)),
        [DetailKind.DeepDungeonMagicStone] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeonMagicStone,
            static (id, language) => ReadClientText<DeepDungeonMagicStone>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<DeepDungeonMagicStone>(id, language, static row => row.Tooltip)),
        [DetailKind.DeepDungeonDemiclone] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeonDemiclone,
            static (id, language) => ReadClientText<DeepDungeonDemiclone>(id, language, static row => row.TitleCase),
            static (id, language) => ReadClientText<DeepDungeonDemiclone>(id, language, static row => row.Description)),
        [DetailKind.DeepDungeon4GimmickEffect] = new(
            static action => action.ActionId,
            ActionTextKind.DeepDungeon4GimmickEffect,
            static (id, language) => ReadClientText<DeepDungeon4GimmickEffectTransient>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<DeepDungeon4GimmickEffectTransient>(id, language, static row => row.Description)),
        [DetailKind.MYCTemporaryItem] = new(
            static action => action.ActionId,
            ActionTextKind.MycTemporaryItem,
            static (id, language) => ReadClientText<Lumina.Excel.Sheets.Action>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<ActionTransient>(id, language, static row => row.Description)),
        [DetailKind.EurekaMagiaAction] = new(
            static action => action.ActionId,
            ActionTextKind.Action,
            static (id, language) => ReadClientText<Lumina.Excel.Sheets.Action>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<ActionTransient>(id, language, static row => row.Description)),
        [DetailKind.PhantomAction] = new(
            static action => action.ActionId,
            ActionTextKind.Action,
            static (id, language) => ReadClientText<Lumina.Excel.Sheets.Action>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<ActionTransient>(id, language, static row => row.Description)),
        [DetailKind.MKDTrait] = new(
            static action => action.ActionId,
            ActionTextKind.MkdTrait,
            static (id, language) => ReadClientText<MKDTrait>(id, language, static row => row.Name),
            static (id, language) => ReadClientText<MKDTrait>(id, language, static row => row.Description)),
    };

    // action and item tooltips
    // --------------------------------
    public static bool TryGetActionTooltip(HoveredAction action, BttLanguage language, out TooltipText text)
    {
        text = default;
        return TryGetActionReference(action, out var reference)
            && TryGetActionTooltip(reference, language, out text);
    }

    public static bool TryGetActionReference(HoveredAction action, out ActionReference reference)
    {
        reference = default;
        if (!ActionRules.TryGetValue(action.DetailKind, out var rule)) return false;

        var rowId = rule.Id(action);
        if (rowId == 0) return false;

        reference = new ActionReference(action.DetailKind, rowId);
        return true;
    }

    public static bool TryGetActionTooltip(ActionReference reference, BttLanguage language, out TooltipText text)
    {
        return TryGetActionTooltip(reference.RowId, reference.Kind, language, out text);
    }

    public static bool TryGetActionTooltip(uint id, DetailKind kind, BttLanguage language, out TooltipText text)
    {
        text = default;
        if (!ActionRules.TryGetValue(kind, out var rule)) return false;
        if (!BttLanguageExtensions.AllLanguages.Contains(language)) return false;
        if (kind == DetailKind.MYCTemporaryItem)
        {
            if (!TryGetMycActionId(id, language, out id)) return false;
            rule = ActionRules[DetailKind.Action];
        }
        if (kind == DetailKind.EurekaMagiaAction)
        {
            if (!TryGetEurekaMagiaActionId(id, language, out id)) return false;
            rule = ActionRules[DetailKind.Action];
        }

        var name = rule.Name(id, language);
        var description = rule.Description(id, language);
        if ((name == null || description == null) && BilingualTooltipsPlugin.P.ActionTextStoreProvider.TryGet(rule.Source, id, language, out var fallback))
        {
            name ??= fallback.Name;
            description ??= fallback.Description;
        }
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description)) return false;

        text = new TooltipText(name ?? string.Empty, description ?? string.Empty);
        return true;
    }

    public static bool TryGetItemTooltip(ulong id, BttLanguage language, out TooltipText text)
    {
        text = default;
        if (!BttLanguageExtensions.AllLanguages.Contains(language) || id > uint.MaxValue) return false;
        var rawItemId = (uint)id;
        // not ItemUtil.IsEventItem, it checks the local sheet and misses rows only in the package
        var eventItem = rawItemId >= (uint)ItemKind.EventItem;
        var itemId = eventItem ? rawItemId : ItemUtil.GetBaseId(rawItemId).ItemId;
        // event items only have Name in en/de/fr, others use Singular (same as ItemUtil.GetItemName)
        var hasName = eventItem
            ? ClientGameTextReader.TryRead<EventItem>(
                itemId,
                language,
                row => language is BttLanguage.English or BttLanguage.German or BttLanguage.French ? row.Name : row.Singular,
                out var name)
            : ClientGameTextReader.TryRead<Item>(itemId, language, static row => row.Name, out name);
        var hasDescription = eventItem
            ? ClientGameTextReader.TryRead<EventItemHelp>(itemId, language, static row => row.Description, out var description)
            : ClientGameTextReader.TryRead<Item>(itemId, language, static row => row.Description, out description);
        if ((!hasName || !hasDescription) && BilingualTooltipsPlugin.P.ItemTextStoreProvider.TryGet(itemId, language, out var fallback))
        {
            if (!hasName) name = fallback.Name ?? string.Empty;
            if (!hasDescription) description = fallback.Description ?? string.Empty;
        }
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description)) return false;

        text = new TooltipText(name, description);
        return true;
    }

    // content references
    // --------------------------------
    private static bool TryCreateContentReference(ContentType type, uint rowId, out ContentReference reference)
    {
        reference = default;
        if (type == ContentType.Unknown || rowId == 0) return false;

        reference = new ContentReference(type, rowId);
        return true;
    }

    public static unsafe bool TryGetSelectedContentReference(out ContentReference reference)
    {
        reference = default;

        var agent = AgentContentsFinder.Instance();
        if (agent == null) return false;

        var selectedDuty = agent->SelectedDuty;
        var type = selectedDuty.ContentType switch
        {
            ContentsType.Regular => ContentType.Duty,
            ContentsType.Roulette => ContentType.Roulette,
            _ => ContentType.Unknown,
        };

        return TryCreateContentReference(type, selectedDuty.Id, out reference);
    }

    public static bool TryGetContentFinderConditionReference(uint rowId, out ContentReference reference) =>
        TryCreateContentReference(ContentType.Duty, rowId, out reference);

    public static bool TryGetCosmicMissionReference(uint rowId, out ContentReference reference) =>
        TryCreateContentReference(ContentType.CosmicMission, rowId, out reference);

    public static bool TryGetContentName(ContentReference reference, BttLanguage language, out string translation)
    {
        translation = string.Empty;
        return TryGetContentName(reference.Type, reference.RowId, language, out translation);
    }

    private static bool TryGetContentName(ContentType type, uint rowId, BttLanguage language, out string translation)
    {
        translation = string.Empty;
        if (!BttLanguageExtensions.AllLanguages.Contains(language) || type is < ContentType.Duty or > ContentType.CosmicMission) return false;

        var name = type switch
        {
            ContentType.Duty => ReadClientText<ContentFinderCondition>(rowId, language, static row => row.Name),
            ContentType.Roulette => ReadClientText<ContentRoulette>(rowId, language, static row => row.Name),
            ContentType.CosmicMission => ReadClientText<WKSMissionUnit>(rowId, language, static row => row.Name),
            _ => null,
        };
        if (name == null && BilingualTooltipsPlugin.P.ContentTextStoreProvider.TryGet(new ContentReference(type, rowId), language, out var fallback)) name = fallback;
        translation = name ?? string.Empty;
        return !string.IsNullOrWhiteSpace(translation);
    }

    public static bool TryGetCurrentClientContentName(ContentReference reference, out string name)
    {
        name = string.Empty;
        var available = reference.Type switch
        {
            ContentType.Duty => ClientGameTextReader.TryReadCurrent<ContentFinderCondition>(reference.RowId, static row => row.Name, out name),
            ContentType.Roulette => ClientGameTextReader.TryReadCurrent<ContentRoulette>(reference.RowId, static row => row.Name, out name),
            ContentType.CosmicMission => ClientGameTextReader.TryReadCurrent<WKSMissionUnit>(reference.RowId, static row => row.Name, out name),
            _ => false,
        };
        return available && !string.IsNullOrWhiteSpace(name);
    }

    private static string? ReadClientText<T>(uint rowId, BttLanguage language, Func<T, ReadOnlySeString> read)
        where T : struct, IExcelRow<T> => ClientGameTextReader.TryRead(rowId, language, read, out var text) ? text : null;

    private static bool TryGetMycActionId(uint rowId, BttLanguage language, out uint actionId)
    {
        if (ClientGameTextReader.TryGetInvariantRow<MYCTemporaryItem>(rowId, out var temporaryItem))
        {
            actionId = temporaryItem.Action.RowId;
            return actionId != 0;
        }

        var provider = BilingualTooltipsPlugin.P.ActionTextStoreProvider;
        if (provider.TryGet(ActionTextKind.MycTemporaryItem, rowId, language, out var mapping))
        {
            actionId = mapping.MappedAction;
            return actionId != 0;
        }

        actionId = rowId;
        return ClientGameTextReader.TryGetRow<Lumina.Excel.Sheets.Action>(rowId, language, out _)
            || (provider.TryGet(ActionTextKind.Action, rowId, language, out var action) && action.Name != null);
    }

    // eureka is old enough that every client has the sheet, so no package mapping like myc
    private static bool TryGetEurekaMagiaActionId(uint rowId, BttLanguage language, out uint actionId)
    {
        if (ClientGameTextReader.TryGetInvariantRow<EurekaMagiaAction>(rowId, out var magiaAction))
        {
            actionId = magiaAction.Action.RowId;
            return actionId != 0;
        }

        actionId = rowId;
        return ClientGameTextReader.TryGetRow<Lumina.Excel.Sheets.Action>(rowId, language, out _)
            || (BilingualTooltipsPlugin.P.ActionTextStoreProvider.TryGet(ActionTextKind.Action, rowId, language, out var action) && action.Name != null);
    }
}
