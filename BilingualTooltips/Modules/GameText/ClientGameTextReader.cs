using System.Collections.Concurrent;
using Lumina.Excel;
using Lumina.Excel.Exceptions;
using Lumina.Text.ReadOnly;
using SheetLanguage = Lumina.Data.Language;

namespace BilingualTooltips.Modules.GameText;

internal static class ClientGameTextReader
{
    private static readonly ConcurrentDictionary<(Type RowType, SheetLanguage Language), Lazy<object?>> Sheets = [];

    public static BttLanguage CurrentLanguage => GetSheet<Lumina.Excel.Sheets.Item>(SheetLanguage.None)?.Language switch
    {
        SheetLanguage.Japanese => BttLanguage.Japanese,
        SheetLanguage.English => BttLanguage.English,
        SheetLanguage.German => BttLanguage.German,
        SheetLanguage.French => BttLanguage.French,
        SheetLanguage.ChineseSimplified => BttLanguage.SimplifiedChinese,
        SheetLanguage.TraditionalChinese => BttLanguage.TraditionalChinese,
        SheetLanguage.Korean => BttLanguage.Korean,
        _ => BttLanguage.Off,
    };

    public static bool TryRead<T>(uint rowId, BttLanguage language, Func<T, ReadOnlySeString> read, out string text)
        where T : struct, IExcelRow<T>
    {
        text = string.Empty;
        if (!TryGetRow<T>(rowId, language, out var row)) return false;
        text = read(row).ExtractText();
        return true;
    }

    private static bool TryGetRow<T>(uint rowId, BttLanguage language, out T row) where T : struct, IExcelRow<T>
    {
        row = default;
        var requested = ToSheetLanguage(language);
        if (requested == SheetLanguage.None) return false;
        var sheet = GetSheet<T>(requested);
        // lumina may fall back to the language-less sheet
        return sheet?.Language == requested && sheet.TryGetRow(rowId, out row);
    }

    // choose item sheet just for detection. need to check if there are actual rows as lumina returns empty sheet even the language isn't available
    public static bool HasLanguage(BttLanguage language)
    {
        var requested = ToSheetLanguage(language);
        return requested != SheetLanguage.None
            && GetSheet<Lumina.Excel.Sheets.Item>(requested) is { } sheet
            && sheet.Language == requested
            && sheet.Count > 0;
    }

    private static SheetLanguage ToSheetLanguage(BttLanguage language) => language switch
    {
        BttLanguage.Japanese => SheetLanguage.Japanese,
        BttLanguage.English => SheetLanguage.English,
        BttLanguage.German => SheetLanguage.German,
        BttLanguage.French => SheetLanguage.French,
        BttLanguage.SimplifiedChinese => SheetLanguage.ChineseSimplified,
        BttLanguage.TraditionalChinese => SheetLanguage.TraditionalChinese,
        BttLanguage.Korean => SheetLanguage.Korean,
        _ => SheetLanguage.None,
    };

    public static bool TryReadCurrent<T>(uint rowId, Func<T, ReadOnlySeString> read, out string text) where T : struct, IExcelRow<T>
    {
        text = string.Empty;
        if (!TryGetCurrentRow<T>(rowId, out var row)) return false;
        text = read(row).ExtractText();
        return true;
    }

    // the client's own language, ClientLanguage doesn't cover cn/tc/ko clients
    public static bool TryGetCurrentRow<T>(uint rowId, out T row) where T : struct, IExcelRow<T>
    {
        row = default;
        return GetSheet<T>(SheetLanguage.None)?.TryGetRow(rowId, out row) == true;
    }

    public static uint[] RowIds(string sheet)
    {
        try
        {
            return [.. Service.Data.Excel.GetSheet<RawRow>(null, sheet).Select(static row => row.RowId)];
        }
        catch (SheetNotFoundException)
        {
            return [];
        }
    }

    private static ExcelSheet<T>? GetSheet<T>(SheetLanguage language) where T : struct, IExcelRow<T> =>
        Sheets.GetOrAdd((typeof(T), language), static key => new Lazy<object?>(() =>
        {
            try
            {
                return Service.Data.Excel.GetSheet<T>(key.Language == SheetLanguage.None ? null : key.Language);
            }
            catch (Exception ex)
            {
                Service.Log.Debug(ex, $"[GameText] Client sheet unavailable: {typeof(T).Name}/{key.Language}");
                return null;
            }
        })).Value as ExcelSheet<T>;
}
