using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;

namespace AuraBar.WinUI.Services;

public enum MascotSoundKind
{
    Greet,
    Chirp,
    Giggle,
    Curious,
    Restore,
    FileSelect,
    Working,
    Celebrate
}

/// <summary>
/// Sintetizador multi-timbre em memória (PCM WAV 16-bit 44.1kHz) para o robô vivo da RRZC BAR.
/// Suporta 6 pacotes de som configuráveis (CyberCompanion, Retro8Bit, KawaiiBell, SciFiDroid, SoftLoFi, OrganicFlute).
/// </summary>
public sealed class MascotSoundSynthesizer : IDisposable
{
    private const int SampleRate = 44100;
    private readonly ConcurrentDictionary<(MascotSoundPack, MascotSoundKind), (byte[] Data, GCHandle Handle)> _cache = new();
    private bool _disposed;

    public void Play(MascotSoundKind kind, bool enabled, MascotSoundPack pack = MascotSoundPack.CyberCompanion)
    {
        if (!enabled || _disposed) return;

        var clip = _cache.GetOrAdd((pack, kind), key =>
        {
            byte[] wav = SynthesizeClip(key.Item1, key.Item2);
            var handle = GCHandle.Alloc(wav, GCHandleType.Pinned);
            return (wav, handle);
        });

        try
        {
            NativeMethods.PlaySound(
                clip.Handle.AddrOfPinnedObject(),
                IntPtr.Zero,
                NativeMethods.SND_MEMORY | NativeMethods.SND_ASYNC | NativeMethods.SND_NODEFAULT);
        }
        catch { }
    }

