using System.IO;
using BilingualTooltips.Modules.Dialogue;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Ipc;
using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.Package;
using BilingualTooltips.Modules.Search;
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

    private float _packagePanelHeight;

    private void DrawResourcesTab()
    {
        var suffix = $"###{Name}[Resources]";
        var handler = _plugin.PackageHandler;
        var installed = handler.Installed;
        var remote = handler.Remote;

        ImGui.TextColored(Ui.ColourCyan, "Resource package");
        ImGuiComponents.HelpMarker(
            "Used by NPC dialogue, and by tooltips, names, lookup and other plugins for languages your client doesn't have.");
        Gap(0.2f);
        DrawPackagePanel(suffix, handler, installed, remote);
        DrawLoadedData();
        DrawPackageAdvanced(suffix, handler, remote);
    }

    // panel
    // --------------------------------
    private void DrawPackagePanel(string suffix, PackageHandler handler, PackageInfo? installed, PackageInfo? remote)
    {
        var height = _packagePanelHeight > 0 ? _packagePanelHeight : ImGui.GetTextLineHeightWithSpacing() * 10;
        using var panel = BeginBorderedPanel("##PackagePanel", height);
        if (!panel) return;

        var contentStartY = ImGui.GetCursorPosY();
        DrawPackageSummaryTable(installed, remote);
        UiParts.SubtleSeparator();
        DrawPackageStatus(suffix, handler, installed, remote);
        _packagePanelHeight = MeasurePanelHeight(contentStartY);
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
        if (statusDetail.Length > 0)
        {
            ImGui.SameLine(contentStartX + 140);
            ImGui.TextWrapped(statusDetail);
        }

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
        // the progress bar shows the step
        var operation = handler.Operation;
        if (!string.IsNullOrEmpty(operation))
            return (operation, "", Ui.ColourCyan);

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
        using var disabled = ImRaii.Disabled(!enabled);
        if (ImGui.Button(label, size)) action();
    }

    private static void DrawPackageSummaryTable(PackageInfo? installed, PackageInfo? remote)
    {
        using var table = ImRaii.Table(
            "##BTTPackageSummary",
            2,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.PadOuterX);
        if (!table) return;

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
        Gap(0.5f);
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
            ImGui.TextUnformatted(StateText(row.State));
            ImGui.TableNextColumn();
            ImGui.TextWrapped(string.Join(", ", row.UsedBy.Select(ConsumerName)));
        }
    }

    private static string StateText(PackageDataState state) => state switch
    {
        PackageDataState.Ready => "Loaded",
        PackageDataState.Loading => "Loading",
        PackageDataState.PackageMissing => "No resource package installed",
        PackageDataState.Failed => "Failed to load",
        _ => "Not loaded",
    };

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
        GameTextSearch.Consumer => "Search",
        _ when consumer.StartsWith(GameTextIpc.ConsumerPrefix, StringComparison.Ordinal) => consumer[GameTextIpc.ConsumerPrefix.Length..],
        _ => consumer,
    };

    // advanced
    // --------------------------------
    private void DrawPackageAdvanced(string suffix, PackageHandler handler, PackageInfo? remote)
    {
        Gap(0.5f);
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
                MioConfig.Save();
            }
        }

        Gap(0.7f);
        ImGui.TextColored(Ui.ColourCyan, "Diagnostics");
        using (var table = ImRaii.Table(
                   "##BTTPackageDiagnostics",
                   2,
                   ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX,
                   new Vector2(-1, 0)))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Field", ImGuiTableColumnFlags.WidthFixed, 165);
                ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch);

                DrawDiagnosticLine("Operation", handler.Operation);
                DrawDiagnosticLine("Package folder", CompactPath(PackagePaths.Active));
                if (remote != null)
                {
                    DrawDiagnosticLine("Remote package", remote.Path);
                    DrawDiagnosticLine("Remote package hash", remote.Sha256);
                }
            }
        }

        DrawFixedActionButton(
            $"Copy diagnostics{suffix}CopyDiagnostics",
            new Vector2(135, 0),
            true,
            () => ImGui.SetClipboardText(BuildPackageDiagnostics(handler)));
    }

    private static void DrawDiagnosticLine(string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextColored(Ui.ColourWhiteDim, label);
        ImGui.TableNextColumn();
        var display = ShortenMiddle(value, ImGui.GetContentRegionAvail().X);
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
        builder.AppendLine($"Package folder: {CompactPath(PackagePaths.Active)}");
        builder.AppendLine($"Version manifest URL override: {DisplayOrDash(_plugin.Config.PackageManifestUrl)}");
        AppendPackage(builder, "Installed package", handler.Installed);
        AppendPackage(builder, "Available package", handler.Remote);

        builder.AppendLine();
        builder.AppendLine("Loaded data");
        foreach (var row in CollectLoadedData())
        {
            builder.AppendLine($"{row.Data}, {row.Language?.ToPackageCode() ?? "-"}: {StateText(row.State)} ({string.Join(", ", row.UsedBy)})");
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

    private static string CompactPath(string path)
    {
        var root = Path.GetDirectoryName(Service.PluginInterface.GetPluginConfigDirectory())!;
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? $"<pluginConfigs>{path[root.Length..].Replace('\\', '/')}"
            : path;
    }

    private static string ShortenMiddle(string value, float width)
    {
        if (ImGui.CalcTextSize(value).X <= width) return value;

        var averageCharWidth = ImGui.CalcTextSize(value).X / value.Length;
        var maxChars = Math.Max(12, (int)(width / averageCharWidth));
        if (maxChars >= value.Length) return value;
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
