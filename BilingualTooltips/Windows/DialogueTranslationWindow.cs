using BilingualTooltips.Modules.Dialogue;
using BilingualTooltips.Modules.Lookup;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed class DialogueTranslationWindow : Window
{
    private const float PanelRounding = 8f;
    private const float PanelBorderThickness = 1f;
    private const float PanelMinHeight = 84f;
    private const float OverflowFadeHeight = 16f;
    private const long PendingStateGraceMilliseconds = 300;
    private const long ReportCopiedMilliseconds = 1500;
    private const string UncertainHint =
        "This translation may be wrong: the line may be missing from the resource package,\n" +
        "or the plugin cannot tell which of several translations fits.\n" +
        "Click to copy a report for the developer.";
    private const string NotFoundHint =
        "This line is missing from the resource package.\nClick to copy a report for the developer.";
    private const float DragHandleGap = 10f;
    private const float CloseButtonSize = 18f;
    private const float BodyTop = 16f;
    private const float SpeakerLabelFadeStartBeforeTextEnd = 16f;
    private const float SpeakerLabelFadeWidth = 48f;
    private const float SpeakerLabelRounding = 7f;
    private static readonly Vector2 PanelOuterPadding = new(4f, 10f);
    private static readonly Vector2 PanelPadding = new(16f, 9f);
    private static readonly Vector2 SpeakerLabelOffset = new(18f, -6f);
    private static readonly Vector2 SpeakerLabelPadding = new(7f, 2f);
    private static readonly Vector2 CloseButtonOffsetFromTopRight = new(-3f, 3f);
    private static readonly Vector2 PanelShadowOffset = new(2f, 3f);
    private static readonly Vector4 PanelShadowColour = new(0f, 0f, 0f, 0.34f);
    private static readonly Vector4 PanelBackgroundColour = Ui.HslaToDecimal(220, 0.10, 0.10, 0.82);
    private static readonly Vector4 PanelHighlightColour = new(1f, 1f, 1f, 0.07f);
    private static readonly Vector4 PanelBorderColour = Ui.HslaToDecimal(190, 0.24, 0.62, 0.32);
    private static readonly Vector4 SpeakerTextColour = Ui.HslaToDecimal(175, 0.38, 0.70, 0.94);
    private static readonly Vector4 BodyTextColour = Ui.HslaToDecimal(42, 0.18, 0.92);
    private static readonly Vector4 SecondaryTextColour = Ui.HslaToDecimal(42, 0.10, 0.72, 0.86);
    private static readonly Vector4 WarningTextColour = Ui.HslaToDecimal(42, 0.75, 0.72);
    private static readonly Vector4 ErrorTextColour = Ui.HslaToDecimal(0, 0.75, 0.68);
    private static readonly Vector4 CloseButtonColour = new(1f, 1f, 1f, 0.42f);
    private static readonly Vector4 CloseButtonHoverColour = new(1f, 1f, 1f, 0.84f);
    private static readonly Vector4 SpeakerLabelBackgroundColour = Ui.HslaToDecimal(210, 0.18, 0.13, 0.92);
    private static readonly Vector4 SpeakerLabelFadeColour = Ui.HslaToDecimal(210, 0.18, 0.13, 0.00);

    private readonly BilingualTooltipsPlugin _plugin;
    private IDisposable? _theme;
    private IDisposable? _overlayStyle;
    private IDisposable? _overlayColours;
    private DialogueTranslationState? _settledState;
    private DialogueTranslationState? _pendingState;
    private long _pendingSince;
    private DialogueTranslationState? _drawnState;
    private long _reportCopiedUntil;

    public DialogueTranslationWindow(BilingualTooltipsPlugin plugin) : base(
        "NPC dialogue###BTT Dialogue",
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.NoBackground)
    {
        _plugin = plugin;
        Size = new Vector2(560, 118);
        SizeCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = false;
    }

    public override void PreDraw()
    {
        _theme = _plugin.PushTheme();
        PushOverlayWindowStyle();
    }

    public override void OnOpen()
    {
        // opened for a new line, don't show the previous one while the new one is matched
        _settledState = null;
        _pendingState = null;
    }

    public override void PostDraw()
    {
        PopOverlayWindowStyle();
        _theme?.Dispose();
        _theme = null;
    }

    private void PushOverlayWindowStyle()
    {
        _overlayStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
            .Push(ImGuiStyleVar.WindowBorderSize, 0f)
            .Push(ImGuiStyleVar.WindowRounding, 0f);
        _overlayColours = ImRaii.PushColor(ImGuiCol.WindowBg, new Vector4(0f, 0f, 0f, 0f))
            .Push(ImGuiCol.Border, new Vector4(0f, 0f, 0f, 0f));
    }

    private void PopOverlayWindowStyle()
    {
        _overlayColours?.Dispose();
        _overlayColours = null;
        _overlayStyle?.Dispose();
        _overlayStyle = null;
    }

    public override void Draw()
    {
        // only the window itself takes these, not its tooltips
        PopOverlayWindowStyle();
        DrawDialoguePanel(SelectDisplayedState(_plugin.DialogueHandler.State));
    }

    // matching usually takes a frame or two, keep the last result for a moment so the text doesn't flicker
    private DialogueTranslationState? SelectDisplayedState(DialogueTranslationState state)
    {
        if (state.Status is not (DialogueTranslationStatus.Searching or DialogueTranslationStatus.Loading))
        {
            _settledState = state;
            _pendingState = null;
            return state;
        }

        if (!ReferenceEquals(state, _pendingState))
        {
            _pendingState = state;
            _pendingSince = Environment.TickCount64;
        }

        return Environment.TickCount64 - _pendingSince < PendingStateGraceMilliseconds
            ? _settledState
            : state;
    }

    private void DrawDialoguePanel(DialogueTranslationState? state)
    {
        var availableSize = ImGui.GetContentRegionAvail();
        if (availableSize.X <= PanelOuterPadding.X * 2f || availableSize.Y <= PanelOuterPadding.Y * 2f) return;

        var panelSize = availableSize - PanelOuterPadding * 2f - PanelShadowOffset;
        panelSize.Y = Math.Max(panelSize.Y, PanelMinHeight);

        var panelMin = ImGui.GetCursorScreenPos() + PanelOuterPadding;
        var panelMax = panelMin + panelSize;
        var speakerName = GetSpeakerName(state);
        DrawPanelFrame(panelMin, panelMax);
        DrawSpeakerLabel(speakerName, panelMin);

        var contentMin = panelMin + new Vector2(PanelPadding.X, BodyTop);
        var contentSize = new Vector2(
            panelSize.X - PanelPadding.X * 2f,
            Math.Max(1f, panelSize.Y - BodyTop - PanelPadding.Y));

        ImGui.SetCursorScreenPos(contentMin);
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, PanelRounding)
                   .Push(ImGuiStyleVar.ChildBorderSize, 0f)
                   .Push(ImGuiStyleVar.WindowPadding, Vector2.Zero))
        using (ImRaii.PushColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f)))
        // fixed size, long text scrolls with the wheel and fades out instead of showing a scrollbar
        using (var child = ImRaii.Child(
                   "##BTTDialogueOverlayContent",
                   contentSize,
                   false,
                   ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar))
        {
            if (child)
            {
                if (state != null) DrawPanelContent(state);
            }
        }

        var buttonsLeft = DrawReportButton(state, panelMin, panelSize);
        DrawWindowDragHandle(panelMin, buttonsLeft - DragHandleGap - panelMin.X);
        DrawCloseButton(panelMin, panelSize);
    }

    // sits left of the close button, returns the left edge of the two
    private float DrawReportButton(DialogueTranslationState? state, Vector2 panelMin, Vector2 panelSize)
    {
        var buttonPos = panelMin + new Vector2(panelSize.X - CloseButtonSize * 2f, 0f) + CloseButtonOffsetFromTopRight;
        var (text, colour, hint) = state switch
        {
            { Status: DialogueTranslationStatus.Ok, IsCertain: false } => ("?", WarningTextColour, UncertainHint),
            { Status: DialogueTranslationStatus.NotFound } => ("!", ErrorTextColour, NotFoundHint),
            _ => (null, default, null),
        };
        if (!_plugin.Config.TalkDialogueOverlayShowMatchWarnings || text == null || hint == null)
            return buttonPos.X + CloseButtonSize;

        var buttonSize = new Vector2(CloseButtonSize);
        var hovered = IsButtonHovered(buttonPos, buttonSize);
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            ImGui.SetClipboardText(_plugin.DialogueHandler.BuildReport(state!));
            _reportCopiedUntil = Environment.TickCount64 + ReportCopiedMilliseconds;
        }

        var drawList = ImGui.GetWindowDrawList();
        if (hovered)
        {
            drawList.AddCircleFilled(
                buttonPos + buttonSize * 0.5f,
                CloseButtonSize * 0.5f,
                ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.08f)));
            ImGui.SetTooltip(Environment.TickCount64 < _reportCopiedUntil ? "Copied." : hint);
        }

        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(
            buttonPos + (buttonSize - textSize) * 0.5f,
            ImGui.GetColorU32(colour),
            text);

        return buttonPos.X;
    }

    private void DrawPanelContent(DialogueTranslationState state)
    {
        if (!ReferenceEquals(state, _drawnState))
        {
            ImGui.SetScrollY(0f);
            _drawnState = state;
        }

        ImGui.SetCursorPos(Vector2.Zero);
        DrawStateContent(state);
        DrawOverflowFades();
    }

    // the buttons overlap the content child, so check the whole window rather than an item, and not other windows on top
    private static bool IsButtonHovered(Vector2 position, Vector2 size) =>
        ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows)
        && ImGui.IsMouseHoveringRect(position, position + size, false);

    // only above the content, the child takes the mouse below
    private static void DrawWindowDragHandle(Vector2 panelMin, float width)
    {
        ImGui.SetCursorScreenPos(panelMin);
        ImGui.InvisibleButton("##BTTDialogueDragHandle", new Vector2(Math.Max(1f, width), BodyTop));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        }
    }

    private void DrawCloseButton(Vector2 panelMin, Vector2 panelSize)
    {
        var buttonPos = panelMin + new Vector2(panelSize.X - CloseButtonSize, 0f) + CloseButtonOffsetFromTopRight;
        var buttonSize = new Vector2(CloseButtonSize);
        var hovered = IsButtonHovered(buttonPos, buttonSize);
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            IsOpen = false;
        }

        var drawList = ImGui.GetWindowDrawList();
        if (hovered)
        {
            drawList.AddCircleFilled(
                buttonPos + buttonSize * 0.5f,
                CloseButtonSize * 0.5f,
                ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.08f)));
        }

        var text = "x";
        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(
            buttonPos + (buttonSize - textSize) * 0.5f,
            ImGui.GetColorU32(hovered ? CloseButtonHoverColour : CloseButtonColour),
            text);
    }

    private static void DrawPanelFrame(Vector2 panelMin, Vector2 panelMax)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(
            panelMin + PanelShadowOffset,
            panelMax + PanelShadowOffset,
            ImGui.GetColorU32(PanelShadowColour),
            PanelRounding);
        drawList.AddRectFilled(
            panelMin,
            panelMax,
            ImGui.GetColorU32(PanelBackgroundColour),
            PanelRounding);
        drawList.AddRect(
            panelMin + new Vector2(1f, 1f),
            panelMax - new Vector2(1f, 1f),
            ImGui.GetColorU32(PanelHighlightColour),
            PanelRounding,
            ImDrawFlags.RoundCornersAll,
            1f);
        drawList.AddRect(
            panelMin,
            panelMax,
            ImGui.GetColorU32(PanelBorderColour),
            PanelRounding,
            ImDrawFlags.RoundCornersAll,
            PanelBorderThickness);
    }

    private static string GetSpeakerName(DialogueTranslationState? state) =>
        string.IsNullOrWhiteSpace(state?.SpeakerName)
            ? ""
            : state.SpeakerName;

    private static void DrawOverflowFades()
    {
        var scrollY = ImGui.GetScrollY();
        var hiddenAbove = scrollY > 0.5f;
        var hiddenBelow = ImGui.GetScrollMaxY() - scrollY > 0.5f;
        if (!hiddenAbove && !hiddenBelow) return;

        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var solid = ImGui.GetColorU32(PanelBackgroundColour);
        var clear = ImGui.GetColorU32(PanelBackgroundColour with { W = 0f });
        if (hiddenAbove)
        {
            drawList.AddRectFilledMultiColor(
                min,
                new Vector2(max.X, min.Y + OverflowFadeHeight),
                solid,
                solid,
                clear,
                clear);
        }

        if (hiddenBelow)
        {
            drawList.AddRectFilledMultiColor(
                new Vector2(min.X, max.Y - OverflowFadeHeight),
                max,
                clear,
                clear,
                solid,
                solid);
        }
    }

    private void DrawSpeakerLabel(string speakerName, Vector2 panelMin)
    {
        using var font = _plugin.TranslationFonts.Ui.Push();
        if (speakerName.Length == 0) return;

        var drawList = ImGui.GetWindowDrawList();
        var textPos = panelMin + SpeakerLabelOffset;
        var textSize = ImGui.CalcTextSize(speakerName);
        var backgroundMin = textPos - SpeakerLabelPadding;
        var backgroundMax = textPos + textSize + SpeakerLabelPadding;
        var fadeStartX = Math.Max(
            backgroundMin.X + SpeakerLabelRounding,
            textPos.X + textSize.X - SpeakerLabelFadeStartBeforeTextEnd);
        var solidMax = new Vector2(fadeStartX, backgroundMax.Y);
        var fadeMin = new Vector2(fadeStartX, backgroundMin.Y);
        var fadeMax = new Vector2(fadeStartX + SpeakerLabelFadeWidth, backgroundMax.Y);

        drawList.AddRectFilled(
            backgroundMin,
            solidMax,
            ImGui.GetColorU32(SpeakerLabelBackgroundColour),
            SpeakerLabelRounding,
            ImDrawFlags.RoundCornersLeft);

        drawList.AddRectFilledMultiColor(
            fadeMin,
            fadeMax,
            ImGui.GetColorU32(SpeakerLabelBackgroundColour),
            ImGui.GetColorU32(SpeakerLabelFadeColour),
            ImGui.GetColorU32(SpeakerLabelFadeColour),
            ImGui.GetColorU32(SpeakerLabelBackgroundColour));
        drawList.AddText(textPos, ImGui.GetColorU32(SpeakerTextColour), speakerName);
    }

    private void DrawStateContent(DialogueTranslationState state)
    {
        switch (state.Status)
        {
            case DialogueTranslationStatus.Ok:
                DrawTranslation(state);
                break;
            case DialogueTranslationStatus.Searching:
                DrawBodyText("Searching...", SecondaryTextColour);
                DrawSourceText(state);
                break;
            case DialogueTranslationStatus.Loading:
                DrawBodyText("Loading dialogue data...", SecondaryTextColour);
                DrawSourceText(state);
                break;
            case DialogueTranslationStatus.NoData:
                DrawBodyText(BttLookupDisplay.NoDialogueDataMessage, WarningTextColour);
                DrawSourceText(state);
                break;
            case DialogueTranslationStatus.NotFound:
                DrawBodyText("This line isn't in the resource package.", WarningTextColour);
                DrawSourceText(state);
                break;
            default:
                DrawBodyText("No dialogue captured yet.", SecondaryTextColour);
                break;
        }
    }

    private void DrawTranslation(DialogueTranslationState state)
    {
        DrawBodyText(state.TargetText, BodyTextColour);

        if (!HasMatchDetails(state) && !HasSourceText(state)) return;

        UiParts.SubtleSeparator();
        if (HasMatchDetails(state)) DrawSecondaryText(BuildMatchDetails(state), SecondaryTextColour);
        DrawSourceText(state);
    }

    private void DrawSourceText(DialogueTranslationState state)
    {
        if (HasSourceText(state)) DrawBodyText(state.SourceText, SecondaryTextColour);
    }

    private void DrawBodyText(string text, Vector4 textColour)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        using (_plugin.TranslationFonts.Body.Push())
        using (ImRaii.PushColor(ImGuiCol.Text, textColour))
            ImGui.TextWrapped(text);
    }

    private void DrawSecondaryText(string text, Vector4 textColour)
    {
        using (_plugin.TranslationFonts.Ui.Push())
        using (ImRaii.PushColor(ImGuiCol.Text, textColour))
            ImGui.TextWrapped(text);
    }

    private bool HasMatchDetails(DialogueTranslationState state) =>
        _plugin.Config.TalkDialogueOverlayShowMatchDetails && !string.IsNullOrWhiteSpace(BuildMatchDetails(state));

    private bool HasSourceText(DialogueTranslationState state) =>
        _plugin.Config.TalkDialogueOverlayShowSourceText && !string.IsNullOrWhiteSpace(state.SourceText);

    private static string BuildMatchDetails(DialogueTranslationState state)
    {
        var hasMatchKind = !string.IsNullOrWhiteSpace(state.MatchKind);
        var hasKey = !string.IsNullOrWhiteSpace(state.Key);
        return (hasMatchKind, hasKey) switch
        {
            (true, true) => $"{state.MatchKind} · {state.Key}",
            (true, false) => state.MatchKind,
            (false, true) => state.Key,
            _ => "",
        };
    }
}