    private static byte[] SynthesizeClip(MascotSoundPack pack, MascotSoundKind kind)
    {
        (double StartHz, double EndHz, double DurSec, double Gain)[] notes = kind switch
        {
            MascotSoundKind.Greet => [(523.25, 587.33, 0.10, 0.23), (659.25, 783.99, 0.15, 0.26)],
            MascotSoundKind.Chirp => [(659.25, 880.00, 0.08, 0.24), (880.00, 1046.50, 0.12, 0.26)],
            MascotSoundKind.Giggle => [(783.99, 880.00, 0.06, 0.22), (987.77, 1046.50, 0.06, 0.23), (1174.66, 1318.51, 0.08, 0.25), (987.77, 1174.66, 0.10, 0.21)],
            MascotSoundKind.Curious => [(587.33, 830.61, 0.17, 0.23)],
            MascotSoundKind.Restore => [(783.99, 659.25, 0.08, 0.21), (783.99, 1046.50, 0.14, 0.24)],
            MascotSoundKind.FileSelect => [(740.00, 987.77, 0.075, 0.18)],
            MascotSoundKind.Working => [(440.00, 523.25, 0.07, 0.15), (523.25, 659.25, 0.07, 0.15)],
            MascotSoundKind.Celebrate => [(523.25, 659.25, 0.075, 0.23), (659.25, 783.99, 0.075, 0.24), (783.99, 1046.50, 0.095, 0.26), (1046.50, 1318.51, 0.16, 0.28)],
            _ => [(659.25, 880.00, 0.10, 0.22)]
        };

        // Ajusta escala tonal de acordo com o pacote de som escolhido (12 timbres distintos)
        double pitchMul = pack switch
        {
            MascotSoundPack.KawaiiBell => 1.38,
            MascotSoundPack.SoftLoFi => 0.68,
            MascotSoundPack.SciFiDroid => 1.18,
            MascotSoundPack.OrganicFlute => 0.92,
            MascotSoundPack.CrystalMarimba => 1.12,
            MascotSoundPack.MechaTitan => 0.52,
            MascotSoundPack.BubblePop => 1.28,
            MascotSoundPack.LaserSynth => 1.05,
            MascotSoundPack.MusicBox => 1.62,
            MascotSoundPack.SpaceWhale => 0.58,
            _ => 1.0
        };

        const double gapSec = 0.016;
        int gapSamples = (int)(SampleRate * gapSec);
        int totalSamples = 0;
        foreach (var n in notes)
            totalSamples += (int)(SampleRate * n.DurSec) + gapSamples;

        short[] pcm = new short[totalSamples];
        int offset = 0;
        double phase = 0;
        double phase2 = 0;
        double phase3 = 0;
        double modPhase = 0;

        foreach (var (sHz, eHz, durSec, gain) in notes)
        {
            double startHz = sHz * pitchMul;
            double endHz = eHz * pitchMul;
            int count = (int)(SampleRate * durSec);

            for (int i = 0; i < count && offset + i < totalSamples; i++)
            {
                double t = (double)i / Math.Max(1, count - 1);
                double smoothT = t * t * (3.0 - 2.0 * t);
                double freq = startHz + (endHz - startHz) * smoothT;

                // Modulação específica de frequência por estilo
                double tSec = i / (double)SampleRate;
                if (pack == MascotSoundPack.SciFiDroid)
                    freq *= 1.0 + 0.14 * Math.Sin(2.0 * Math.PI * 28.0 * tSec);
                else if (pack == MascotSoundPack.BubblePop)
                    freq = startHz * (0.65 + 1.15 * Math.Pow(t, 0.55));
                else if (pack == MascotSoundPack.LaserSynth)
                    freq = (startHz * 1.45) * Math.Exp(-0.65 * t) + endHz * 0.35;
                else if (pack == MascotSoundPack.SpaceWhale)
                    freq *= 1.0 + 0.045 * Math.Sin(2.0 * Math.PI * 4.2 * tSec);
                else if (pack == MascotSoundPack.OrganicFlute)
                    freq *= 1.0 + 0.015 * Math.Sin(2.0 * Math.PI * 6.5 * tSec);
                else
                    freq *= 1.0 + 0.008 * Math.Sin(2.0 * Math.PI * 16.0 * tSec);

                double env;
                if (pack == MascotSoundPack.KawaiiBell)
                    env = (t < 0.04 ? t / 0.04 : Math.Exp(-3.8 * (t - 0.04)));
                else if (pack == MascotSoundPack.CrystalMarimba)
                    env = (t < 0.02 ? t / 0.02 : Math.Exp(-6.2 * (t - 0.02)));
                else if (pack == MascotSoundPack.MusicBox)
                    env = (t < 0.015 ? t / 0.015 : Math.Exp(-2.6 * (t - 0.015)));
                else if (pack == MascotSoundPack.BubblePop)
                    env = Math.Sin(Math.PI * t) * Math.Exp(-1.6 * t);
                else if (t < 0.12) env = t / 0.12;
                else if (t > 0.72) env = (1.0 - t) / 0.28;
                else env = 1.0;

                phase += 2.0 * Math.PI * freq / SampleRate;
                phase2 += 2.0 * Math.PI * (freq * 2.0) / SampleRate;
                phase3 += 2.0 * Math.PI * (freq * 3.0) / SampleRate;
                modPhase += 2.0 * Math.PI * 62.0 / SampleRate;

                double sawApprox = 0.56 * Math.Sin(phase) - 0.28 * Math.Sin(phase2) + 0.18 * Math.Sin(phase3);

                double wave = pack switch
                {
                    // Pulso 8-bit retrô suave
                    MascotSoundPack.Retro8Bit =>
                        (Math.Sign(Math.Sin(phase)) * 0.45 + Math.Sin(phase) * 0.35 + Math.Sin(phase3) * 0.20) * 0.85,

                    // Sinos cristalinos agudos
                    MascotSoundPack.KawaiiBell =>
                        Math.Sin(phase) * 0.65 + Math.Sin(phase2) * 0.22 + Math.Sin(phase3 * 1.38) * 0.13,

                    // Droide Sci-Fi com FM leve
                    MascotSoundPack.SciFiDroid =>
                        Math.Sin(phase + 0.7 * Math.Sin(phase2)) * 0.82 + Math.Sin(phase2) * 0.18,

                    // Lo-Fi quente e suave
                    MascotSoundPack.SoftLoFi =>
                        Math.Sin(phase) * 0.88 + Math.Sin(phase2) * 0.12,

                    // Flauta orgânica aveludada
                    MascotSoundPack.OrganicFlute =>
                        Math.Sin(phase) * 0.72 + Math.Sin(phase2) * 0.18 + Math.Sin(phase3) * 0.10,

                    // Marimba de Cristal (percussiva brilhante)
                    MascotSoundPack.CrystalMarimba =>
                        Math.Sin(phase) * 0.68 + Math.Sin(phase2 * 2.0) * 0.24 + Math.Sin(phase3 * 1.33) * 0.08,

                    // Mecha Titan (sub-grave robótico com modulação metálica)
                    MascotSoundPack.MechaTitan =>
                        (Math.Sin(phase) * 0.60 + Math.Sin(phase * 0.5) * 0.25 + Math.Sin(phase2) * 0.15) * (0.72 + 0.28 * Math.Sin(modPhase)),

                    // Bolhas Pop (onda senoidal pura elástica)
                    MascotSoundPack.BubblePop =>
                        Math.Sin(phase) * 0.92 + Math.Sin(phase2) * 0.08,

                    // Synthwave Laser (dente-de-serra retrô brilhante)
                    MascotSoundPack.LaserSynth =>
                        sawApprox * 0.85 + Math.Sin(phase + 0.4 * Math.Sin(phase2)) * 0.15,

                    // Caixinha de Música delicada
                    MascotSoundPack.MusicBox =>
                        Math.Sin(phase) * 0.62 + Math.Sin(phase2) * 0.24 + Math.Sin(phase3 * 1.5) * 0.14,

                    // Eco Cósmico profundo
                    MascotSoundPack.SpaceWhale =>
                        Math.Sin(phase) * 0.70 + Math.Sin(phase * 1.5) * 0.20 + Math.Sin(phase2) * 0.10,

                    // CyberCompanion padrão
                    _ => Math.Sin(phase) * 0.78 + Math.Sin(phase2) * 0.22
                };

                double sample = wave * env * gain;
                pcm[offset + i] = (short)Math.Clamp(sample * 32767.0, short.MinValue, short.MaxValue);
            }

            offset += count + gapSamples;
        }

        return EncodeWav(pcm);
    }

    private static byte[] EncodeWav(short[] pcm)
    {
        int dataBytes = pcm.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8.ToArray());
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray());
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8.ToArray());
        bw.Write(dataBytes);

        for (int i = 0; i < pcm.Length; i++)
            bw.Write(pcm[i]);

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { NativeMethods.PlaySound(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
        foreach (var (_, handle) in _cache.Values)
        {
            if (handle.IsAllocated)
                handle.Free();
        }
        _cache.Clear();
    }
}
