using System.IO;
using BilingualTooltips.Modules.Dialogue;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Ipc;
using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.Package;
using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private static readonly Vector4 PackageProgressFillColour = Ui.HslaToDecimal(216, 0.86, 0.71, 0.55);
    private static readonly Vector4 UpdateButtonColour = Ui.HslaToDecimal(45, 0.65, 0.45, 0.40);
    private static readonly Vector4 UpdateButtonHoveredColour = Ui.HslaToDecimal(45, 0.65, 0.50, 0.55);
    private static readonly Vector4 UpdateButtonActiveColour = Ui.HslaToDecimal(45, 0.65, 0.55, 0.70);

    private void DrawResourcesTab(float padding)
    {
        var suffix = $"###{Name}[Resources]";
        var handler = _plugin.PackageHandler;
        var installed = handler.Installed;
        var remote = handler.Remote;

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.4f * padding * ImGui.GetTextLineHeight()));
        ImGui.TextColored(Ui.ColourCyan, "Resource package");
        ImGuiComponents.HelpMarker(
            "Used by NPC dialogue, and by tooltips, names, lookup and other plugins for languages your client doesn't have.");
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.2f * ImGui.GetTextLineHeight()));
        DrawPackagePanel(suffix, handler, installed, remote);
        DrawLoadedData();
        DrawPackageAdvanced(suffix, handler, remote);
    }

    // panel
    // --------------------------------
    private static void DrawPackagePanel(string suffix, PackageHandler handler, PackageInfo? installed, PackageInfo? remote)
    {
        const float paddingX = 6f;
        const float paddingY = 6f;
        const float bottomSpacer = 6f;
        const float rounding = 5f;
        var style = ImGui.GetStyle();
        var summaryHeight = ImGui.GetTextLineHeightWithSpacing() * 5;
        var statusHeight = ImGui.GetTextLineHeight()
            + (ImGui.GetFrameHeight() * 2)
            + (style.ItemSpacing.Y * 3)
            + bottomSpacer;
        var separatorHeight = style.ItemSpacing.Y * 2;
        var panelHeight = (paddingY * 2) + summaryHeight + separatorHeight + statusHeight;

        using var styles = ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, rounding)
            .Push(ImGuiStyleVar.WindowPadding, new Vector2(paddingX, paddingY));
        using var colours = ImRaii.PushColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f))
            .Push(ImGuiCol.Border, new Vector4(1f, 1f, 1f, 0.18f));
        using var panel = ImRaii.Child(
            $"##{suffix}PackagePanel",
            new Vector2(-1, panelHeight),
            true,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!panel) return;

        DrawPackageSummaryTable(installed, remote);
        DrawSubtleSeparator();
        DrawPackageStatus(suffix, handler, installed, remote);
    }

    private static void DrawSubtleSeparator()
    {
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var y = start.Y + ImGui.GetStyle().ItemSpacing.Y;
        ImGui.GetWindowDrawList().AddLine(
            new Vector2(start.X, y),
            new Vector2(start.X + width, y),
            ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.12f)));
        ImGui.Dummy(new Vector2(width, ImGui.GetStyle().ItemSpacing.Y * 2));
    }

    private static void DrawPackageStatus(string suffix, PackageHandler handler, PackageInfo? installed, PackageInfo? remote)
    {
        var (statusTitle, statusDetail, statusColour) = GetPackageStatus(handler, installed, remote);
        var busy = handler.IsBusy;
        var progressText = "Idle";
        var progressFraction = 0f;
        var progress = handler.Progress;
        if (busy)
        {
            progressFraction = progress.Fraction;
            progressText = progress.TotalBytes is > 0
                ? $"{progress.Status}: {FormatBytes(progress.BytesDownloaded)} / {FormatBytes(progress.TotalBytes.Value)}"
                : DisplayOrDash(progress.Status);
        }

        const float textInset = 4f;
        var contentStartX = ImGui.GetCursorPosX();
        ImGui.SetCursorPosX(contentStartX + textInset);
        ImGui.TextColored(statusColour, statusTitle);
        ImGui.SameLine(contentStartX + 140);
        ImGui.TextWrapped(statusDetail);

        DrawPackageProgress(progressFraction, progressText, textInset);

        ImGui.SetCursorPosX(contentStartX);
        DrawFixedActionButton($"Check for updates{suffix}CheckUpdates", new Vector2(150, 0), !busy, handler.Check);
        ImGui.SameLine();
        var highlight = handler.UpdateNeeded;
        using (ImRaii.PushColor(ImGuiCol.Button, UpdateButtonColour, highlight)
                   .Push(ImGuiCol.ButtonHovered, UpdateButtonHoveredColour, highlight)
                   .Push(ImGuiCol.ButtonActive, UpdateButtonActiveColour, highlight))
        {
            DrawFixedActionButton($"Update data{suffix}UpdateData", new Vector2(120, 0), !busy, handler.Install);
        }

        ImGui.SameLine();
        DrawFixedActionButton($"Cancel{suffix}Cancel", new Vector2(90, 0), busy, handler.Cancel);

        const float bottomSpacer = 6f;
        ImGui.Dummy(new Vector2(1f, bottomSpacer));
    }

    private static void DrawPackageProgress(float fraction, string text, float textInset)
    {
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        var drawList = ImGui.GetWindowDrawList();
        var rounding = MathF.Min(4f, size.Y / 2f);
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.09f)), rounding);
        if (fraction > 0)
        {
            var fillMax = new Vector2(min.X + (size.X * Math.Clamp(fraction, 0f, 1f)), max.Y);
            drawList.AddRectFilled(min, fillMax, ImGui.GetColorU32(PackageProgressFillColour), rounding);
        }

        drawList.AddText(
            new Vector2(min.X + textInset, min.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2f)),
            ImGui.GetColorU32(Ui.ColourWhite),
            text);
        ImGui.Dummy(size);
    }

    private static (string Title, string Detail, Vector4 Colour) GetPackageStatus(
        PackageHandler handler,
        PackageInfo? installed,
        PackageInfo? remote)
    {
        var operation = handler.Operation;
        if (!string.IsNullOrEmpty(operation))
            return (operation, DisplayOrDash(handler.Progress.Status), Ui.ColourCyan);

        var failure = handler.Failure;
        if (!string.IsNullOrEmpty(failure))
            return ("Attention needed", failure, ImGuiColors.DalamudRed);

        if (installed == null)
            return ("Not installed", "Install the resource package for NPC dialogue and game text missing from your client.", Ui.ColourYellow);

        if (handler.UpdateNeeded && remote != null)
            return ("Update available", $"Installed build {installed.BuildNumber}; latest build {remote.BuildNumber}.", Ui.ColourYellow);

        return remote == null
            ? ("Installed", "Check for updates to see if there's a newer package.", Ui.ColourWhiteDim)
            : ("Up to date", "The latest package is installed.", Ui.ColourCyan);
    }

    private static void DrawFixedActionButton(string label, Vector2 size, bool enabled, Action action)
    {
        if (!enabled) ImGui.BeginDisabled();
        if (ImGui.Button(label, size)) action();
        if (!enabled) ImGui.EndDisabled();
    }

    private static void DrawPackageSummaryTable(PackageInfo? installed, PackageInfo? remote)
    {
        if (!ImGui.BeginTable(
                "##BTTPackageSummary",
                2,
                ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.PadOuterX))
        {
            return;
        }

        ImGui.TableSetupColumn("Installed");
        ImGui.TableSetupColumn("Available");
        ImGui.TableHeadersRow();
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        if (installed == null) ImGui.TextColored(Ui.ColourYellow, "Not installed");
        else DrawPackageSummary(installed);
        ImGui.TableNextColumn();
        if (remote == null) ImGui.TextColored(Ui.ColourWhiteDim, "Not checked");
        else DrawPackageSummary(remote);
        ImGui.EndTable();
    }

    private static void DrawPackageSummary(PackageInfo info)
    {
        DrawSummaryLine("Build", info.BuildNumber.ToString());
        DrawSummaryLine("Game data", DisplayOrDash(info.GameVersion));
        DrawSummaryLine("Entries", $"{info.EntryCount:N0}");
    }

    private static void DrawSummaryLine(string label, string value)
    {
        ImGui.TextColored(Ui.ColourWhiteDim, label);
        ImGui.SameLine(95);
        ImGui.TextWrapped(value);
    }

    // loaded data
    // --------------------------------
    private void DrawLoadedData()
    {
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.5f * ImGui.GetTextLineHeight()));
        ImGui.TextColored(Ui.ColourCyan, "Loaded data");
        ImGuiComponents.HelpMarker(
            "Package data in memory right now and what uses it. Languages your client has are read from the client and aren't listed.");

        var rows = CollectLoadedData();
        if (rows.Count == 0)
        {
            ImGui.TextColored(Ui.ColourWhiteDim, "Nothing is loaded from the package.");
            return;
        }

        using var table = ImRaii.Table(
            "##BTTLoadedData",
            4,
            ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.RowBg);
        if (!table) return;

        ImGui.TableSetupColumn("Data", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Language", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Used by", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        foreach (var row in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Data);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Language?.DisplayName() ?? "-");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.State);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(string.Join(", ", row.UsedBy.Select(ConsumerName)));
        }
    }

    private List<LoadedData> CollectLoadedData() =>
        [.. _plugin.DialogueStoreProvider.Loaded(), .. _plugin.GameTextStoreProvider.Loaded()];

    private static string ConsumerName(string consumer) => consumer switch
    {
        DialogueStoreProvider.TalkRuntimeConsumer => "NPC dialogue",
        GameTextStoreProvider.ItemsConsumer => "Item tooltips",
        GameTextStoreProvider.ActionsConsumer => "Action tooltips",
        GameTextStoreProvider.NamesConsumer => "Game UI names",
        BttLookupResolver.HistoryConsumer => "Lookup history",
        BttLookupResolver.ShowcaseConsumer => "History showcase",
        _ when consumer.StartsWith(GameTextIpc.ConsumerPrefix, StringComparison.Ordinal) => consumer[GameTextIpc.ConsumerPrefix.Length..],
        _ => consumer,
    };

    // advanced
    // --------------------------------
    private void DrawPackageAdvanced(string suffix, PackageHandler handler, PackageInfo? remote)
    {
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.5f * ImGui.GetTextLineHeight()));
        if (!ImGui.CollapsingHeader($"Advanced{suffix}Advanced")) return;

        ImGui.TextColored(Ui.ColourCyan, "Package source");
        ImGui.TextColored(Ui.ColourWhiteDim, "Version manifest URL override");
        using (ImRaii.Disabled(handler.IsBusy))
        {
            if (SettingsControls.DefaultedInputText(
                    $"{suffix}PackageManifestUrl",
                    ref _plugin.Config.PackageManifestUrl,
                    DefaultConfig.PackageManifestUrl,
                    1024,
                    "Use default package source",
                    -1).ValueChanged)
            {
                _plugin.Config.Save();
            }
        }

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.7f * ImGui.GetTextLineHeight()));
        ImGui.TextColored(Ui.ColourCyan, "Diagnostics");
        if (ImGui.BeginTable(
                "##BTTPackageDiagnostics",
                2,
                ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX,
                new Vector2(-1, 0)))
        {
            ImGui.TableSetupColumn("Field", ImGuiTableColumnFlags.WidthFixed, 165);
            ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch);

            DrawDiagnosticLine("Operation", handler.Operation);
            DrawDiagnosticLine("Package folder", PackagePaths.Active);
            if (remote != null)
            {
                DrawDiagnosticLine("Remote package", remote.Path);
                DrawDiagnosticLine("Remote package hash", remote.Sha256);
            }

            ImGui.EndTable();
        }

        DrawFixedActionButton(
            $"Copy diagnostics{suffix}CopyDiagnostics",
            new Vector2(135, 0),
            true,
            () => ImGui.SetClipboardText(BuildPackageDiagnostics(handler)));
    }

    private static void DrawDiagnosticLine(string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextColored(Ui.ColourWhiteDim, label);
        ImGui.TableNextColumn();
        var compactValue = CompactDiagnosticValue(value);
        const string sample = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789<>/_-.";
        var averageCharWidth = ImGui.CalcTextSize(sample).X / sample.Length;
        var maxChars = Math.Max(96, (int)(ImGui.GetContentRegionAvail().X / Math.Max(1, averageCharWidth)));
        var display = label.Contains("hash", StringComparison.OrdinalIgnoreCase)
            ? compactValue
            : ShortenMiddle(compactValue, maxChars);
        ImGui.TextUnformatted(display);
        if (!string.Equals(display, value, StringComparison.Ordinal) && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(value);
        }
    }

    private string BuildPackageDiagnostics(PackageHandler handler)
    {
        var builder = new StringBuilder();
        builder.AppendLine("BilingualTooltips resource package diagnostics");
        builder.AppendLine($"Operation: {DisplayOrDash(handler.Operation)}");
        builder.AppendLine($"Failure: {DisplayOrDash(handler.Failure)}");
        builder.AppendLine($"Package folder: {PackagePaths.Active}");
        builder.AppendLine($"Version manifest URL override: {DisplayOrDash(_plugin.Config.PackageManifestUrl)}");
        AppendPackage(builder, "Installed package", handler.Installed);
        AppendPackage(builder, "Available package", handler.Remote);

        builder.AppendLine();
        builder.AppendLine("Loaded data");
        foreach (var row in CollectLoadedData())
        {
            builder.AppendLine($"{row.Data}, {row.Language?.ToPackageCode() ?? "-"}: {row.State} ({string.Join(", ", row.UsedBy)})");
        }

        return builder.ToString();
    }

    private static void AppendPackage(StringBuilder builder, string title, PackageInfo? info)
    {
        if (info == null) return;

        builder.AppendLine();
        builder.AppendLine(title);
        builder.AppendLine($"Build: {info.BuildNumber}");
        builder.AppendLine($"Game data: {DisplayOrDash(info.GameVersion)}");
        builder.AppendLine($"Entries: {info.EntryCount}");
        builder.AppendLine($"Package: {info.Path}");
        builder.AppendLine($"Package hash: {info.Sha256}");
    }

    private static string CompactDiagnosticValue(string value) =>
        TryCompactPath(value, GetPluginConfigsDirectory(), "<pluginConfigs>")
        ?? value;

    private static string GetPluginConfigsDirectory() =>
        Directory.GetParent(Service.PluginInterface.GetPluginConfigDirectory())?.FullName
        ?? Service.PluginInterface.GetPluginConfigDirectory();

    private static string? TryCompactPath(string value, string root, string alias)
    {
        try
        {
            var fullRoot = Path.GetFullPath(root);
            var fullValue = Path.GetFullPath(value);
            if (string.Equals(
                    fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    fullValue.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            {
                return alias;
            }

            var rootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar)
                ? fullRoot
                : fullRoot + Path.DirectorySeparatorChar;

            return fullValue.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)
                ? $"{alias}/{Path.GetRelativePath(fullRoot, fullValue).Replace('\\', '/')}"
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static string ShortenMiddle(string value, int maxChars)
    {
        if (value.Length <= maxChars) return value;
        if (maxChars < 12) return value[..maxChars];

        var prefixLength = (maxChars - 3) / 2;
        var suffixLength = maxChars - prefixLength - 3;
        return $"{value[..prefixLength]}...{value[^suffixLength..]}";
    }

    private static string DisplayOrDash(string? value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

    private static string FormatBytes(long value)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        var size = (double)value;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:0.##} {units[unit]}";
    }
}
