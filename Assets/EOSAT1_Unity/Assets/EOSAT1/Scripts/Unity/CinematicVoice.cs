// EOSAT-1 VR - the voices and tension sounds of the F6 film.
//
// CinematicVoice: a launch commentator ("T minus ten ... nine ... and liftoff!", "passing through
// max Q", "stage separation confirmed" ...). Unity has no speech of its own, so on Windows the film
// asks Windows' built-in voice (System.Speech, through PowerShell, no window) to record each line
// into a sound file once, in the game's temporary folder (kept, so it is quick the next time), and
// plays them on cue, filtered to sound like a radio loop, with the beeps at the start and end of
// each call (Quindar tones, as NASA's loops have). Anywhere else, or if that fails, the countdown is
// short beeps instead. Nothing here is needed: the film plays the same without it.
//
// Your own voice: put recordings in Assets/EOSAT1/Resources/EosatVoice/, named after the line they
// replace (t10, t9 ... t1, liftoff, maxq, burnout, staging, ignition2, fairing, cutoff, rideshare,
// deploy3, deploy2, deploy1, sep, rates, detumble, arrays; .wav or .mp3). Each one found is used
// instead of the Windows voice, with the same radio sound. Lines you don't record stay as they are.
// Cinematic's "Voice Pitch" makes the voice deeper and slower (below 1) or higher (above 1).
//
// CinematicTension: made-up sounds (no files): a slow heartbeat over a deep drone, with a faint
// beating high whine, for the tumble (louder and faster the wilder it spins), and the bang of the
// separation springs.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Eosat1
{
    public sealed class CinematicVoice
    {
        // key, the words (spelt so the Windows voice says them right), radio beeps round it
        static readonly string[] Keys =
        {
            "t10", "t9", "t8", "t7", "t6", "t5", "t4", "t3", "t2", "t1", "liftoff",
            "maxq", "burnout", "staging", "ignition2", "fairing", "cutoff", "rideshare",
            "deploy3", "deploy2", "deploy1", "sep", "rates", "detumble", "arrays",
        };
        static readonly string[] Words =
        {
            "T minus ten.", "nine.", "eight.", "seven.", "six.", "five.", "four.", "three.", "two.", "one.",
            "Ignition. And liftoff! Liftoff of E O Sat one.",
            "Vehicle is supersonic. Passing through max Q.",
            "First stage burnout.",
            "Stage separation confirmed.",
            "Upper stage ignition. Good start.",
            "Fairing separation.",
            "Upper stage cutoff.",
            "Rideshare deploy.",
            "Payload deploy in three.", "two.", "one.",
            "Spacecraft separation confirmed.",
            "We are seeing high rates on the spacecraft.",
            "Detumble mode active. Rates are coming down.",
            "Solar array deploy confirmed. E O Sat one is power positive.",
        };
        static readonly bool[] Tones =
        {
            true, false, false, false, false, false, false, false, false, false, true,
            true, true, true, true, true, true, true,
            true, false, false, true, true, true, true,
        };
        const string Version = "eosat-voice-v1";

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly List<KeyValuePair<float, string>> cues = new List<KeyValuePair<float, string>>();
        int next;
        System.Diagnostics.Process proc;
        string dir;
        AudioSource src;
        AudioClip beep, beepLow;
        /// <summary>Below 1: deeper and slower. Above 1: higher and quicker.</summary>
        public float Pitch = 1f;

        /// <summary>Start recording the lines (Windows), if they aren't recorded already.</summary>
        public void Prepare()
        {
            try
            {
                if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) return;
                dir = Path.Combine(Application.temporaryCachePath, Version);
                if (File.Exists(Path.Combine(dir, "done.txt"))) return;
                Directory.CreateDirectory(dir);
                var ps = new System.Text.StringBuilder();
                ps.AppendLine("$ErrorActionPreference = 'Stop'");
                ps.AppendLine("Add-Type -AssemblyName System.Speech");
                ps.AppendLine("$s = New-Object System.Speech.Synthesis.SpeechSynthesizer");
                ps.AppendLine("try { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Male) } catch {}");
                ps.AppendLine("$s.Rate = 1");
                ps.AppendLine("$f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)");
                for (int i = 0; i < Keys.Length; i++)
                {
                    ps.AppendLine("$s.SetOutputToWaveFile('" + Quote(Path.Combine(dir, Keys[i] + ".wav")) + "', $f)");
                    ps.AppendLine("$s.Speak('" + Quote(Words[i]) + "')");
                }
                ps.AppendLine("$s.SetOutputToNull()");
                ps.AppendLine("$s.Dispose()");
                ps.AppendLine("Set-Content -Path '" + Quote(Path.Combine(dir, "done.txt")) + "' -Value 'ok'");
                string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps.ToString()));
                var info = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                };
                proc = System.Diagnostics.Process.Start(info);
            }
            catch (Exception e)
            {
                Debug.Log("EOSAT-1 film: no recorded voice (" + e.Message + "), beeps instead");
                proc = null;
            }
        }

        static string Quote(string s) { return s.Replace("'", "''"); }

        /// <summary>True while Windows is still recording the lines.</summary>
        public bool Busy
        {
            get
            {
                try { return proc != null && !proc.HasExited; }
                catch { return false; }
            }
        }

        /// <summary>Say a line at film second t (Tick plays it).</summary>
        public void Cue(float t, string key)
        {
            cues.Add(new KeyValuePair<float, string>(t, key));
            cues.Sort((x, y) => x.Key.CompareTo(y.Key));
        }

        /// <summary>Every frame: play the lines whose time has come (once each).</summary>
        public void Tick(GameObject host, float t, float volume)
        {
            while (next < cues.Count && cues[next].Key <= t)
            {
                string key = cues[next].Value;
                next++;
                if (t - cues[next - 1].Key > 1.5f) continue;   // long past (a hitch): skip it
                Say(host, key, volume);
            }
        }

        public void Say(GameObject host, string key, float volume)
        {
            if (src == null)
            {
                src = host.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 0;
            }
            src.pitch = Mathf.Clamp(Pitch, 0.5f, 1.5f);
            AudioClip c = Load(key);
            if (c != null) { src.PlayOneShot(c, volume); return; }
            // no voice: beeps for the countdown and the liftoff
            if (key.Length >= 2 && key[0] == 't' && char.IsDigit(key[1]))
            {
                if (beep == null) beep = Tone("EOSAT1 Countdown Beep", 1000f, 0.12f);
                src.PlayOneShot(beep, volume * 0.5f);
            }
            else if (key == "liftoff")
            {
                if (beepLow == null) beepLow = Tone("EOSAT1 Liftoff Beep", 520f, 0.6f);
                src.PlayOneShot(beepLow, volume * 0.6f);
            }
        }

        AudioClip Load(string key)
        {
            AudioClip c;
            if (clips.TryGetValue(key, out c)) return c;
            clips[key] = null;
            int idx = Array.IndexOf(Keys, key);
            AudioClip own = Resources.Load<AudioClip>("EosatVoice/" + key);   // your own recording
            if (own != null)
            {
                try
                {
                    own.LoadAudioData();
                    var raw = new float[own.samples * own.channels];
                    if (raw.Length > 100 && own.GetData(raw, 0))
                    {
                        var mono = new float[own.samples];
                        for (int i = 0; i < mono.Length; i++) mono[i] = raw[i * own.channels];
                        float[] radio = Radio(mono, own.frequency, idx >= 0 && Tones[idx]);
                        c = AudioClip.Create("EOSAT1 Voice (yours) " + key, radio.Length, 1, own.frequency, false);
                        c.SetData(radio, 0);
                        clips[key] = c;
                        return c;
                    }
                }
                catch (Exception) { }
                return own;   // couldn't read it (e.g. set to stream): play it as it is
            }
            if (dir == null) return null;
            try
            {
                string path = Path.Combine(dir, key + ".wav");
                if (!File.Exists(path)) return null;
                int rate;
                float[] pcm = ReadWav(File.ReadAllBytes(path), out rate);
                if (pcm == null || pcm.Length < 100) return null;
                int i = Array.IndexOf(Keys, key);
                pcm = Radio(pcm, rate, i >= 0 && Tones[i]);
                c = AudioClip.Create("EOSAT1 Voice " + key, pcm.Length, 1, rate, false);
                c.SetData(pcm, 0);
                clips[key] = c;
                return c;
            }
            catch (Exception e)
            {
                Debug.Log("EOSAT-1 film: voice line " + key + " didn't load (" + e.Message + ")");
                return null;
            }
        }

        /// <summary>A 16-bit PCM WAV file's samples (the first channel), -1..1.</summary>
        static float[] ReadWav(byte[] b, out int rate)
        {
            rate = 22050;
            if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') return null;
            int channels = 1, bits = 16, p = 12;
            while (p + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                int size = BitConverter.ToInt32(b, p + 4);
                int body = p + 8;
                if (id == "fmt ")
                {
                    channels = BitConverter.ToInt16(b, body + 2);
                    rate = BitConverter.ToInt32(b, body + 4);
                    bits = BitConverter.ToInt16(b, body + 14);
                }
                else if (id == "data")
                {
                    if (bits != 16 || channels < 1) return null;
                    size = Math.Min(size, b.Length - body);
                    int n = size / (2 * channels);
                    var f = new float[n];
                    for (int i = 0; i < n; i++) f[i] = BitConverter.ToInt16(b, body + i * 2 * channels) / 32768f;
                    return f;
                }
                p = body + size + (size & 1);
            }
            return null;
        }

        /// <summary>Like a voice over a radio loop: narrow band, a little crunch and hiss; beeps round it.</summary>
        static float[] Radio(float[] x, int rate, bool tones)
        {
            float dt = 1f / rate;
            float hpA = 1f / (1f + 2f * Mathf.PI * 320f * dt);   // high-pass at 320 Hz
            float lpA = (2f * Mathf.PI * 3000f * dt) / (1f + 2f * Mathf.PI * 3000f * dt);   // low-pass at 3 kHz
            var y = new float[x.Length];
            float hpPrevIn = 0f, hpPrevOut = 0f, lp1 = 0f, lp2 = 0f, peak = 1e-4f;
            var rnd = new System.Random(3);
            for (int i = 0; i < x.Length; i++)
            {
                float hp = hpA * (hpPrevOut + x[i] - hpPrevIn);
                hpPrevIn = x[i];
                hpPrevOut = hp;
                lp1 += lpA * (hp - lp1);
                lp2 += lpA * (lp1 - lp2);
                y[i] = lp2;
                peak = Mathf.Max(peak, Mathf.Abs(lp2));
            }
            for (int i = 0; i < y.Length; i++)
            {
                float v = y[i] / peak;
                v = (float)Math.Tanh(v * 1.8f) / 0.947f;                // a little crunch
                v += (float)(rnd.NextDouble() * 2.0 - 1.0) * 0.015f;    // hiss
                y[i] = v * 0.85f;
            }
            if (!tones) return y;
            int tone = (int)(rate * 0.25f), gap = (int)(rate * 0.06f);
            var o = new float[tone + gap + y.Length + gap + tone];
            for (int i = 0; i < tone; i++) o[i] = Beep(i, rate, 2525f, tone);
            Array.Copy(y, 0, o, tone + gap, y.Length);
            int end = tone + gap + y.Length + gap;
            for (int i = 0; i < tone; i++) o[end + i] = Beep(i, rate, 2475f, tone);
            return o;
        }

        static float Beep(int i, int rate, float hz, int len)
        {
            float env = Mathf.Clamp01(i / (rate * 0.005f)) * Mathf.Clamp01((len - i) / (rate * 0.005f));
            return Mathf.Sin(2f * Mathf.PI * hz * i / rate) * 0.3f * env;
        }

        static AudioClip Tone(string name, float hz, float seconds)
        {
            const int rate = 22050;
            int n = (int)(rate * seconds);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Beep(i, rate, hz, n);
            AudioClip c = AudioClip.Create(name, n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        public void Destroy()
        {
            if (src != null) { src.Stop(); UnityEngine.Object.Destroy(src); }
            foreach (AudioClip c in clips.Values) if (c != null) UnityEngine.Object.Destroy(c);
            clips.Clear();
            if (beep != null) UnityEngine.Object.Destroy(beep);
            if (beepLow != null) UnityEngine.Object.Destroy(beepLow);
            proc = null;   // left to finish on its own: the lines are kept for next time
        }
    }

    public sealed class CinematicTension
    {
        AudioSource loop, shot;
        AudioClip pulse, bang;

        /// <summary>Every frame: the heartbeat and drone, 0 = silent, 1 = the wildest.</summary>
        public void Set(GameObject host, float amount, float volume)
        {
            if (loop == null)
            {
                pulse = Pulse();
                loop = host.AddComponent<AudioSource>();
                loop.clip = pulse;
                loop.loop = true;
                loop.playOnAwake = false;
                loop.spatialBlend = 0f;
                loop.volume = 0f;
                loop.Play();
            }
            amount = Mathf.Clamp01(amount);
            loop.volume = volume * amount;
            loop.pitch = Mathf.Lerp(0.9f, 1.3f, amount);   // the heart races with the spin
        }

        public void Bang(GameObject host, float volume)
        {
            if (shot == null)
            {
                shot = host.AddComponent<AudioSource>();
                shot.playOnAwake = false;
                shot.spatialBlend = 0f;
                bang = Bang();
            }
            shot.PlayOneShot(bang, volume);
        }

        static AudioClip Pulse()
        {
            const int rate = 22050;
            int n = rate * 2;   // two beats a loop (about 60 a minute), so the loop isn't obvious
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float beat = t % 1f;
                float lub = Mathf.Exp(-beat / 0.07f) * Mathf.Sin(2f * Mathf.PI * 52f * beat);
                float b2 = beat - 0.27f;
                float dub = b2 > 0f ? Mathf.Exp(-b2 / 0.06f) * Mathf.Sin(2f * Mathf.PI * 60f * b2) * 0.7f : 0f;
                float drone = Mathf.Sin(2f * Mathf.PI * 37f * t) * 0.18f + Mathf.Sin(2f * Mathf.PI * 55.5f * t) * 0.1f;
                float whine = (Mathf.Sin(2f * Mathf.PI * 1760f * t) + Mathf.Sin(2f * Mathf.PI * 1761f * t)) * 0.012f;   // 1 Hz beating
                d[i] = (lub + dub) * 0.85f + drone + whine;
            }
            AudioClip c = AudioClip.Create("EOSAT1 Tension", n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        static AudioClip Bang()
        {
            const int rate = 22050;
            int n = (int)(rate * 0.9f);
            var d = new float[n];
            var rnd = new System.Random(11);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.12f;
                d[i] = lp * 2.2f * Mathf.Exp(-t / 0.08f) + Mathf.Sin(2f * Mathf.PI * 45f * t) * Mathf.Exp(-t / 0.25f) * 0.9f;
            }
            AudioClip c = AudioClip.Create("EOSAT1 Separation", n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        public void Destroy()
        {
            if (loop != null) { loop.Stop(); UnityEngine.Object.Destroy(loop); }
            if (shot != null) UnityEngine.Object.Destroy(shot);
            if (pulse != null) UnityEngine.Object.Destroy(pulse);
            if (bang != null) UnityEngine.Object.Destroy(bang);
        }
    }
}
