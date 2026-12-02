using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using System.Numerics;

namespace ThaiTextToTalk;

internal sealed class SettingsWindow : Window
{
    private readonly Plugin plugin;
    private readonly Settings settings;
    private string key = "";
    private string[] localVoices = [];
    private string voiceStatus = "Click Detect voices to check installed Thai SAPI voices.";

    public SettingsWindow(Plugin plugin, Settings settings) : base("ThaiTextToTalk Settings###ThaiTTT")
    {
        this.plugin = plugin;
        this.settings = settings;
        Size = new Vector2(590, 700);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        ImGui.TextWrapped("Reads Thai translations from Echoglossian. No original game text is sent to TTS.");
        ImGui.Separator();
        var enabled = settings.Enabled;
        if (ImGui.Checkbox("Enable automatic speech", ref enabled)) plugin.SetEnabled(enabled);
        if (ImGui.RadioButton("Windows (offline, no API key)", settings.Engine == "Windows"))
        { settings.Engine = "Windows"; plugin.ApplySettings(); }
        if (ImGui.RadioButton("Azure Neural Speech (online)", settings.Engine == "Azure"))
        { settings.Engine = "Azure"; plugin.ApplySettings(); }
        if (settings.Engine == "Windows")
        {
            if (ImGui.Button("Detect voices"))
            {
                try { localVoices = WindowsSpeech.Voices(); voiceStatus = localVoices.Length == 0 ? "No Thai SAPI voice found. Install a Thai speech voice in Windows Settings, or use Azure." : $"Found {localVoices.Length} Thai voice(s)."; }
                catch { voiceStatus = "Unable to enumerate Windows speech voices."; }
            }
            ImGui.TextWrapped(voiceStatus);
            if (ImGui.BeginCombo("Thai voice", string.IsNullOrEmpty(settings.WindowsVoice) ? "Automatic" : settings.WindowsVoice))
            {
                if (ImGui.Selectable("Automatic", string.IsNullOrEmpty(settings.WindowsVoice))) { settings.WindowsVoice = ""; plugin.ApplySettings(); }
                foreach (var voice in localVoices)
                    if (ImGui.Selectable(voice, settings.WindowsVoice == voice)) { settings.WindowsVoice = voice; plugin.ApplySettings(); }
                ImGui.EndCombo();
            }
        }
        else
        {
            var region = settings.Region;
            if (ImGui.InputText("Azure region", ref region, 80)) settings.Region = region;
            ImGui.InputText("New API key", ref key, 512, ImGuiInputTextFlags.Password);
            if (ImGui.Button("Save Azure credentials"))
            {
                plugin.SaveCredentials(key);
                key = "";
            }
            ImGui.SameLine();
            if (ImGui.Button("Clear saved key")) plugin.ClearCredentials();
            ImGui.TextWrapped(string.IsNullOrEmpty(settings.GetKey()) ? "No Azure key available." : "Azure key available (hidden).");
            if (ImGui.BeginCombo("Neural voice", settings.AzureVoice))
            {
                foreach (var voice in new[] { "th-TH-PremwadeeNeural", "th-TH-NiwatNeural", "th-TH-AcharaNeural" })
                    if (ImGui.Selectable(voice, settings.AzureVoice == voice)) { settings.AzureVoice = voice; plugin.ApplySettings(); }
                ImGui.EndCombo();
            }
            ImGui.TextWrapped("Azure receives translated dialogue and may charge for synthesis. Keys are encrypted for this Windows user.");
        }
        var volume = settings.Volume;
        if (ImGui.SliderInt("Volume", ref volume, 0, 100)) { settings.Volume = volume; plugin.ApplySettings(false); }
        var rate = settings.Rate;
        if (ImGui.SliderInt("Speed", ref rate, -5, 5)) { settings.Rate = rate; plugin.ApplySettings(false); }
        ImGui.Separator();
        ImGui.TextWrapped("Echoglossian integration");
        if (ImGui.BeginCombo("Translation source", settings.UseIpc ? "Experimental IPC" : settings.InputMode))
        {
            foreach (var mode in new[] { "Database", "Clipboard", "Hybrid" })
                if (ImGui.Selectable(mode, !settings.UseIpc && settings.InputMode == mode))
                { settings.UseIpc = false; settings.InputMode = mode; plugin.ApplySettings(); }
            ImGui.EndCombo();
        }
        ImGui.TextWrapped("Clipboard / Hybrid: enable Automatically copy the last translation to the Plugin Clipboard in Echoglossian.");
        ImGui.TextWrapped("Opt-in: reads new clipboard values only during visible dialogue. Only matching Thai Echoglossian records are spoken; other contents are ignored, never logged or sent. Azure sends the accepted translation to Azure.");
        ImGui.TextWrapped(plugin.ClipboardStatus);
        var path = settings.DbPath;
        if (ImGui.InputText("Database override", ref path, 1024)) settings.DbPath = path;
        if (ImGui.Button("Apply / Save settings")) plugin.ApplySettings();
        ImGui.TextWrapped(plugin.DatabaseStatus);
        ImGui.TextWrapped("If voice test works but dialogue is silent, check the translation source and Thai overlay.");
        var ipc = settings.UseIpc;
        if (ImGui.Checkbox("Experimental IPC (requires compatible publisher)", ref ipc))
        { settings.UseIpc = ipc; plugin.ApplySettings(); }
        ImGui.TextWrapped("Leave IPC OFF with stock Echoglossian. Enable Thai Talk / BattleTalk overlay. Cached or runtime-only translations may not trigger clipboard updates. Hybrid falls back to the database.");
        if (ImGui.Button("Test Thai voice")) plugin.TestSpeech();
        ImGui.SameLine();
        if (ImGui.Button("Stop")) plugin.StopSpeech();
        ImGui.TextWrapped("Status: " + plugin.Status);
    }
}
