using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.GameText;
using Dalamud.Game.Addon.Lifecycle;
using Miosuke.UserActions;

namespace BilingualTooltips.Modules;

enum TooltipDetailAddon
{
    ItemDetail,
    ActionDetail,
}

public sealed class TooltipHandler : IDisposable
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly TooltipDetailController _itemDetailController;
    private readonly TooltipDetailController _actionDetailController;

    public TooltipHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _itemDetailController = new TooltipDetailController(
            TooltipDetailAddonContract.ItemDetail,
            ShouldShowTranslations,
            ResolveItemDetailContent,
            GetItemDetailAppearance,
            RecordLookup);
        _actionDetailController = new TooltipDetailController(
            TooltipDetailAddonContract.ActionDetail,
            ShouldShowTranslations,
            ResolveActionDetailContent,
            GetActionDetailAppearance,
            RecordLookup);
    }

    public void StartHook()
    {
        Register(_itemDetailController);
        Register(_actionDetailController);
    }

    public void Dispose()
    {
        Unregister(_itemDetailController);
        Unregister(_actionDetailController);
        ReleaseAllCurrent();
    }

    internal void ReleaseCurrent(TooltipDetailAddon addon, TooltipDetailParts parts = TooltipDetailParts.All)
    {
        ControllerFor(addon).ReleaseCurrent(parts);
    }

    internal void ReleaseAllCurrent()
    {
        _itemDetailController.ReleaseCurrent();
        _actionDetailController.ReleaseCurrent();
    }

    private TooltipDetailController ControllerFor(TooltipDetailAddon addon) => addon switch
    {
        TooltipDetailAddon.ItemDetail => _itemDetailController,
        TooltipDetailAddon.ActionDetail => _actionDetailController,
        _ => throw new ArgumentOutOfRangeException(nameof(addon), addon, null),
    };

    private static void Register(TooltipDetailController controller)
    {
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreRequestedUpdate, controller.AddonName, controller.PreRequestedUpdateHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PostRequestedUpdate, controller.AddonName, controller.PostRequestedUpdateHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, controller.AddonName, controller.CleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, controller.AddonName, controller.CleanupHandler);
    }

    private static void Unregister(TooltipDetailController controller)
    {
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreRequestedUpdate, controller.AddonName, controller.PreRequestedUpdateHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PostRequestedUpdate, controller.AddonName, controller.PostRequestedUpdateHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, controller.AddonName, controller.CleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, controller.AddonName, controller.CleanupHandler);
    }

    private bool ShouldShowTranslations() =>
        !_plugin.Config.TooltipShortcutEnabled
        || Hotkey.IsActive(_plugin.Config.TooltipShortcutHotkey);

    private TooltipDetailContent? ResolveItemDetailContent()
    {
        var nameLanguage = _plugin.Config.LanguageItemTooltipName;
        var descriptionLanguage = _plugin.Config.LanguageItemTooltipDescription;
        if (nameLanguage == BttLanguage.Off && descriptionLanguage == BttLanguage.Off) return null;

        var itemId = Service.GameGui.HoveredItem;
        if (itemId == 0) return null;

        var name = nameLanguage != BttLanguage.Off
            && GameTextResolver.TryGetItemTooltip(itemId, nameLanguage, out var nameText)
                ? nameText.Name
                : string.Empty;
        var description = descriptionLanguage != BttLanguage.Off
            && GameTextResolver.TryGetItemTooltip(itemId, descriptionLanguage, out var descriptionText)
                ? descriptionText.Description
                : string.Empty;

        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description)) return null;
        return new TooltipDetailContent(BttLookupKey.Item(itemId), name, description);
    }

    private TooltipDetailContent? ResolveActionDetailContent()
    {
        var nameLanguage = _plugin.Config.LanguageActionTooltipName;
        var descriptionLanguage = _plugin.Config.LanguageActionTooltipDescription;
        if (nameLanguage == BttLanguage.Off && descriptionLanguage == BttLanguage.Off) return null;

        if (!GameTextResolver.TryGetActionReference(Service.GameGui.HoveredAction, out var reference)) return null;

        var name = nameLanguage != BttLanguage.Off
            && GameTextResolver.TryGetActionTooltip(reference, nameLanguage, out var nameText)
                ? nameText.Name
                : string.Empty;
        var description = descriptionLanguage != BttLanguage.Off
            && GameTextResolver.TryGetActionTooltip(reference, descriptionLanguage, out var descriptionText)
                ? descriptionText.Description
                : string.Empty;

        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description)) return null;
        return new TooltipDetailContent(BttLookupKey.Action(reference), name, description);
    }

    private TooltipDetailAppearance GetItemDetailAppearance() => new(
        NameColourKey: (ushort)_plugin.Config.ItemNameColourKey,
        DescriptionColourKey: (ushort)_plugin.Config.ItemDescriptionColourKey,
        NameTranslationOffset: _plugin.Config.OffsetItemNameTranslation,
        NativeNameOffset: _plugin.Config.OffsetItemNameNative,
        NameMaxLineWidth: _plugin.Config.TooltipNameMaxLineWidth,
        DescriptionDividerGapBefore: _plugin.Config.TooltipDescriptionDividerGapBefore,
        DescriptionDividerGapAfter: _plugin.Config.TooltipDescriptionDividerGapAfter);

    private TooltipDetailAppearance GetActionDetailAppearance() => new(
        NameColourKey: (ushort)_plugin.Config.ActionNameColourKey,
        DescriptionColourKey: (ushort)_plugin.Config.ActionDescriptionColourKey,
        NameTranslationOffset: _plugin.Config.OffsetActionNameTranslation,
        NativeNameOffset: _plugin.Config.OffsetActionNameNative,
        NameMaxLineWidth: _plugin.Config.TooltipNameMaxLineWidth,
        DescriptionDividerGapBefore: _plugin.Config.TooltipDescriptionDividerGapBefore,
        DescriptionDividerGapAfter: _plugin.Config.TooltipDescriptionDividerGapAfter);

    private void RecordLookup(BttLookupKey key) => _plugin.RecordLookup(key, DisplayName(key));

    private static string DisplayName(BttLookupKey key)
    {
        var language = ClientGameTextReader.CurrentLanguage;
        var name = key.TryGetItem(out var itemId) && GameTextResolver.TryGetItemTooltip(itemId, language, out var itemText) ? itemText.Name
            : key.TryGetAction(out var action) && GameTextResolver.TryGetActionTooltip(action, language, out var actionText) ? actionText.Name
            : string.Empty;
        return string.IsNullOrWhiteSpace(name) ? BttLookupDisplay.DisplayId(key) : name;
    }
}
