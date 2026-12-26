using System.IO;
using System.Media;
using System.Text.Json;

namespace Wsoc.App.Services;

/// <summary>
/// Pure .NET synthesized audio effects engine (zero external MP3/WAV dependencies).
/// Generates crisp, warm, clearly audible desktop UI sounds in memory with:
/// - 16 ms lead-in silence so Windows WASAPI DAC fade-in never clips the attack
/// - Soft-limiter peak normalization (-6 to -10 dBFS) for laptop speakers & headphones
/// - Thread-safe serialized winmm playback + click debounce + priority protection
/// - Audible confirmation tone when toggling SFX ON or OFF
/// </summary>
public sealed class SoundService
{
    private sealed class UiPrefs
    {
        public bool SoundEnabled { get; set; } = true;
        public bool RocketCursorEnabled { get; set; } = true;
    }

    private const int SampleRate = 44100;
    private const int LeadInPadSamples = 706; // ~16 ms silent pad so DAC wake-up doesn't swallow attack

    private readonly string _prefsPath;
    private readonly object _playLock = new();
    private readonly object _winmmLock = new();
    private readonly byte[] _startupWav;
    private readonly byte[] _shutdownWav;
    private readonly byte[] _clickWav;
    private readonly byte[] _toggleOnWav;
    private readonly byte[] _toggleOffWav;
    private readonly byte[] _scanStartWav;
    private readonly byte[] _successWav;
    private readonly byte[] _warnWav;
    private readonly byte[] _cancelWav;

    private bool _silentForSession;
    private DateTime _lastClickUtc = DateTime.MinValue;
    private DateTime _activeUntilUtc = DateTime.MinValue;
    private int _activePriority;

    public bool SoundEnabled { get; private set; } = true;
    public bool RocketCursorEnabled { get; private set; } = true;

    public SoundService()
    {
        var baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSOC");
        try { Directory.CreateDirectory(baseDir); } catch { }
        _prefsPath = Path.Combine(baseDir, "ui_prefs.json");
        LoadPrefs();

        // Warm harmonic chimes normalized to clear, pleasant modern desktop UI volume
        _startupWav = BuildChordSequenceWav([(523.25, 0.11, 0.42), (659.25, 0.11, 0.40), (783.99, 0.14, 0.38), (1046.50, 0.30, 0.34)], targetPeak: 0.48);
        _shutdownWav = BuildChordSequenceWav([(783.99, 0.10, 0.36), (659.25, 0.11, 0.33), (523.25, 0.24, 0.30)], targetPeak: 0.42);
        _clickWav = BuildToneWav(1180.0, 0.070, 0.32, freqEnd: 1760.0, targetPeak: 0.30);
        _toggleOnWav = BuildChordSequenceWav([(659.25, 0.075, 0.40), (987.77, 0.16, 0.38)], targetPeak: 0.44);
        _toggleOffWav = BuildChordSequenceWav([(880.00, 0.075, 0.38), (523.25, 0.18, 0.34)], targetPeak: 0.42);
        _scanStartWav = BuildChordSequenceWav([(440.0, 0.08, 0.36), (659.25, 0.13, 0.36)], targetPeak: 0.40);
        _successWav = BuildChordSequenceWav([(659.25, 0.09, 0.40), (880.0, 0.12, 0.40), (1174.66, 0.24, 0.36)], targetPeak: 0.46);
        _warnWav = BuildChordSequenceWav([(392.0, 0.11, 0.40), (329.63, 0.20, 0.36)], targetPeak: 0.42);
        _cancelWav = BuildChordSequenceWav([(523.25, 0.08, 0.36), (349.23, 0.16, 0.34)], targetPeak: 0.38);
    }

    public void SetSilentForSession(bool silent) => _silentForSession = silent;

    public void SetSoundEnabled(bool enabled)
    {
        SoundEnabled = enabled;
        SavePrefs();
    }

    public void SetRocketCursorEnabled(bool enabled)
    {
        RocketCursorEnabled = enabled;
        SavePrefs();
    }

    public void PlayStartup() => PlayAsync(_startupWav, priority: 3, durationMs: 700);
    public void PlayClick() => PlayAsync(_clickWav, priority: 1, durationMs: 85, debounceMs: 45);
    public void PlayToggle(bool isOn) => PlayAsync(isOn ? _toggleOnWav : _toggleOffWav, priority: 3, durationMs: 260);
    public void PlayToggleConfirmation(bool isOn) => PlayAsync(isOn ? _toggleOnWav : _toggleOffWav, priority: 4, durationMs: 260, ignoreMute: true);
    public void PlayScanStart() => PlayAsync(_scanStartWav, priority: 2, durationMs: 260);
    public void PlaySuccess() => PlayAsync(_successWav, priority: 3, durationMs: 500);
    public void PlayWarning() => PlayAsync(_warnWav, priority: 3, durationMs: 360);
    public void PlayCancel() => PlayAsync(_cancelWav, priority: 3, durationMs: 280);

