using FFXIVClientStructs.FFXIV.Component.GUI;

namespace BilingualTooltips.Modules;

readonly record struct GameUiNameContract(
    string AddonName,
    uint NativeNameNodeId,
    ushort? TranslationWidth,
    ushort TranslationHeight,
    AlignmentType? TranslationAlignment)
{
    public static GameUiNameContract JournalDetail { get; } = new(
        AddonName: "JournalDetail",
        NativeNameNodeId: 38,
        TranslationWidth: 340,
        TranslationHeight: 50,
        TranslationAlignment: AlignmentType.Center);

    public static GameUiNameContract ContentsFinderConfirm { get; } = new(
        AddonName: "ContentsFinderConfirm",
        NativeNameNodeId: 49,
        TranslationWidth: 318,
        TranslationHeight: 44,
        TranslationAlignment: AlignmentType.Center);

    // width and alignment follow the native name node
    public static GameUiNameContract CosmicMission { get; } = new(
        AddonName: "WKSMission",
        NativeNameNodeId: 43,
        TranslationWidth: null,
        TranslationHeight: 44,
        TranslationAlignment: null);
}
