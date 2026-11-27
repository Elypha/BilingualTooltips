using BilingualTooltips.Modules.Dialogue.Package;
using BilingualTooltips.Modules.GameText;

namespace BilingualTooltips.Modules.Actions;

public sealed class ActionTextStoreProvider : IDisposable, IGameTextStoreProvider
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly LanguageShardProvider<ActionTextShard> _provider;

    public ActionTextStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _provider = new LanguageShardProvider<ActionTextShard>(plugin, DialoguePackageLayout.ActionsRole, ActionTextShard.Load);
    }

    public string Status => _provider.Status;
    public int Generation => _provider.Generation;
    public GameTextLoadState GetState(BttLanguage language) => _provider.GetState(language);
    public void SetRequirement(string consumer, IEnumerable<BttLanguage> languages) => _provider.SetRequirement(consumer, languages);
    public void ClearRequirement(string consumer) => _provider.ClearRequirement(consumer);

    public void UpdateLanguages() => _provider.SetRequirement("runtime", [_plugin.Config.LanguageActionTooltipName, _plugin.Config.LanguageActionTooltipDescription]);

    public void Invalidate() => _provider.Invalidate();

    internal bool TryGet(ActionTextKind kind, uint id, BttLanguage language, out ActionText text)
    {
        text = default;
        return _provider.GetShard(language)?.TryGet(kind, id, out text) == true;
    }

    public void Dispose() => _provider.Dispose();
}
