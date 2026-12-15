using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.ClientState.Keys;
using Miosuke.Configuration;

namespace BilingualTooltips.Configuration;

[Serializable]
public class BilingualTooltipsConfig : IMioConfig
{
    // internal
    // --------------------------------
    public const int CurrentVersion = 1;
    public int Version = CurrentVersion;
    public const int LookupHistoryLimitMin = 1;
    public const int LookupHistoryLimitMax = 9999;

    // general
    // --------------------------------
    public bool EnableTheme = true;
    public string CustomTheme = "";
    public string? GuideLanguage;

    // history
    // --------------------------------
    public bool LookupHistoryEnabled = true;
    public int LookupHistoryLimit = 2000;
    public BttLookupHistorySource LookupHistorySources = BttLookupHistorySource.All;
    public bool LookupHistoryHotkeyEnabled = false;
    public VirtualKey[] LookupHistoryHotkey = [VirtualKey.CONTROL, VirtualKey.MENU, VirtualKey.H];
    public bool LookupHistoryShowcaseEnabled = true;

    // search
    // --------------------------------
    public BttLanguage SearchSourceLanguage = BttLanguage.English;
    public BttLanguage SearchTargetLanguage = BttLanguage.Japanese;
    public bool SearchHotkeyEnabled = false;
    public VirtualKey[] SearchHotkey = [VirtualKey.CONTROL, VirtualKey.MENU, VirtualKey.S];

    // tooltips
    // --------------------------------
    public BttLanguage LanguageItemTooltipName = BttLanguage.Japanese;
    public BttLanguage LanguageItemTooltipDescription = BttLanguage.Japanese;
    public BttLanguage LanguageActionTooltipName = BttLanguage.Japanese;
    public BttLanguage LanguageActionTooltipDescription = BttLanguage.Japanese;

    public bool TooltipShortcutEnabled = false;
    public VirtualKey[] TooltipShortcutHotkey = [VirtualKey.CONTROL, VirtualKey.MENU, VirtualKey.T];

    public int TooltipRenderingScale = 0;
    public int ItemNameColourKey = 3;
    public int ItemDescriptionColourKey = 3;
    public int ActionNameColourKey = 3;
    public int ActionDescriptionColourKey = 3;
    public float OffsetItemNameNative = 4.5f;
    public float OffsetItemNameTranslation = 2.0f;
    public float OffsetActionNameNative = -0.5f;
    public float OffsetActionNameTranslation = -8.0f;
    public ushort TooltipNameMaxLineWidth = 300;
    public float TooltipDescriptionDividerGapBefore = 4.0f;
    public float TooltipDescriptionDividerGapAfter = 0.0f;

    // game ui
    // --------------------------------
    // GameUiName* is the duty finder, cosmic missions have their own below
    public BttLanguage GameUiNameLanguage = BttLanguage.Japanese;
    public int GameUiNameColourKey = 11;
    public float OffsetGameUiNameNative = -1.5f;
    public float OffsetGameUiNameTranslation = 7.0f;

    public BttLanguage CosmicMissionNameLanguage = BttLanguage.Japanese;
    public int CosmicMissionNameColourKey = 10;
    public float OffsetCosmicMissionNameNative = -1.5f;
    public float OffsetCosmicMissionNameTranslation = 22.5f;

    // resource package
    // --------------------------------
    public string PackageManifestUrl = "";

    // npc dialogue
    // --------------------------------
    public bool TalkDialogueEnabled = false;
    public BttLanguage TalkDialogueInputLanguage = BttLanguage.Auto;
    public BttLanguage TalkDialogueTargetLanguage = BttLanguage.Japanese;
    public bool TalkDialogueOverlayShowSourceText = false;
    public bool TalkDialogueOverlayShowMatchDetails = false;
    public bool TalkDialogueOverlayShowMatchWarnings = true;
    public bool TalkDialogueOverlayEnabled = true;
    public bool TalkDialogueOpenWindowAutomatically = true;
    public bool TalkDialogueCloseWindowAutomatically = true;
    public bool TalkDialogueOverlayShortcutEnabled = false;
    public VirtualKey[] TalkDialogueOverlayShortcutHotkey = [VirtualKey.CONTROL, VirtualKey.MENU, VirtualKey.D];

    public string TalkDialogueRenderProfileFirstName = "";
    public string TalkDialogueRenderProfileLastName = "";
    public BttDialogueGender TalkDialogueRenderProfileGender = BttDialogueGender.CurrentCharacter;

    public void Normalise()
    {
        TooltipDescriptionDividerGapBefore = NormaliseNonNegative(TooltipDescriptionDividerGapBefore);
        TooltipDescriptionDividerGapAfter = NormaliseNonNegative(TooltipDescriptionDividerGapAfter);
    }

    private static float NormaliseNonNegative(float value) =>
        float.IsFinite(value)
            ? MathF.Max(0f, value)
            : 0f;
}
