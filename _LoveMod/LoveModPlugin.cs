using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace LoveMod;

/// <summary>
/// MiSide Love Mod — Mita va Cappie uchun Kiss/Hug tugmalari.
/// Kameraga TEGMAYDI — faqat Mita buriladi, yurakchalar va effektlar.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class LoveModPlugin : BasePlugin
{
    public const string PluginGuid = "com.abubakr.miside.lovemod";
    public const string PluginName = "MiSide Love Mod";
    public const string PluginVersion = "1.2.0";

    internal static new ManualLogSource Log;

    public override void Load()
    {
        Log = base.Log;
        Log.LogInfo("Love Mod v1.2 yuklanmoqda...");

        ClassInjector.RegisterTypeInIl2Cpp<LoveBehaviour>();

        var go = new GameObject("LoveMod_Host");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<LoveBehaviour>();

        Log.LogInfo("Love Mod tayyor! (kamera tegilmaydi)");
    }
}

/// <summary>
/// Xulq: tugma paneli, yurakchalar, Mita'ning burilishi.
/// Kamera boshqarilmaydi — o'yin kamerasi bilan konflikt yo'q.
/// </summary>
public class LoveBehaviour : MonoBehaviour
{
    private enum Action { None, Kiss, Hug }
    private Action _current = Action.None;
    private float _timer;
    private Transform _target;

    // Yurakchalar (ekran bo'yicha)
    private class Heart { public float X, Y, Life, Size, Speed, Drift; }
    private readonly List<Heart> _hearts = new();
    private float _heartSpawn;
    private readonly System.Random _rng = new();

    private const float ActionDuration = 3.0f;
    private const float SearchRadius = 12f;

    private GUIStyle _heartStyle, _labelStyle, _miniStyle, _btnStyle;
    private bool _stylesInit;
    private bool _panelOpen;
    private Texture2D _heartTex;
    private bool _texFailed; // tekstura yaratib bo'lmasa — matnli yurak

    public LoveBehaviour(IntPtr ptr) : base(ptr) { }

