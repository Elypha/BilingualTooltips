using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.Dialogue;

public sealed class DialogueHandler : IDisposable
{
    private const string TalkAddonName = "Talk";

    private readonly BilingualTooltipsPlugin _plugin;

    private volatile DialogueTranslationState _state = new();

    private string _lastSpeakerName = "";
    private string _lastText = "";
    private long _requestSequence;
    private int _observedStoreGeneration;
    private bool _talkAddonVisible;

    public DialogueTranslationState State => _state;

    public DialogueHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    // state publication
    // --------------------------------
    private void PublishState(DialogueTranslationState state) => _state = state;

    private void PublishSearchingState(string speakerName, string text)
    {
        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Searching,
            SpeakerName = speakerName,
            SourceText = text,
        });
    }

    private void PublishIdleState()
    {
        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Idle,
        });
    }

    // plugin lifecycle and Talk requirements
    // --------------------------------
    public void StartHook()
    {
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreUpdate, TalkAddonName, TalkVisibilityHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, TalkAddonName, TalkDrawHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, TalkAddonName, TalkCloseHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, TalkAddonName, TalkCloseHandler);

        if (_plugin.Config.TalkDialogueEnabled)
        {
            StartTalk();
        }
    }

    public void OnFrameUpdate()
    {
        if (!_plugin.Config.TalkDialogueEnabled) return;

        var generation = _plugin.DialogueStoreProvider.Generation;
        if (generation == _observedStoreGeneration) return;
        _observedStoreGeneration = generation;
        TranslateCurrentLine();
    }

    public void Dispose()
    {
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreUpdate, TalkAddonName, TalkVisibilityHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, TalkAddonName, TalkDrawHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, TalkAddonName, TalkCloseHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, TalkAddonName, TalkCloseHandler);
    }

    public void OnTalkDialogueEnabledChanged(bool enabled)
    {
        if (enabled)
        {
            StartTalk();
            return;
        }

        _talkAddonVisible = false;
        _plugin.DialogueTranslationWindow.IsOpen = false;
        ClearTalkRequirement();
    }

    private void StartTalk()
    {
        _observedStoreGeneration = _plugin.DialogueStoreProvider.Generation;
        SetTalkRequirement();
        PublishIdleState();
        TranslateCurrentLine();
    }

    public void OnTalkDialogueLanguagesChanged()
    {
        if (!_plugin.Config.TalkDialogueEnabled) return;

        SetTalkRequirement();
        TranslateCurrentLine();
    }

    private void TranslateCurrentLine()
    {
        if (!TryCreateCurrentTalkTranslationRequest(out var sequence, out var speakerName, out var text)) return;

        PublishSearchingState(speakerName, text);
        StartTranslation(sequence, speakerName, text);
    }

    // everything from the framework thread goes in the request, matching runs on a worker
    private void StartTranslation(long sequence, string speakerName, string text)
    {
        var request = new TalkRequest(
            sequence,
            speakerName,
            text,
            CurrentPlayer(),
            _plugin.Config.TalkDialogueInputLanguage.ResolveInput(),
            _plugin.Config.TalkDialogueTargetLanguage);
        _ = Task.Run(() =>
        {
            try
            {
                UpdateTranslation(request);
            }
            catch (Exception ex)
            {
                Service.Log.Warning(ex, "[Dialogue] Failed to translate a line");
                if (request.Sequence == Interlocked.Read(ref _requestSequence))
                    PublishState(new DialogueTranslationState
                    {
                        Status = DialogueTranslationStatus.NotFound,
                        SpeakerName = request.SpeakerName,
                        SourceText = request.Text,
                    });
            }
        });
    }

    // Talk addon callbacks
    // --------------------------------
    private unsafe void TalkVisibilityHandler(AddonEvent type, AddonArgs args)
    {
        if (!_plugin.Config.TalkDialogueEnabled)
        {
            _talkAddonVisible = false;
            return;
        }

        var addon = (AtkUnitBase*)args.Addon.Address;
        var isVisible = addon != null && addon->IsVisible;
        if (_talkAddonVisible && !isVisible)
        {
            OnTalkClosed();
            return;
        }

        _talkAddonVisible = isVisible;
    }

    private void TalkCloseHandler(AddonEvent type, AddonArgs args)
    {
        if (!_talkAddonVisible) return;

        OnTalkClosed();
    }

    private void OnTalkClosed()
    {
        _talkAddonVisible = false;
        // the next talk can start with the same line again, e.g. npcs that only have one line
        ForgetTalkLine();
        if (_plugin.Config is
            {
                TalkDialogueEnabled: true,
                TalkDialogueOverlayEnabled: true,
                TalkDialogueCloseWindowAutomatically: true
            })
        {
            _plugin.DialogueTranslationWindow.IsOpen = false;
        }
    }

    private void ForgetTalkLine()
    {
        _lastSpeakerName = "";
        _lastText = "";
    }

    private unsafe void TalkDrawHandler(AddonEvent type, AddonArgs args)
    {
        if (!_plugin.Config.TalkDialogueEnabled) return;

        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || !addon->IsVisible) return;
        _talkAddonVisible = true;

        var nameNode = addon->GetTextNodeById(2);
        var textNode = addon->GetTextNodeById(3);
        if (nameNode == null || textNode == null) return;

        var rawSpeakerName = DialogueText.ExtractDisplayedText(new ReadOnlySeStringSpan(nameNode->NodeText.StringPtr.Value));
        var rawText = DialogueText.ExtractDisplayedText(new ReadOnlySeStringSpan(textNode->NodeText.StringPtr.Value));
        var speakerName = DialogueText.NormaliseRenderedText(rawSpeakerName);
        var text = DialogueText.NormaliseRenderedText(rawText);
        if (string.IsNullOrWhiteSpace(text)) return;

        if (speakerName == _lastSpeakerName && text == _lastText) return;
        _lastSpeakerName = speakerName;
        _lastText = text;

        var sequence = Interlocked.Increment(ref _requestSequence);
        PublishSearchingState(speakerName, text);

        if (_plugin.Config is { TalkDialogueOverlayEnabled: true, TalkDialogueOpenWindowAutomatically: true })
        {
            _plugin.DialogueTranslationWindow.IsOpen = true;
        }

        StartTranslation(sequence, speakerName, text);
    }

    // translation pipeline
    // --------------------------------
    private void UpdateTranslation(TalkRequest request)
    {
        var (sequence, speakerName, text, player, inputLanguage, targetLanguage) = request;
        if (!_plugin.DialogueStoreProvider.TryGetStore(DialogueShardRequirement.ForTalk(inputLanguage, targetLanguage), out var dialogueStore))
        {
            if (sequence != Interlocked.Read(ref _requestSequence)) return;

            PublishState(new DialogueTranslationState
            {
                Status = _plugin.DialogueStoreProvider.IsPreparing
                    ? DialogueTranslationStatus.Loading
                    : DialogueTranslationStatus.NoData,
                SpeakerName = speakerName,
                SourceText = text,
            });
            return;
        }

        if (sequence != Interlocked.Read(ref _requestSequence)) return;

        var match = dialogueStore.Match(text, inputLanguage, targetLanguage, player.Name);

        if (sequence != Interlocked.Read(ref _requestSequence)) return;

        if (match == null)
        {
            PublishState(new DialogueTranslationState
            {
                Status = DialogueTranslationStatus.NotFound,
                SpeakerName = speakerName,
                SourceText = text,
            });
            return;
        }

        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Ok,
            SpeakerName = speakerName,
            SourceText = text,
            TargetTemplate = match.TargetTemplate,
            TargetText = match.TargetTemplate.Render(player.Profile),
            MatchKind = match.MatchKind,
            IsCertain = match.IsCertain,
            Key = match.Key,
        });
        _plugin.RecordLookup(
            BttLookupKey.NpcDialogue(match.Key),
            string.IsNullOrWhiteSpace(speakerName) ? "Unnamed NPC" : speakerName);
    }

    public string BuildReport(DialogueTranslationState state)
    {
        var package = _plugin.PackageHandler.Installed;
        var result = state.Status == DialogueTranslationStatus.Ok
            ? $"{(state.IsCertain ? "certain" : "uncertain")} {state.MatchKind} {state.Key}"
            : "not found";
        var plugin = typeof(BilingualTooltipsPlugin).Assembly.GetName().Version;
        var build = package?.BuildNumber.ToString() ?? "-";
        var gameVersion = package?.GameVersion ?? "-";
        var entries = package?.EntryCount.ToString("N0") ?? "-";
        var client = ClientGameTextReader.CurrentLanguage.ToPackageCode();
        var input = _plugin.Config.TalkDialogueInputLanguage.ResolveInput().ToPackageCode();
        var target = _plugin.Config.TalkDialogueTargetLanguage.ToPackageCode();
        return string.Join(
            '\n',
            "BTT dialogue report",
            $"plugin {plugin} | package build {build}, {gameVersion}, {entries} entries | client {client} | {input} > {target}",
            $"result: {result}",
            $"speaker: {state.SpeakerName}",
            $"text: {state.SourceText.Replace('\n', ' ')}");
    }

    public void RefreshCurrentTranslationRendering()
    {
        var state = State;
        if (state.Status != DialogueTranslationStatus.Ok) return;

        PublishState(state with { TargetText = state.TargetTemplate.Render(CurrentPlayer().Profile) });
    }

    private PlayerContext CurrentPlayer() => new(
        DialogueRenderProfile.Current(_plugin.Config),
        new DialoguePlayerName(Service.PlayerState.IsLoaded ? Service.PlayerState.CharacterName : ""));

    private readonly record struct PlayerContext(DialogueRenderProfile Profile, DialoguePlayerName Name);

    private readonly record struct TalkRequest(
        long Sequence,
        string SpeakerName,
        string Text,
        PlayerContext Player,
        BttLanguage InputLanguage,
        BttLanguage TargetLanguage);

    private void SetTalkRequirement()
    {
        if (!_plugin.Config.TalkDialogueEnabled)
        {
            ClearTalkRequirement();
            return;
        }

        _plugin.DialogueStoreProvider.SetRequirement(
            DialogueStoreProvider.TalkRuntimeConsumer,
            DialogueShardRequirement.ForTalk(
                _plugin.Config.TalkDialogueInputLanguage,
                _plugin.Config.TalkDialogueTargetLanguage));
    }

    private void ClearTalkRequirement()
    {
        _observedStoreGeneration = _plugin.DialogueStoreProvider.Generation;
        _plugin.DialogueStoreProvider.ClearRequirement(DialogueStoreProvider.TalkRuntimeConsumer);
        Interlocked.Increment(ref _requestSequence);
        PublishIdleState();
        ForgetTalkLine();
    }

    private bool TryCreateCurrentTalkTranslationRequest(out long sequence, out string speakerName, out string text)
    {
        sequence = 0;
        speakerName = _lastSpeakerName;
        text = _lastText;

        if (!_plugin.Config.TalkDialogueEnabled
            || !_talkAddonVisible
            || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        sequence = Interlocked.Increment(ref _requestSequence);
        return true;
    }
}
