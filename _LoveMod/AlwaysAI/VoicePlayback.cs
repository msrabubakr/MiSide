using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// AI javobini TTS orqali ovoz qilib ijro etish.
/// Update'da navbat va task holati tekshiriladi (Il2Cpp interop mos).
/// </summary>
public class VoicePlayer : MonoBehaviour
{
    public VoicePlayer(IntPtr ptr) : base(ptr) { }

    private static VoicePlayer _instance;
    private AudioSource _src;

    private readonly Queue<string> _playQueue = new();

    // TTS tasklari (navbat: matn + kesh kaliti)
    private readonly Queue<(string text, string key)> _ttsQueue = new();
    private Task<string> _activeTask;

    // Ovoz yuklash so'rovi (bloklamaydigan holat mashinasi)
    private UnityEngine.Networking.UnityWebRequest _req;

    public static void Ensure()
    {
        if (_instance != null) return;
        var go = new GameObject("AlwaysAI_Voice");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        _instance = go.AddComponent<VoicePlayer>();
    }

    /// <summary>AI javobini navbatga qo'shish (background TTS + ijro).</summary>
    public static void Speak(string text, string key)
    {
        if (_instance == null) Ensure();
        if (_instance == null || string.IsNullOrWhiteSpace(text)) return;
        _instance._ttsQueue.Enqueue((text, key));
    }

    public static void StopAll()
    {
        if (_instance == null) return;
        if (_instance._src != null)
        {
            _instance._src.Stop();
            if (_instance._src.clip != null)
            {
                UnityEngine.Object.Destroy(_instance._src.clip);
                _instance._src.clip = null;
            }
        }
        _instance._playQueue.Clear();
        _instance._ttsQueue.Clear();
        _instance._activeTask = null;
        if (_instance._req != null)
        {
            _instance._req.Dispose();
            _instance._req = null;
        }
    }

    /// <summary>Yangi javob kelganda eski ovozni bekor qilish (leak oldini olish).</summary>
    public static void CancelPending()
    {
        StopAll();
    }

    private void Update()
    {
        try
        {
            // 1. TTS task tugaganini tekshirish
            if (_activeTask != null && _activeTask.IsCompleted)
            {
                var file = _activeTask.Status == TaskStatus.RanToCompletion ? _activeTask.Result : null;
                _activeTask = null;
                if (file != null && File.Exists(file)) _playQueue.Enqueue(file);
            }

            // 2. Yangi TTS ishga tushirish (bir vaqtda bitta)
            if (_activeTask == null && _ttsQueue.Count > 0)
            {
                var (text, key) = _ttsQueue.Dequeue();
                _activeTask = Task.Run(() => TTSProcessor.Synthesize(text, key));
            }

            // 3. Joriy yuklash so'rovi tugaganini tekshirish (bloklamaydigan)
            if (_req != null)
            {
                if (!_req.isDone) return; // hali yuklanmoqda
                FinishRequest();
                return; // keyingi kadrda navbatdagi
            }

            // 4. Ovoz ijro etish (avvalgisi tugagach)
            if (_playQueue.Count > 0 && (_src == null || !_src.isPlaying))
            {
                var file = _playQueue.Dequeue();
                if (file != null && File.Exists(file))
                {
                    StartRequest(file);
                }
            }
        }
        catch (Exception ex)
        {
            if (Time.frameCount % 600 == 0)
                AlwaysAIPlugin.Log.LogWarning("[alwaysai][voice] update: " + ex.Message);
        }
    }

    /// <summary>Yuklashni boshlash (bloklamaydi).</summary>
    private void StartRequest(string file)
    {
        try
        {
            var uri = "file:///" + file.Replace("\\", "/");
            _req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.MPEG);
            _req.SendWebRequest();
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai][voice] start: " + ex.Message);
            _req = null;
        }
    }

    /// <summary>Tugagan so'rov natijasini qayta ishlash va ijro etish.</summary>
    private void FinishRequest()
    {
        var req = _req;
        _req = null;
        try
        {
            if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai][voice] yuklash xato: " + req.error);
                req.Dispose();
                return;
            }

            var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req) as AudioClip;
            req.Dispose();
            if (clip == null)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai][voice] clip null");
                return;
            }

            if (_src == null) _src = gameObject.AddComponent<AudioSource>();
            _src.clip = clip;
            _src.volume = 1.0f;
            _src.spatialBlend = 0f; // 2D
            _src.Play();
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai][voice] play: " + ex.Message);
        }
    }
}
