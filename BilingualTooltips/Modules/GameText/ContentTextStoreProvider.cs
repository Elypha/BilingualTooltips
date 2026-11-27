using BilingualTooltips.Modules.Dialogue.Package;

namespace BilingualTooltips.Modules.GameText;

public sealed class ContentTextStoreProvider : IDisposable, IGameTextStoreProvider
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly LanguageShardProvider<ContentTextShard> _provider;

    public ContentTextStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _provider = new LanguageShardProvider<ContentTextShard>(plugin, DialoguePackageLayout.ContentsRole, ContentTextShard.Load);
    }

    public string Status => _provider.Status;
    public int Generation => _provider.Generation;
    public GameTextLoadState GetState(BttLanguage language) => _provider.GetState(language);
    public void SetRequirement(string consumer, IEnumerable<BttLanguage> languages) => _provider.SetRequirement(consumer, languages);
    public void ClearRequirement(string consumer) => _provider.ClearRequirement(consumer);

    public void UpdateLanguages() => _provider.SetRequirement("runtime", [_plugin.Config.GameUiNameLanguage, _plugin.Config.CosmicMissionNameLanguage]);

    public void Invalidate() => _provider.Invalidate();

    internal bool TryGet(GameTextResolver.ContentReference reference, BttLanguage language, out string text)
    {
        text = string.Empty;
        return _provider.GetShard(language)?.TryGet(reference, out text) == true;
    }

    public void Dispose() => _provider.Dispose();
}
