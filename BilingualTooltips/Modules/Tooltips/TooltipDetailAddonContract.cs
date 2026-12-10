namespace BilingualTooltips.Modules;

readonly record struct TooltipDetailAddonContract(
    string AddonName,
    uint NativeNameNodeId,
    uint NativeDescriptionNodeId,
    uint NativeDescriptionDividerNodeId)
{
    public static TooltipDetailAddonContract ItemDetail { get; } = new(
        AddonName: "ItemDetail",
        NativeNameNodeId: 33,
        NativeDescriptionNodeId: 42,
        NativeDescriptionDividerNodeId: 41);

    public static TooltipDetailAddonContract ActionDetail { get; } = new(
        AddonName: "ActionDetail",
        NativeNameNodeId: 5,
        NativeDescriptionNodeId: 19,
        NativeDescriptionDividerNodeId: 18);
}
