namespace BilingualTooltips.Modules.Package;

// a piece of package data in memory and the consumers that asked for it
public readonly record struct LoadedData(string Data, BttLanguage? Language, string State, IReadOnlyList<string> UsedBy);
