namespace BilingualTooltips.Windows;

internal static class UiParts
{
    private static readonly Vector4 SubtleSeparatorColour = new(1f, 1f, 1f, 0.14f);

    public static void SubtleSeparator()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var y = start.Y + spacing;
        ImGui.GetWindowDrawList().AddLine(
            new Vector2(start.X, y),
            new Vector2(start.X + width, y),
            ImGui.GetColorU32(SubtleSeparatorColour));
        ImGui.Dummy(new Vector2(width, spacing * 2));
    }
}