    public void PlayShutdownSync()
    {
        if (!SoundEnabled || _silentForSession) return;
        try
        {
            lock (_winmmLock)
            {
                using var ms = new MemoryStream(_shutdownWav);
                using var sp = new SoundPlayer(ms);
                sp.PlaySync();
            }
        }
        catch { }
    }

    private void PlayAsync(byte[] wav, int priority, int durationMs, int debounceMs = 0, bool ignoreMute = false)
    {
        if (_silentForSession) return;
        if (!ignoreMute && !SoundEnabled) return;

        var now = DateTime.UtcNow;
        lock (_playLock)
        {
            if (debounceMs > 0)
            {
                if ((now - _lastClickUtc).TotalMilliseconds < debounceMs)
                    return;
                _lastClickUtc = now;
            }

            if (now < _activeUntilUtc && priority < _activePriority)
                return;

            _activePriority = priority;
            _activeUntilUtc = now.AddMilliseconds(durationMs);
        }

        _ = Task.Run(() =>
        {
            try
            {
                lock (_winmmLock)
                {
                    using var ms = new MemoryStream(wav);
                    using var sp = new SoundPlayer(ms);
                    sp.PlaySync();
                }
            }
            catch { }
        });
    }

    private void LoadPrefs()
    {
        try
        {
            if (!File.Exists(_prefsPath)) return;
            var p = JsonSerializer.Deserialize<UiPrefs>(File.ReadAllText(_prefsPath));
            if (p is not null)
            {
                SoundEnabled = p.SoundEnabled;
                RocketCursorEnabled = p.RocketCursorEnabled;
            }
        }
        catch { }
    }

    private void SavePrefs()
    {
        try
        {
            var json = JsonSerializer.Serialize(new UiPrefs { SoundEnabled = SoundEnabled, RocketCursorEnabled = RocketCursorEnabled });
            File.WriteAllText(_prefsPath, json);
        }
        catch { }
    }

    private static byte[] BuildToneWav(double freqStart, double durationSec, double gain, double freqEnd = -1, double targetPeak = 0.30)
    {
        var count = (int)(SampleRate * durationSec);
        var raw = new double[count];
        var phase = 0.0;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            var f = freqEnd > 0 ? freqStart + (freqEnd - freqStart) * t : freqStart;
            phase += 2.0 * Math.PI * f / SampleRate;
            var attack = Math.Min(1.0, i / (SampleRate * 0.004));
            var decay = Math.Exp(-t * 5.2);
            var sig = (Math.Sin(phase) * 0.78) + (Math.Sin(phase * 2.0) * 0.22);
            raw[i] = sig * attack * decay * gain;
        }
        return NormalizeAndWrapPcm16(raw, targetPeak);
    }

    private static byte[] BuildChordSequenceWav((double Freq, double DurationSec, double Gain)[] notes, double targetPeak = 0.44)
    {
        var totalSamples = notes.Sum(n => (int)(SampleRate * n.DurationSec)) + (int)(SampleRate * 0.14);
        var buffer = new double[totalSamples];
        var cursor = 0;

        foreach (var (freq, dur, gain) in notes)
        {
            var len = (int)(SampleRate * dur);
            var ringLen = Math.Min(totalSamples - cursor, (int)(SampleRate * (dur + 0.14)));
            for (var i = 0; i < ringLen; i++)
            {
                var tSec = (double)i / SampleRate;
                var attack = Math.Min(1.0, tSec / 0.006);
                var decay = Math.Exp(-tSec * 6.5);
                var env = attack * decay;
                var sig = (Math.Sin(2.0 * Math.PI * freq * tSec) * 0.76) +
                          (Math.Sin(4.0 * Math.PI * freq * tSec) * 0.17) +
                          (Math.Sin(6.0 * Math.PI * freq * tSec) * 0.07);
                buffer[cursor + i] += sig * env * gain;
            }
            cursor += len;
        }

        return NormalizeAndWrapPcm16(buffer, targetPeak);
    }

    private static byte[] NormalizeAndWrapPcm16(double[] buffer, double targetPeak)
    {
        var peak = 0.0;
        for (var i = 0; i < buffer.Length; i++)
        {
            var a = Math.Abs(buffer[i]);
            if (a > peak) peak = a;
        }
        var scale = peak > 1e-6 ? Math.Min(targetPeak / peak, 8.0) : 1.0;

        var total = LeadInPadSamples + buffer.Length + LeadInPadSamples;
        var pcm = new short[total];
        for (var i = 0; i < buffer.Length; i++)
            pcm[LeadInPadSamples + i] = (short)Math.Clamp(buffer[i] * scale * short.MaxValue, short.MinValue, short.MaxValue);

        return WrapPcm16Wav(pcm, SampleRate);
    }

    private static byte[] WrapPcm16Wav(short[] samples, int sampleRate)
    {
        var dataLen = samples.Length * 2;
        using var ms = new MemoryStream(44 + dataLen);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8.ToArray());
        bw.Write(36 + dataLen);
        bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8.ToArray());
        bw.Write(dataLen);
        foreach (var s in samples) bw.Write(s);
        bw.Flush();
        return ms.ToArray();
    }
}
