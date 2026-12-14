using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed partial class HelpWindow
{
    private static void DrawSupport()
    {
        const string discordUrl = "https://discord.com/invite/holdshift";
        const string githubIssuesUrl = "https://github.com/Elypha/BilingualTooltips/issues";

        ImGui.TextWrapped("Thanks for being interested in testing this niche plugin!");
        ImGui.TextWrapped("Feedback and bug reports are welcome.");
        ImGui.Spacing();

        DrawSupportLink(
            "Discord",
            discordUrl,
            "The official Dalamud Discord server. Best for quick questions, screenshots and test feedback. Use plugin-help-forum > Bilingual Tooltips on the server, or PM @elypha.");

        DrawSupportLink(
            "GitHub Issues",
            githubIssuesUrl,
            "Report a bug, request a feature or check existing issues.");
        ImGui.Spacing();
    }

    private static void DrawSupportLink(string name, string url, string description)
    {
        Ui.DrawQuotedBlock(() =>
        {
            ImGui.TextColored(Ui.ColourCyan, name);
            Ui.SameLineInlineCopyActionButton(url, $"HelpCopy:{name}");
            Ui.SameLineInlineOpenUrlActionButton(url, $"HelpOpen:{name}");
            ImGui.TextWrapped(url);
            ImGui.Spacing();
            ImGui.TextWrapped(description);
        });
    }
}
