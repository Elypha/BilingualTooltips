namespace BilingualTooltips.Modules.Package;

public readonly record struct LoadedData(string Data, BttLanguage? Language, PackageDataState State, IReadOnlyList<string> UsedBy);