    // ---------- Yurak teksturasi (protsedura) ----------
    private void CreateHeartTexture()
    {
        try
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Il2CppStructArray<Color32>(S * S);
        var pink = new Color32(255, 60, 110, 255);
        var darkPink = new Color32(200, 30, 80, 255);

        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                // yurak tenglamasi: (x^2+y^2-1)^3 - x^2*y^3 <= 0
                float nx = (x - S / 2f) / (S / 2f) * 1.25f;
                float ny = (y - S / 2f) / (S / 2f) * 1.25f + 0.18f;
                float v = nx * nx + ny * ny - 1f;
                float f = v * v * v - nx * nx * ny * ny * ny;
                if (f <= 0f)
                {
                    // yumshoq qirra
                    float edge = Mathf.Clamp01(-f * 12f);
                    var c = Color32.Lerp(darkPink, pink, edge);
                    c.a = (byte)(150 + 105 * edge);
                    px[y * S + x] = c;
                }
                else
                {
                    px[y * S + x] = new Color32(0, 0, 0, 0);
                }
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        _heartTex = tex;
        }
        catch (Exception ex)
        {
            LoveModPlugin.Log.LogWarning("Yurak teksturasi yaratilmadi, matnli yurak ishlatiladi: " + ex.Message);
            _texFailed = true;
        }
    }

    private void DrawHeart(Rect rect, float alpha)
    {
        if (_heartTex != null)
        {
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(rect, _heartTex);
            GUI.color = prev;
        }
        else if (_texFailed)
        {
            // Matnli yurak (fallback)
            var st = new GUIStyle();
            st.fontSize = (int)rect.height;
            st.alignment = TextAnchor.MiddleCenter;
            st.normal.textColor = new Color(1f, 0.25f, 0.45f, alpha);
            GUI.Label(rect, "<3", st);
        }
    }

    // ---------- Update ----------
    private void Update()
    {
        try
        {
            if (Input.GetKeyDown(KeyCode.K) && _current == Action.None) StartAction(Action.Kiss);
            if (Input.GetKeyDown(KeyCode.H) && _current == Action.None) StartAction(Action.Hug);
        }
        catch { }

        if (_current != Action.None)
        {
            _timer += Time.deltaTime;

            // Yurakchalar chiqarish
            _heartSpawn -= Time.deltaTime;
            if (_heartSpawn <= 0f)
            {
                _heartSpawn = 0.1f;
                bool hug = _current == Action.Hug;
                float cx = hug ? 0.5f : 0.5f;
                float cy = hug ? 0.35f : 0.5f;
                _hearts.Add(new Heart
                {
                    X = cx + (float)(_rng.NextDouble() - 0.5) * (hug ? 0.35f : 0.2f),
                    Y = cy,
                    Life = 1.8f,
                    Size = 20f + (float)_rng.NextDouble() * 26f,
                    Speed = 0.20f + (float)_rng.NextDouble() * 0.22f,
                    Drift = (float)(_rng.NextDouble() - 0.5) * 0.08f
                });
            }

            if (_timer >= ActionDuration)
            {
                _current = Action.None;
                _target = null;
            }
        }

        for (int i = _hearts.Count - 1; i >= 0; i--)
        {
            var h = _hearts[i];
            h.Life -= Time.deltaTime;
            h.Y += h.Speed * Time.deltaTime;
            h.X += h.Drift * Time.deltaTime;
            if (h.Life <= 0f) _hearts.RemoveAt(i);
        }
    }

    // ---------- Harakat ----------
    private void StartAction(Action a)
    {
        var mita = FindNearestMita();
        if (mita == null)
        {
            return;
        }

        _target = mita;
        _timer = 0f;
        _current = a;

        // Mita o'yinchiga qarasin
        try
        {
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 dir = cam.transform.position - _target.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                    _target.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }
        catch { }
    }

    /// <summary>Eng yaqin Mita/Cappie'ni topish.</summary>
    private Transform FindNearestMita()
    {
        var cam = Camera.main;
        if (cam == null) return null;
        Vector3 origin = cam.transform.position;

        Transform best = null;
        float bestDist = SearchRadius;

        try
        {
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            foreach (var t in all)
            {
                try
                {
                    string n = t.gameObject.name;
                    if (string.IsNullOrEmpty(n)) continue;
                    if (!n.Contains("Mita")) continue;
                    if (n.Contains("Menu") || n.Contains("UI") || n.Contains("Camera") ||
                        n.Contains("Icon") || n.Contains("Sprite") || n.Contains("Button") ||
                        n.Contains("Canvas")) continue;

                    var root = t.root;
                    string rn = root != null ? root.gameObject.name : "";
                    if (rn.Contains("Menu") || rn.Contains("UI") || rn.Contains("Canvas")) continue;

                    float d = Vector3.Distance(origin, t.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = root != null ? root : t;
                    }
                }
                catch { }
            }
        }
        catch { }
        return best;
    }

    // ---------- GUI ----------
    private void InitStyles()
    {
        if (_heartTex == null) CreateHeartTexture();

        _heartStyle = new GUIStyle();
        _heartStyle.fontSize = 30;
        _heartStyle.alignment = TextAnchor.MiddleCenter;

        _labelStyle = new GUIStyle(GUI.skin.label);
        _labelStyle.fontSize = 16;
        _labelStyle.normal.textColor = new Color(1f, 0.4f, 0.6f);
        _labelStyle.fontStyle = FontStyle.Bold;

        _miniStyle = new GUIStyle(GUI.skin.button);
        _miniStyle.fontSize = 20;
        _miniStyle.fontStyle = FontStyle.Bold;

        _btnStyle = new GUIStyle(GUI.skin.button);
        _btnStyle.fontSize = 20;
        _btnStyle.fontStyle = FontStyle.Bold;
        _btnStyle.alignment = TextAnchor.MiddleCenter;

        _stylesInit = true;
    }

    private void OnGUI()
    {
        try
        {
            if (!_stylesInit) InitStyles();
        }
        catch (Exception ex)
        {
            LoveModPlugin.Log.LogWarning("GUI init xato: " + ex.Message);
            _stylesInit = true; // qayta urinmaslik uchun
        }
        if (!_stylesInit) return;

        try
        {
            DrawGUI();
        }
        catch (Exception ex)
        {
            LoveModPlugin.Log.LogWarning("OnGUI xato: " + ex.Message);
        }
    }

    private void DrawGUI()
    {
        float w = Screen.width, h = Screen.height;

        // Kichik yurak tugma (doim ko'rinadi) — tekstura orqali
        var miniRect = new Rect(12, h - 56, 44, 44);
        if (_heartTex != null) DrawHeart(miniRect, 1f);
        else
        {
            if (GUI.Button(miniRect, "<3", _miniStyle)) _panelOpen = !_panelOpen;
            return;
        }
        if (GUI.Button(miniRect, GUIContent.none, GUIStyle.none))
        {
            _panelOpen = !_panelOpen;
        }

        if (_panelOpen)
        {
            GUI.Label(new Rect(64, h - 122, 260, 24), "Love Mod (K/H)", _labelStyle);

            if (_current == Action.None)
            {
                if (GUI.Button(new Rect(64, h - 94, 150, 42), "Kiss Mita", _btnStyle))
                {
                    StartAction(Action.Kiss);
                }
                if (GUI.Button(new Rect(224, h - 94, 150, 42), "Hug", _btnStyle))
                {
                    StartAction(Action.Hug);
                }
            }
            else
            {
                GUI.Box(new Rect(64, h - 94, 310, 42), _current == Action.Kiss ? "Mwah! <3" : "Quchiq! <3");
            }
        }
        else if (_current != Action.None)
        {
            GUI.Box(new Rect(62, h - 56, 160, 42), _current == Action.Kiss ? "Mwah! <3" : "Quchiq! <3");
        }

        // Yurakchalar — tekstura bilan (shriftga bog'liq emas)
        foreach (var heart in _hearts)
        {
            float alpha = Mathf.Clamp01(heart.Life / 0.8f);
            int size = (int)heart.Size;
            var rect = new Rect(heart.X * w - size / 2f, heart.Y * h, size, size);
            DrawHeart(rect, alpha);
        }
    }
}