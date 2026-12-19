using System;
using System.Collections.Generic;
using System.IO;
using Godot;

/// <summary>Provides procedural and imported audio streams for per-frame motion SFX cues.</summary>
public static class MotionSoundSynth
{
    public static readonly (string Id, string Label)[] Presets =
    [
        ("punch", "Soco / Golpe rápido"),
        ("whoosh", "Vento / Dash"),
        ("heavy", "Impacto pesado"),
        ("block", "Bloqueio / Metal"),
        ("break", "Quebra de moeda")
    ];

    private static readonly Dictionary<string, AudioStream?> Cache = new(StringComparer.Ordinal);

    public static string LabelFor(string? cue)
    {
        if (string.IsNullOrWhiteSpace(cue)) return "Nenhum";
        foreach (var (id, label) in Presets)
            if (string.Equals(id, cue, StringComparison.Ordinal))
                return label;
        if (cue.StartsWith("res://", StringComparison.Ordinal))
            return Path.GetFileName(cue);
        return cue;
    }

    public static AudioStream? Resolve(string? cue)
    {
        if (string.IsNullOrWhiteSpace(cue)) return null;
        if (Cache.TryGetValue(cue, out var cached)) return cached;

        AudioStream? stream = null;
        if (cue.StartsWith("res://", StringComparison.Ordinal))
        {
            string full = ProjectSettings.GlobalizePath(cue);
            if (File.Exists(full))
            {
                string ext = Path.GetExtension(full).ToLowerInvariant();
                stream = ext switch
                {
                    ".wav" => LoadWavSafe(full),
                    ".mp3" => AudioStreamMP3.LoadFromFile(full),
                    ".ogg" => AudioStreamOggVorbis.LoadFromFile(full),
                    _ => null
                };
                stream ??= ResourceLoader.Exists(cue) ? ResourceLoader.Load<AudioStream>(cue) : null;
            }
        }
        else
        {
            stream = BuildSynth(cue);
        }

        if (stream is not null) Cache[cue] = stream;
        return stream;
    }

    private static AudioStream? LoadWavSafe(string fullPath)
    {
        try
        {
            if (AudioStreamWav.LoadFromFile(fullPath) is { } direct)
                return direct;
        }
        catch
        {
            // Fallback to manual RIFF PCM decode if LoadFromFile fails on custom headers.
        }
        try
        {
            byte[] bytes = File.ReadAllBytes(fullPath);
            if (bytes.Length < 44) return null;
            int pos = 12;
            int channels = 1, sampleRate = 22050, bits = 16;
            byte[]? pcmData = null;
            while (pos + 8 <= bytes.Length)
            {
                string chunkId = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
                int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
                int dataStart = pos + 8;
                if (chunkSize < 0 || dataStart + chunkSize > bytes.Length) break;
                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    channels = BitConverter.ToInt16(bytes, dataStart + 2);
                    sampleRate = BitConverter.ToInt32(bytes, dataStart + 4);
                    bits = BitConverter.ToInt16(bytes, dataStart + 14);
                }
                else if (chunkId == "data")
                {
                    pcmData = new byte[chunkSize];
                    Buffer.BlockCopy(bytes, dataStart, pcmData, 0, chunkSize);
                }
                pos = dataStart + chunkSize + (chunkSize & 1);
            }
            if (pcmData is null || bits is not (8 or 16)) return null;
            return new AudioStreamWav
            {
                Format = bits == 16 ? AudioStreamWav.FormatEnum.Format16Bits : AudioStreamWav.FormatEnum.Format8Bits,
                MixRate = Math.Clamp(sampleRate, 8000, 192000),
                Stereo = channels >= 2,
                Data = pcmData
            };
        }
        catch
        {
            return null;
        }
    }

    private static AudioStreamWav BuildSynth(string kind)
    {
        const int rate = 22050;
        double duration = kind switch
        {
            "heavy" => 0.28,
            "whoosh" => 0.22,
            "block" => 0.20,
            "break" => 0.22,
            _ => 0.16
        };
        int samples = (int)(rate * duration);
        byte[] pcm = new byte[samples * 2];
        uint seed = 0x51A7F00Du;
        double NextNoise()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed / (double)uint.MaxValue) * 2.0 - 1.0;
        }

        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / rate;
            double attack = Math.Min(1.0, t * 900.0);
            double wave;
            switch (kind)
            {
                case "whoosh":
                    double sweep = 420.0 * Math.Exp(-t * 7.0) + 110.0;
                    double envW = Math.Sin(Math.PI * Math.Min(1.0, t / duration));
                    wave = (0.70 * NextNoise() + 0.30 * Math.Sin(2 * Math.PI * sweep * t)) * envW;
                    break;
                case "heavy":
                    double pitchH = 145.0 * Math.Exp(-t * 14.0) + 52.0;
                    double envH = Math.Exp(-t * 16.0) * attack;
                    wave = (0.75 * Math.Sin(2 * Math.PI * pitchH * t) + 0.25 * NextNoise() * Math.Exp(-t * 28.0)) * envH;
                    break;
                case "block":
                    double envB = Math.Exp(-t * 24.0) * attack;
                    wave = ((Math.Sin(2 * Math.PI * 860 * t) + 0.55 * Math.Sin(2 * Math.PI * 1690 * t) + 0.35 * Math.Sin(2 * Math.PI * 2510 * t)) / 1.9) * envB;
                    break;
                case "break":
                    double envBr = Math.Exp(-t * 22.0) * attack;
                    wave = ((Math.Sin(2 * Math.PI * 1680 * t) + 0.5 * Math.Sin(2 * Math.PI * 3120 * t)) / 1.5) * envBr;
                    break;
                default: // punch
                    double pitchP = 220.0 * Math.Exp(-t * 26.0) + 68.0;
                    double envP = Math.Exp(-t * 22.0) * attack;
                    wave = (0.65 * Math.Sin(2 * Math.PI * pitchP * t) + 0.35 * NextNoise() * Math.Exp(-t * 36.0)) * envP;
                    break;
            }

            short sample = (short)Math.Clamp(wave * 20000.0, short.MinValue, short.MaxValue);
            pcm[2 * i] = (byte)sample;
            pcm[2 * i + 1] = (byte)(sample >> 8);
        }

        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = pcm };
    }
}
