using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Dialogue.Data;

public sealed class DialogueStore
{
    private readonly DialogueCommonShard _common;
    private readonly Lock _shardLock = new();
    private readonly Dictionary<BttLanguage, DialogueMatchShard> _matchShards = [];
    private readonly Dictionary<BttLanguage, DialogueTemplateShard> _templateShards = [];

    public int EntryCount => _common.EntryCount;

    private DialogueStore(DialogueCommonShard common)
    {
        _common = common;
    }

    // null when the installed package has no dialogue
    public static DialogueStore? Load() =>
        PackageFiles.Read(PackagePaths.EntriesFile) is { } entries
            ? new DialogueStore(DialogueCommonShard.Load(entries))
            : null;

    // dialogue lookup
    // --------------------------------
    internal DialogueMatch? Match(string text, BttLanguage inputLanguage, BttLanguage targetLanguage, DialoguePlayerName playerName)
    {
        inputLanguage = inputLanguage.ResolveInput();
        if (!BttLanguageExtensions.AllLanguages.Contains(inputLanguage) || !BttLanguageExtensions.AllLanguages.Contains(targetLanguage)) return null;

        var matchShard = GetMatchShard(inputLanguage);
        var templateShard = GetTemplateShard(targetLanguage);
        bool Translates(int entryId) => !templateShard.GetTemplate(entryId).IsEmpty;

        var normalised = DialogueText.NormaliseMatchText(text);
        if (matchShard.TryExact(normalised, out var exactCandidates))
        {
            var translated = exactCandidates.Where(Translates).ToArray();
            if (translated.Length > 0)
            {
                // same source line can have different translations
                var certain = translated.All(entryId => templateShard.SameTemplate(entryId, translated[0]));
                return BuildMatch(templateShard, translated[0], inputLanguage, targetLanguage, normalised, "Exact", certain);
            }
        }

        DialoguePattern? best = null;
        var ambiguous = false;
        foreach (var pattern in matchShard.MatchingPatterns(normalised, playerName))
        {
            if (!Translates(pattern.EntryId)) continue;
            if (best == null)
            {
                best = pattern;
                continue;
            }

            if (pattern.LiteralLength < best.LiteralLength) break;
            if (templateShard.SameTemplate(pattern.EntryId, best.EntryId)) continue;

            ambiguous = true;
            break;
        }

        if (best == null) return null;

        // a mostly dynamic line fits lots of patterns, the real one may just be missing from the package
        var mostlyLiteral = best.LiteralLength * 2 >= normalised.Length;
        return BuildMatch(templateShard, best.EntryId, inputLanguage, targetLanguage, normalised, "Pattern", mostlyLiteral && !ambiguous);
    }

    // shard cache
    // --------------------------------
    public void PrepareShards(DialogueShardRequirement requirement, CancellationToken cancellationToken)
    {
        foreach (var language in requirement.TemplateShards)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GetTemplateShard(language);
        }

        foreach (var language in requirement.MatchShards)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GetMatchShard(language);
        }
    }

    public bool HasMatchShard(BttLanguage language)
    {
        lock (_shardLock)
        {
            return _matchShards.ContainsKey(language);
        }
    }

    public bool HasTemplateShard(BttLanguage language)
    {
        lock (_shardLock)
        {
            return _templateShards.ContainsKey(language);
        }
    }

    public bool HasPreparedShards(DialogueShardRequirement requirement)
    {
        lock (_shardLock)
        {
            return requirement.TemplateShards.All(_templateShards.ContainsKey)
                && requirement.MatchShards.All(_matchShards.ContainsKey);
        }
    }

    public void TrimTo(DialogueShardRequirement requirement)
    {
        lock (_shardLock)
        {
            foreach (var language in _templateShards.Keys.Except(requirement.TemplateShards).ToArray())
            {
                _templateShards.Remove(language);
            }

            foreach (var language in _matchShards.Keys.Except(requirement.MatchShards).ToArray())
            {
                _matchShards.Remove(language);
            }
        }
    }

    internal bool TryGetEntryText(
        string key,
        BttLanguage language,
        DialogueRenderProfile profile,
        out string text)
    {
        text = "";
        if (!BttLanguageExtensions.AllLanguages.Contains(language)) return false;
        if (!_common.TryGetEntryId(key, out var entryId)) return false;

        var templateShard = GetTemplateShard(language);
        var template = templateShard.GetTemplate(entryId);
        if (template.IsEmpty) return false;

        text = template.Render(profile);
        return !string.IsNullOrWhiteSpace(text);
    }

    private DialogueMatch BuildMatch(
        DialogueTemplateShard templateShard,
        int entryId,
        BttLanguage inputLanguage,
        BttLanguage targetLanguage,
        string sourceText,
        string matchKind,
        bool matchIsCertain) =>
        new()
        {
            Key = _common.Keys[entryId],
            InputLanguage = inputLanguage,
            TargetLanguage = targetLanguage,
            SourceText = sourceText,
            TargetTemplate = templateShard.GetTemplate(entryId),
            MatchKind = matchKind,
            // took one branch of a condition, may not be the one the game shows
            IsCertain = matchIsCertain && !templateShard.GuessesBranch(entryId),
        };

    private DialogueMatchShard GetMatchShard(BttLanguage inputLanguage)
    {
        lock (_shardLock)
        {
            if (_matchShards.TryGetValue(inputLanguage, out var loaded))
                return loaded;

            var shard = PackageFiles.Read(PackagePaths.MatchFile(inputLanguage)) is { } data
                ? DialogueMatchShard.Load(data, EntryCount)
                : DialogueMatchShard.Empty;
            _matchShards[inputLanguage] = shard;
            Service.Log.Debug($"[DialogueStore] Loaded match shard for {inputLanguage.DisplayName()}");
            return shard;
        }
    }

    private DialogueTemplateShard GetTemplateShard(BttLanguage language)
    {
        lock (_shardLock)
        {
            if (_templateShards.TryGetValue(language, out var loaded))
                return loaded;

            var shard = PackageFiles.Read(PackagePaths.TemplateFile(language)) is { } data
                ? DialogueTemplateShard.Load(data, EntryCount)
                : DialogueTemplateShard.Empty(EntryCount);
            _templateShards[language] = shard;
            Service.Log.Debug($"[DialogueStore] Loaded template shard for {language.DisplayName()}");
            return shard;
        }
    }
}
