using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace AlwaysAI
{
    /// <summary>
    /// Edge-TTS orqali matndan ovoz yasash (bepul, Microsoft Edge xizmati).
    /// Real-time uchun jumboq kichik bo'ladi (har gap alohida).
    /// </summary>
    public static class TTSProcessor
    {
        private static readonly string CacheDir =
            System.IO.Path.Combine(BepInEx.Paths.CachePath, "AlwaysAI_TTS");

        // Ovoz sozlamalari — config'dan olinadi (AlwaysAIPlugin.CfgVoice)
        private static string Voice => AlwaysAIPlugin.CfgVoice?.Value ?? "en-US-AnaNeural";
        private static readonly string Rate = "+8%";              // biroz tez
        private static readonly string Pitch = "+15Hz";           // biroz baland

        static TTSProcessor()
        {
            try { Directory.CreateDirectory(CacheDir); } catch { }
        }

        /// <summary>Matnni WAV faylga aylantirish (blocking — Task.Run ichida chaqiriladi).</summary>
        public static string Synthesize(string text, string cacheKey)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return null;
                var safe = Sanitize(text);
                if (safe.Length == 0) return null;

                var outFile = Path.Combine(CacheDir, cacheKey + ".wav");
                if (File.Exists(outFile)) return outFile; // kesh

                // Edge-TTS: mp3 yasash
                var mp3 = outFile.Replace(".wav", ".mp3");
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c edge-tts --voice {Voice} --rate={Rate} --pitch={Pitch} " +
                                $"--text \"{safe.Replace("\"", "'")}\" --write-media \"{mp3}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                using (var p = Process.Start(psi))
                {
                    // stderr/stdout ni asinxron o'qish — pipe deadlock oldini oladi
                    p.BeginErrorReadLine();
                    p.BeginOutputReadLine();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        return null;
                    }
                }

                if (!File.Exists(mp3)) return null;

                // MP3 -> WAV (o'yin Unity AudioClip WAV o'qiydi, mp3'ni ham o'qiydi aslida)
                return mp3;
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai][tts] synthesize: " + ex.Message);
                return null;
            }
        }

        private static string Sanitize(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in s)
            {
                if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c) ||
                    "!?.,'\"-~".Contains(c))
                    sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }
}
