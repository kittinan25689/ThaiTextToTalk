using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Ipc;
using System.Collections.Concurrent;
using System.Text.Json;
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
    private TranslationCache cache;
    private readonly IDalamudPluginInterface pi;
    private readonly Settings settings;
    private readonly WindowSystem windows = new("ThaiTextToTalk");
    private readonly SettingsWindow settingsWindow;
    private readonly ICallGateSubscriber<string, object> ipc;
    private readonly ConcurrentQueue<string> ipcEvents = new();
    private string? lastIpcId;
    private volatile string status = "Ready";
    internal string Status => status;
    private readonly AzureSpeech speech = new();
    private string dbPath;
    private readonly string defaultDbPath;
    private readonly int? engine;
    private CancellationTokenSource? active;
    private Task? activeTask;
    private Dialogue? candidate, current;
    private long nextPoll;
    private int stableTicks;
    private volatile bool disposed;
    private bool manualTest;
    private uint clipboardSequence;
    private ClipboardTranslation? pendingClipboard;
    private TaskCompletionSource<string>? clipboardSignal;
    private string clipboardStatus = "Clipboard disabled";
    internal string ClipboardStatus => clipboardStatus;
    private bool UsesClipboard => settings.InputMode is "Clipboard" or "Hybrid";

    public string Name => "ThaiTextToTalk";

    public Plugin(IDalamudPluginInterface pi, IFramework framework, IGameGui gui,
        IClientState client, ICommandManager commands, IChatGui chat, IPluginLog log)
    {
        this.framework = framework; this.gui = gui; this.client = client;
        this.commands = commands; this.chat = chat; this.log = log;
        this.pi = pi;
        var saved = pi.GetPluginConfig() as Settings;
        settings = saved ?? new Settings();
        if (saved is null && string.IsNullOrEmpty(settings.ProtectedKey) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("THAITTT_AZURE_KEY")) && settings.Engine == "Windows")
        { settings.Engine = "Azure"; settings.Region = Environment.GetEnvironmentVariable("THAITTT_AZURE_REGION") ?? settings.Region; }
        defaultDbPath = Environment.GetEnvironmentVariable("THAITTT_ECHO_DB") ??
            Path.GetFullPath(Path.Combine(pi.GetPluginConfigDirectory(), "..", "Echoglossian", "Echoglossian.db"));
        dbPath = string.IsNullOrWhiteSpace(settings.DbPath) ? defaultDbPath : settings.DbPath;
        engine = int.TryParse(Environment.GetEnvironmentVariable("THAITTT_ECHO_ENGINE"), out var id) ? id : null;
        cache = new TranslationCache(dbPath, engine);
        settingsWindow = new SettingsWindow(this, settings);
        windows.AddWindow(settingsWindow);
        pi.UiBuilder.Draw += windows.Draw;
        pi.UiBuilder.OpenConfigUi += OpenSettings;
        pi.UiBuilder.OpenMainUi += OpenSettings;
        ipc = pi.GetIpcSubscriber<string, object>("ThaiTextToTalk.Dialogue.v1");
        ipc.Subscribe(OnIpc);
        commands.AddHandler(Command, new CommandInfo(OnCommand) { HelpMessage = "config | on | off | stop | test | female | male | achara | status" });
        ResetClipboard();
        framework.Update += OnUpdate;
    }

    private void OpenSettings() => settingsWindow.IsOpen = true;
    internal string DatabaseStatus => File.Exists(dbPath) ? "Echoglossian database found." : "Database not found. Check Echoglossian or set a full database path.";
    internal void SetEnabled(bool value) { settings.Enabled = value; ApplySettings(); }
    internal void StopSpeech() { CancelActive(); pendingClipboard = null; clipboardSignal = null; status = "Stopped"; }
    internal void ApplySettings(bool restart = true)
    {
        dbPath = string.IsNullOrWhiteSpace(settings.DbPath) ? defaultDbPath : settings.DbPath.Trim();
        cache = new TranslationCache(dbPath, engine);
        if (restart) Reset();
        try { pi.SavePluginConfig(settings); } catch { status = "Could not save settings."; }
    }
    internal void SaveCredentials(string key)
    {
        try { if (!string.IsNullOrWhiteSpace(key)) settings.SetKey(key); ApplySettings(); }
        catch { status = "Could not encrypt credentials."; }
    }
    internal void ClearCredentials() { settings.ProtectedKey = ""; ApplySettings(); }
    internal void TestSpeech()
    {
        var options = settings.Snapshot();
        if (!options.Ready) { status = "Configure Azure key and region."; return; }
        Start(token => SpeakAsync("สวัสดี นักรบแห่งแสง ยินดีต้อนรับสู่การผจญภัยครั้งใหม่", options, token));
        manualTest = true;
    }

    private Task SpeakAsync(string text, SpeechOptions options, CancellationToken token)
    {
        if (!ThaiText.ContainsThai(text)) return Task.CompletedTask;
        status = "Speaking Thai";
        return options.Engine == "Windows" ? WindowsSpeech.SpeakAsync(text, options, token) : speech.SpeakAsync(text, options, token);
    }

    private void OnIpc(string json)
    {
        if (disposed || json is null || json.Length > 32000) return;
        if (ipcEvents.Count < 100) ipcEvents.Enqueue(json);
    }

    private void ProcessIpc()
    {
        while (ipcEvents.TryDequeue(out var json))
        {
            if (!settings.Enabled || !settings.UseIpc) continue;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var id = root.GetProperty("lineId").GetString();
                if (root.GetProperty("kind").GetString() == "clear")
                { if (id == lastIpcId) { lastIpcId = null; StopSpeech(); } continue; }
                if (root.GetProperty("kind").GetString() != "dialogue" || root.GetProperty("language").GetString() != "th") continue;
                var text = root.GetProperty("text").GetString();
                if (string.IsNullOrWhiteSpace(id) || id == lastIpcId || string.IsNullOrWhiteSpace(text) || !ThaiText.ContainsThai(text)) continue;
                var options = settings.Snapshot();
                if (!options.Ready) { status = "Configure speech engine."; continue; }
                lastIpcId = id;
                Start(token => SpeakAsync(text, options, token));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        }
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "on": SetEnabled(true); chat.Print("[ThaiTTT] Enabled."); break;
            case "off": SetEnabled(false); chat.Print("[ThaiTTT] Disabled."); break;
            case "stop": StopSpeech(); break;
            case "female": settings.Engine = "Azure"; settings.AzureVoice = "th-TH-PremwadeeNeural"; ApplySettings(); break;
            case "male": settings.Engine = "Azure"; settings.AzureVoice = "th-TH-NiwatNeural"; ApplySettings(); break;
            case "achara": settings.Engine = "Azure"; settings.AzureVoice = "th-TH-AcharaNeural"; ApplySettings(); break;
            case "test": TestSpeech(); break;
            case "status": chat.Print($"[ThaiTTT] Enabled: {settings.Enabled}; Engine: {settings.Engine}; Input: {settings.InputMode}; {DatabaseStatus}; {ClipboardStatus}; {Status}"); break;
            default: OpenSettings(); break;
        }
    }

    private void OnUpdate(IFramework frameworkContext)
    {
        if (disposed) return;
        if (manualTest)
        {
            if (UsesClipboard) clipboardSequence = WindowsClipboard.GetClipboardSequenceNumber();
            if (activeTask is { IsCompleted: false }) return;
            manualTest = false;
            while (ipcEvents.TryDequeue(out _)) { }
        }
        ProcessIpc();
        if (!settings.Enabled || settings.UseIpc) return;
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
                pendingClipboard = null;
                clipboardSignal = null;
                // Interrupt old speech immediately when a new line appears.
                if (visible != current) CancelActive();
                ObserveClipboard(visible);
                return;
            }
            ObserveClipboard(visible);
            stableTicks = Math.Min(stableTicks + 1, 2);
            if (stableTicks < 2 || visible == current) return;
            current = visible;
            CancelActive();
            if (visible is null) return;
            var options = settings.Snapshot();
            if (!options.Ready) { status = "Configure speech engine."; return; }
            var lookup = cache;
            var mode = settings.InputMode;
            clipboardSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (pendingClipboard is { } record && record.Matches(visible))
                clipboardSignal.TrySetResult(record.Text);
            pendingClipboard = null;
            var incoming = clipboardSignal.Task;
            Start(token => LookupAndSpeakAsync(visible, lookup, mode, incoming, options, token));
        }
        catch (Exception ex) { log.Warning($"[ThaiTTT] Dialogue read failed: {ex.GetType().Name}"); Reset(); }
    }

    private void ResetClipboard()
    {
        pendingClipboard = null;
        clipboardSignal = null;
        if (UsesClipboard && settings.Enabled && !settings.UseIpc)
        {
            // Ignore clipboard text copied before enabling the feature.
            clipboardSequence = WindowsClipboard.GetClipboardSequenceNumber();
            clipboardStatus = "Waiting for a new matching Echoglossian clipboard record";
        }
        else clipboardStatus = "Clipboard disabled";
    }

    private void ObserveClipboard(Dialogue? visible)
    {
        if (!UsesClipboard) return;
        var sequence = WindowsClipboard.GetClipboardSequenceNumber();
        if (sequence == clipboardSequence) return;
        if (visible is null) { clipboardSequence = sequence; return; }
        if (!WindowsClipboard.TryRead(out var raw)) return;
        // Do not mark a concurrently replaced clipboard as consumed.
        if (sequence != WindowsClipboard.GetClipboardSequenceNumber()) return;
        clipboardSequence = sequence;
        var record = raw is null ? null : ClipboardTranslation.Parse(raw);
        if (record is null || !record.Matches(visible))
        {
            clipboardStatus = "New clipboard value ignored (not a matching Thai dialogue)";
            return;
        }
        clipboardStatus = "Matched Echoglossian Thai clipboard record";
        if (visible == current && clipboardSignal is not null)
            clipboardSignal.TrySetResult(record.Text);
        else pendingClipboard = record;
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

    private async Task LookupAndSpeakAsync(Dialogue dialogue, TranslationCache lookup, string mode, Task<string> incoming, SpeechOptions options, CancellationToken token)
    {
        status = "Waiting for Echoglossian Thai translation";
        var start = Environment.TickCount64;
        var deadline = start + 30000;
        string? translated = null;
        // One worker owns this visible line: first valid result wins, never both.
        while (Environment.TickCount64 < deadline)
        {
            token.ThrowIfCancellationRequested();
            if (mode != "Database" && incoming.IsCompletedSuccessfully)
                translated = incoming.Result;
            if (translated is null && mode != "Clipboard" &&
                (mode != "Hybrid" || Environment.TickCount64 - start >= 700))
            {
                try { translated = lookup.Find(dialogue); }
                catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6) { }
                catch (SqliteException) when (mode == "Hybrid") { /* clipboard still usable */ }
            }
            if (translated is not null)
            {
                token.ThrowIfCancellationRequested();
                await SpeakAsync(translated, options, token).ConfigureAwait(false);
                return;
            }
            var delay = Task.Delay(250, token);
            if (mode == "Database") await delay.ConfigureAwait(false);
            else await Task.WhenAny(incoming, delay).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        status = "No matching Thai translation. Check Echoglossian clipboard / database settings.";
        log.Debug("[ThaiTTT] No matching translation for current line.");
    }

    private void Start(Func<CancellationToken, Task> operation)
    {
        CancelActive();
        var source = new CancellationTokenSource();
        active = source;
        activeTask = Task.Run(async () =>
        {
            try { await operation(source.Token).ConfigureAwait(false); if (!source.IsCancellationRequested && status == "Speaking Thai") status = "Ready"; }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { }
            catch (Exception ex) { if (!source.IsCancellationRequested) status = ex is InvalidOperationException ? ex.Message : $"Speech failed: {ex.GetType().Name}"; log.Warning($"[ThaiTTT] Speech operation failed: {ex.GetType().Name}"); }
        });
    }

    private void CancelActive()
    {
        manualTest = false;
        var source = active; var task = activeTask;
        active = null; activeTask = null;
        if (source is null) return;
        source.Cancel();
        if (task is null) source.Dispose();
        else _ = task.ContinueWith(_ => source.Dispose(), TaskScheduler.Default);
    }

    private void Reset() { CancelActive(); candidate = current = null; stableTicks = 0; lastIpcId = null; ResetClipboard(); while (ipcEvents.TryDequeue(out _)) { } }

    public void Dispose()
    {
        disposed = true;
        framework.Update -= OnUpdate;
        ipc.Unsubscribe(OnIpc);
        pi.UiBuilder.Draw -= windows.Draw;
        pi.UiBuilder.OpenConfigUi -= OpenSettings;
        pi.UiBuilder.OpenMainUi -= OpenSettings;
        windows.RemoveAllWindows();
        commands.RemoveHandler(Command);
        Reset();
    }
}
