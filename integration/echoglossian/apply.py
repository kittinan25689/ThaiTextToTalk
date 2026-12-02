"""Apply the independently authored TTS extension to a LOCAL Echoglossian checkout.

No upload/push/release is performed. Requires permission to distribute any
modified upstream code; upstream licensing notices are inconsistent.
Run from any directory: python apply.py PATH_TO_ECHOGLOSSIAN
"""
from pathlib import Path
import re
import sys

KIT = Path(__file__).resolve().parent
PIN = "a2ac7b3bf248a8397fd3bb9d09a978b7b3a200e1"


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError(f"Expected exactly one anchor: {old!r}")
    return text.replace(old, new, 1)


def transform_handler(text, surface):
    anchor = "      string translatedText)\n  {\n    var resolvedOverlayName"
    publish = (
        "      string translatedText)\n  {\n"
        f'    global::EchoglossianThaiVoice.VoiceRuntime.Publish("{surface}", this.activeRequestId, originalText,\n'
        "        RuntimeLanguageHelper.GetConfiguredTargetLanguageCode(this.config.Lang), translatedText);\n"
        "    var resolvedOverlayName"
    )
    text = once(text, anchor, publish)
    # Cancel when the source request changes or an overlay is cleared.
    for pattern, call in [
        (r"^([ \t]*)this\.activeRequestId\+\+;", f'global::EchoglossianThaiVoice.VoiceRuntime.Clear("{surface}");'),
        (r"^([ \t]*)this\.clearOverlay\(\);", f'global::EchoglossianThaiVoice.VoiceRuntime.Clear("{surface}");'),
    ]:
        text, count = re.subn(pattern, lambda m: m.group(1) + call + "\n" + m.group(0), text, flags=re.M)
        if count == 0:
            raise ValueError(f"Missing lifecycle anchor for {surface}")
    return text


def transform_plugin(text):
    text = once(text, "    PluginInterface.UiBuilder.Draw += this.BuildUi;",
                "    PluginInterface.UiBuilder.Draw += this.BuildUi;\n"
                "    global::EchoglossianThaiVoice.VoiceRuntime.Initialize(PluginInterface, CommandManager);")
    return once(text, "    this.startupAudit.Mark(PluginStartupStage.DisposeStarted);",
                "    global::EchoglossianThaiVoice.VoiceRuntime.Shutdown();\n"
                "    this.startupAudit.Mark(PluginStartupStage.DisposeStarted);")


def transform_project(text):
    anchor = '<PackageReference Include="System.Drawing.Common" Version="10.0.10" />'
    return once(text, anchor, anchor + '\n    <PackageReference Include="System.Speech" Version="10.0.0" />\n'
                                     '    <PackageReference Include="NAudio" Version="2.2.1" />')


def main():
    root = Path(sys.argv[1]).resolve()
    targets = {}
    for name in ("Talk", "BattleTalk"):
        p = root / "NativeUI/AddonHandlers/Talk" / (name + "Handler.cs")
        targets[p] = transform_handler(p.read_text(encoding="utf-8-sig"), name)
    p = root / "Echoglossian.cs"
    targets[p] = transform_plugin(p.read_text(encoding="utf-8-sig"))
    p = root / "Echoglossian.csproj"
    targets[p] = transform_project(p.read_text(encoding="utf-8-sig"))
    destination = root / "ThaiVoice"
    if destination.exists():
        raise ValueError("ThaiVoice already exists; use a clean checkout.")
    # Validate every anchor before modifying any file.
    for p in targets:
        if "EchoglossianThaiVoice.VoiceRuntime" in p.read_text(encoding="utf-8-sig"):
            raise ValueError("Already patched; use a clean checkout.")
    for p, contents in targets.items():
        p.write_text(contents, encoding="utf-8")
    destination.mkdir()
    for source in (KIT / "Voice").glob("*.cs"):
        (destination / source.name).write_bytes(source.read_bytes())
    print("Local integration applied. Build Echoglossian.csproj and test via /eglotts.")
    print("Do not distribute modified upstream source or binaries until license is clarified.")


if __name__ == "__main__":
    main()
