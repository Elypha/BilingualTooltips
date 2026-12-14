using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed partial class HelpWindow
{
    private static void DrawInterfaceCuesSection()
    {
        ImGui.TextColored(Ui.ColourCyan, "Interface cues");

        DrawInterfaceCueRow(
            "Managed", SettingsControls.ManagedControlBackgroundColour, null,
            "Changing a managed control also makes BilingualTooltips act on it, such as refreshing UI or loading data. This usually finishes right away and the colour is just a friendly cue.");

        DrawInterfaceCueRow(
            "Ordinary", null, null,
            "Plain controls are simple preferences. Changing them only updates that setting, so no special care is needed.");

        DrawInterfaceCueRow(
            "Modified", null, SettingsControls.ModifiedInputBorderColour,
            "On controls with a default, a light blue outline means the value differs from it. Right click such a control to reset it.");
    }

    private static void DrawInterfaceCueRow(string label, Vector4? backgroundColour, Vector4? borderColour, string description)
    {
        var em = ImGui.GetFontSize();
        var sideBySide = ImGui.GetContentRegionAvail().X >= 24 * em;
        ImGui.Spacing();
        DrawCuePreview(label, backgroundColour, borderColour);
        if (sideBySide) ImGui.SameLine(0, em);
        ImGui.TextWrapped(description);
    }

    private static void DrawCuePreview(string label, Vector4? backgroundColour, Vector4? borderColour)
    {
        var frameHeight = ImGui.GetFrameHeight();
        var size = new Vector2(6.5f * ImGui.GetFontSize(), frameHeight);
        var position = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        var style = ImGui.GetStyle();
        var background = backgroundColour ?? style.Colors[(int)ImGuiCol.FrameBg];
        var border = borderColour ?? style.Colors[(int)ImGuiCol.Border];
        var borderThickness = borderColour.HasValue ? 1f : 0f;

        drawList.AddRectFilled(
            position,
            position + size,
            ImGui.GetColorU32(background),
            style.FrameRounding);
        if (borderThickness > 0)
        {
            drawList.AddRect(
                position,
                position + size,
                ImGui.GetColorU32(border),
                style.FrameRounding,
                ImDrawFlags.None,
                borderThickness);
        }

        var textSize = ImGui.CalcTextSize(label);
        drawList.AddText(
            position + new Vector2(style.FramePadding.X, (frameHeight - textSize.Y) * 0.5f),
            ImGui.GetColorU32(Ui.ColourWhite),
            label);
        ImGui.Dummy(size);
    }
}
