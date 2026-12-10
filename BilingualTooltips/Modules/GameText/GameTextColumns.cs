using Dalamud.Game.Gui;
using Dalamud.Utility;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.GameText;

internal sealed record GameTextColumn(
    string Sheet,
    string Field,
    Func<uint, uint?> Row,
    Func<uint, BttLanguage, string?> ReadClient);

internal static class GameTextColumns
{
    public const string Name = "Name";
    public const string Description = "Description";

    private static readonly GameTextColumn[] All =
    [
        .. ItemColumns(false),
        .. ItemColumns(true),
        .. ActionColumns(DetailKind.Action),
        .. ActionColumns(DetailKind.GeneralAction),
        .. ActionColumns(DetailKind.Trait),
        .. ActionColumns(DetailKind.MainCommand),
        .. ActionColumns(DetailKind.Companion),
        .. ActionColumns(DetailKind.Mount),
        .. ActionColumns(DetailKind.DeepDungeonItem),
        .. ActionColumns(DetailKind.DeepDungeonEquipment),
        .. ActionColumns(DetailKind.DeepDungeonMagicStone),
        .. ActionColumns(DetailKind.DeepDungeonDemiclone),
        .. ActionColumns(DetailKind.DeepDungeon4GimmickEffect),
        .. ActionColumns(DetailKind.MKDTrait),
        ContentColumn(GameTextResolver.ContentType.Duty),
        ContentColumn(GameTextResolver.ContentType.Roulette),
        ContentColumn(GameTextResolver.ContentType.CosmicMission),
        SheetColumn<Stain>("Stain", Name, static row => row.Name),
    ];

    private static readonly Dictionary<(string Sheet, string Field), GameTextColumn> Columns =
        All.ToDictionary(static column => (column.Sheet, column.Field));

    public static string[] Sheets { get; } = All.Select(static column => column.Sheet).Distinct().ToArray();

    public static bool TryGet(string sheet, string field, out GameTextColumn column) => Columns.TryGetValue((sheet, field), out column!);

    public static bool HasSheet(string sheet) => Sheets.Contains(sheet);

    private static GameTextColumn[] ItemColumns(bool eventItem)
    {
        var sheet = GameTextResolver.ItemSheet(eventItem);
        return
        [
            new(sheet, Name, id => ItemRow(id, eventItem), (id, language) => GameTextResolver.ReadClientItemName(id, eventItem, language)),
            new(sheet, Description, id => ItemRow(id, eventItem), (id, language) => GameTextResolver.ReadClientItemDescription(id, eventItem, language)),
        ];
    }

    // hq and collectable ids go to the base item, event items have their own sheet
    private static uint? ItemRow(uint id, bool eventItem)
    {
        if (id >= (uint)ItemKind.EventItem != eventItem) return null;
        return eventItem ? id : ItemUtil.GetBaseId(id).ItemId;
    }

    private static GameTextColumn[] ActionColumns(DetailKind kind)
    {
        var rule = GameTextResolver.ActionRules[kind];
        return
        [
            new(rule.Sheet, Name, static id => id, rule.Name),
            new(rule.Sheet, Description, static id => id, rule.Description),
        ];
    }

    private static GameTextColumn ContentColumn(GameTextResolver.ContentType type) => new(
        GameTextResolver.ContentSheet(type),
        Name,
        static id => id,
        (id, language) => GameTextResolver.ReadClientContentName(type, id, language));

    private static GameTextColumn SheetColumn<T>(string sheet, string field, Func<T, ReadOnlySeString> read)
        where T : struct, IExcelRow<T> => new(
        sheet,
        field,
        static id => id,
        (id, language) => ClientGameTextReader.TryRead(id, language, read, out var text) ? text : null);
}
