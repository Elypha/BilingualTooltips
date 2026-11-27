namespace BilingualTooltips.Modules.GameText;

public enum GameTextLoadState
{
    NotLoaded,
    Loading,
    Ready,
    PackageMissing,
    Failed,
}

public interface IGameTextStoreProvider
{
    int Generation { get; }
    GameTextLoadState GetState(BttLanguage language);
    void SetRequirement(string consumer, IEnumerable<BttLanguage> languages);
    void ClearRequirement(string consumer);
}
