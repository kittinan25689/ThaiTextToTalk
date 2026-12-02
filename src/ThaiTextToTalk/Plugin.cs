using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Microsoft.Data.Sqlite;

namespace ThaiTextToTalk;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/thaittt";
    private readonly IFramework framework;
    private readonly IGameGui gui;
    private readonly IClientState client;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly TranslationCache cache;
    private readonly AzureSpeech speech = new();
    private readonly string dbPath;
    private CancellationTokenSource? active;
    private Task? activeTask;
    private Dialogue? candidate, current;
    private long nextPoll;
    private int stableTicks;
    private bool enabled;
    private bool disposed;
    private string voice = "th-TH-PremwadeeNeural";

    public string Name => "ThaiTextToTalk";

    public Plugin(IDalamudPluginInterface pi, IFramework framework, IGameGui gui,
        IClientState client, ICommandManager commands, IChatGui chat, IPluginLog log)
    {
        this.framework = framework; this.gui = gui; this.client = client;
        this.commands = commands; this.chat = chat; this.log = log;
        dbPath = Environment.GetEnvironmentVariable("THAITTT_ECHO_DB") ??
            Path.GetFullPath(Path.Combine(pi.GetPluginConfigDirectory(), "..", "Echoglossian", "Echoglossian.db"));
        int? engine = int.TryParse(Environment.GetEnvironmentVariable("THAITTT_ECHO_ENGINE"), out var id) ? id : null;
        cache = new TranslationCache(dbPath, engine);
        commands.AddHandler(Command, new CommandInfo(OnCommand) { HelpMessage = "on | off | stop | test | female | male | achara | status" });
        framework.Update += OnUpdate;
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "on":
                if (!speech.IsConfigured) { chat.Print("[ThaiTTT] Configure Azure Speech first."); return; }
                enabled = true; Reset(); chat.Print("[ThaiTTT] Enabled."); break;
            case "off": enabled = false; Reset(); chat.Print("[ThaiTTT] Disabled."); break;
            case "stop": CancelActive(); break; // suppress the current line until it changes
            case "female": voice = "th-TH-PremwadeeNeural"; chat.Print("[ThaiTTT] Premwadee selected."); break;
            case "male": voice = "th-TH-NiwatNeural"; chat.Print("[ThaiTTT] Niwat selected."); break;
            case "achara": voice = "th-TH-AcharaNeural"; chat.Print("[ThaiTTT] Achara selected."); break;
            case "test":
                if (!speech.IsConfigured) { chat.Print("[ThaiTTT] Configure Azure Speech first."); return; }
                Start(token => speech.SpeakAsync("สวัสดี นักรบแห่งแสง ยินดีต้อนรับสู่การผจญภัยครั้งใหม่", voice, token)); break;
            default:
                chat.Print($"[ThaiTTT] Enabled: {enabled}; Azure: {speech.IsConfigured}; DB: {File.Exists(dbPath)}; Voice: {voice}");
                chat.Print("[ThaiTTT] /thaittt on | off | stop | test | female | male | achara | status"); break;
        }
    }

    private void OnUpdate(IFramework _)
    {
        if (disposed || !enabled) return;
        var now = Environment.TickCount64;
        if (now < nextPoll) return;
        nextPoll = now + 150;
        try
        {
            var lang = (int)client.ClientLanguage switch
            {
                0 => "ja", 1 => "en", 2 => "de", 3 => "fr", 4 => "chs", 5 => "cht", 6 => "ko", 7 => "tc", _ => ""
            };
            var visible = lang.Length == 0 ? null : ReadDialogue("Talk", 2, 3, lang) ?? ReadDialogue("_BattleTalk", 4, 6, lang);
            if (visible != candidate)
            {
                candidate = visible; stableTicks = 1;
                // Interrupt old speech immediately when a new line appears.
                if (visible != current) CancelActive();
                return;
            }
            stableTicks = Math.Min(stableTicks + 1, 2);
            if (stableTicks < 2 || visible == current) return;
            current = visible;
            CancelActive();
            if (visible is null) return;
            var selectedVoice = voice;
            Start(token => LookupAndSpeakAsync(visible, selectedVoice, token));
        }
        catch (Exception ex) { log.Warning($"[ThaiTTT] Dialogue read failed: {ex.GetType().Name}"); Reset(); }
    }

    // All game pointers are accessed only on the framework thread; no pointers leave this method.
    private unsafe Dialogue? ReadDialogue(string surface, uint nameId, uint textId, string language)
    {
        var ptr = gui.GetAddonByName(surface);
        if (ptr.Address == IntPtr.Zero) return null;
        var addon = (AtkUnitBase*)ptr.Address;
        if (!addon->IsVisible) return null;
        var message = ReadNode(addon->GetTextNodeById(textId));
        if (string.IsNullOrWhiteSpace(message)) return null;
        return new Dialogue(surface, ReadNode(addon->GetTextNodeById(nameId)), message, language);
    }

    private static unsafe string ReadNode(AtkTextNode* node) => node == null || node->NodeText.IsEmpty
        ? "" : node->NodeText.StringPtr.AsDalamudSeString().TextValue;

    private async Task LookupAndSpeakAsync(Dialogue dialogue, string selectedVoice, CancellationToken token)
    {
        // Use only Echoglossian's persisted translations, never the original game text.
        var deadline = Environment.TickCount64 + 15000;
        while (Environment.TickCount64 < deadline)
        {
            token.ThrowIfCancellationRequested();
            string? translated = null;
            try { translated = cache.Find(dialogue); }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6) { /* transient busy/locked */ }
            if (translated is not null)
            {
                token.ThrowIfCancellationRequested();
                await speech.SpeakAsync(translated, selectedVoice, token).ConfigureAwait(false);
                return;
            }
            await Task.Delay(350, token).ConfigureAwait(false);
        }
        log.Debug("[ThaiTTT] No matching cached Thai translation for current line.");
    }

    private void Start(Func<CancellationToken, Task> operation)
    {
        CancelActive();
        var source = new CancellationTokenSource();
        active = source;
        activeTask = Task.Run(async () =>
        {
            try { await operation(source.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { }
            catch (Exception ex) { log.Warning($"[ThaiTTT] Speech operation failed: {ex.GetType().Name}: {ex.Message}"); }
        });
    }

    private void CancelActive()
    {
        var source = active; var task = activeTask;
        active = null; activeTask = null;
        if (source is null) return;
        source.Cancel();
        if (task is null) source.Dispose();
        else _ = task.ContinueWith(_ => source.Dispose(), TaskScheduler.Default);
    }

    private void Reset() { CancelActive(); candidate = current = null; stableTicks = 0; }

    public void Dispose()
    {
        disposed = true;
        framework.Update -= OnUpdate;
        commands.RemoveHandler(Command);
        Reset();
    }
}
