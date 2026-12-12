using System;
using Godot;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The shipped host catalogue (<c>res://data/voices.json</c>) and the sample-line bank (<c>res://data/sample_lines.json</c>).
/// The export preset includes <c>*.json</c>, so both files are in the PCK of the installer build and of the quick update.
/// A file that is missing or does not parse gives null (logged once): the picker then shows nothing and the hosts stay off.
/// </summary>
public static class BroadcastData
{
    public const string VoicesPath = "res://data/voices.json", SamplesPath = "res://data/sample_lines.json";

    private static VoiceCatalogue? _voices;
    private static SampleLines? _samples;
    private static bool _triedVoices, _triedSamples;

    public static VoiceCatalogue? Voices
    {
        get
        {
            if (_triedVoices) return _voices;
            _triedVoices = true;
            try
            {
                if (!Godot.FileAccess.FileExists(VoicesPath)) throw new System.IO.FileNotFoundException(VoicesPath);
                _voices = VoiceCatalogue.Parse(Godot.FileAccess.GetFileAsString(VoicesPath));
                Log.Info("broadcast", $"voice catalogue: {_voices.Voices.Count} voices");
            }
            catch (Exception e) { Log.Warn("broadcast", "voice catalogue not loaded: " + e.Message); _voices = null; }
            return _voices;
        }
    }

    public const string EvergreenPath = "res://data/evergreen.json";
    private static EvergreenBank? _evergreen;
    private static bool _triedEvergreen;

    /// <summary>The shipped evergreen trivia (<c>res://data/evergreen.json</c>); an empty bank when the file is missing, so the hosts simply have less to say.</summary>
    public static EvergreenBank Evergreen
    {
        get
        {
            if (_triedEvergreen) return _evergreen ?? EvergreenBank.Empty;
            _triedEvergreen = true;
            try
            {
                if (!Godot.FileAccess.FileExists(EvergreenPath)) throw new System.IO.FileNotFoundException(EvergreenPath);
                _evergreen = EvergreenBank.Parse(Godot.FileAccess.GetFileAsString(EvergreenPath));
                Log.Info("broadcast", $"evergreen trivia: {_evergreen.Count("zh-TW")} zh-TW, {_evergreen.Count("en")} en");
            }
            catch (Exception e) { Log.Warn("broadcast", "evergreen trivia not loaded: " + e.Message); _evergreen = null; }
            return _evergreen ?? EvergreenBank.Empty;
        }
    }

    public static SampleLines? Samples
    {
        get
        {
            if (_triedSamples) return _samples;
            _triedSamples = true;
            try
            {
                if (!Godot.FileAccess.FileExists(SamplesPath)) throw new System.IO.FileNotFoundException(SamplesPath);
                _samples = SampleLines.Parse(Godot.FileAccess.GetFileAsString(SamplesPath));
                Log.Info("broadcast", $"sample lines: {_samples.Count("zh-TW")} zh-TW, {_samples.Count("en")} en");
            }
            catch (Exception e) { Log.Warn("broadcast", "sample lines not loaded: " + e.Message); _samples = null; }
            return _samples;
        }
    }
}
