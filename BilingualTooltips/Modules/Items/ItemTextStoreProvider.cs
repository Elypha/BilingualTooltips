using BilingualTooltips.Modules.Dialogue.Package;
using BilingualTooltips.Modules.GameText;

namespace BilingualTooltips.Modules.Items;

public sealed class ItemTextStoreProvider : IDisposable, IGameTextStoreProvider
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly LanguageShardProvider<ItemTextShard> _provider;

    public ItemTextStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _provider = new LanguageShardProvider<ItemTextShard>(plugin, DialoguePackageLayout.ItemsRole, ItemTextShard.Load);
    }

    public string Status => _provider.Status;
    public int Generation => _provider.Generation;
    public GameTextLoadState GetState(BttLanguage language) => _provider.GetState(language);
    public void SetRequirement(string consumer, IEnumerable<BttLanguage> languages) => _provider.SetRequirement(consumer, languages);
    public void ClearRequirement(string consumer) => _provider.ClearRequirement(consumer);

    public void UpdateLanguages() => _provider.SetRequirement("runtime", [_plugin.Config.LanguageItemTooltipName, _plugin.Config.LanguageItemTooltipDescription]);

    public void Invalidate() => _provider.Invalidate();

    internal bool TryGet(uint id, BttLanguage language, out ItemText text)
    {
        text = default;
        return _provider.GetShard(language)?.TryGet(id, out text) == true;
    }

    public void Dispose() => _provider.Dispose();
}
