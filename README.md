# MiSide — AlwaysAI Mod (for Peace Mode)

> Full AI conversation mod. Adds AI-powered dialogue to MiSide's Peace Mode:
> Mita/Cappie now speak with **real AI responses** instead of pre-written (scripted) lines.

## ⚠️ Warning
- This is a **fan-mod**, not affiliated with AIHASTO.
- Tested with game version 0.93.2 (RePack SE7EN, 7launcher).
- You must launch the game yourself — the mod never opens it for you.

## 🚀 Features (AlwaysAI)

### Main controls
| Key | Action |
|---|---|
| **T** | Opens the AI chat input (directly, not a menu) |
| **Enter** | Sends your message |
| **ESC** | Closes the chat (frees the mouse) |
| **E** | Interact (Peace Mode menu) |

### Full AI
- **AI everywhere**: while you walk around, Mita talks with AI (idle talk).
- **AI for every event**: head pat, hug, gift, cooking, meals, sleep — all get AI reactions.
- **1M token context**: 2000-message chat history, model `qwen/qwen4-35b-a3b` (native 1M context).
- **Memory**: separate memory file per Mita, auto-compacted.
- **HUD indicator**: top-right corner shows `2.2K/1M (1%)` — how much context is used.
- **Voice (TTS)**: Edge-TTS makes Mita speak AI answers out loud (off by default).

## 📦 Installation

```
1. Open the D:\MiSide folder (the game folder).
2. Make sure BepInEx\plugins\ contains AlwaysAI.dll and MiSidePeaceMode.dll.
3. Launch the game (MiSideFull.exe or 7launcher).
4. Main menu → Peaceful Mode.
5. Pick one of the 7 Mitas (e.g. Cappie).
6. Press T and start talking!
```

## 🔧 Settings
`BepInEx\config\com.abubakr.miside.alwaysai.cfg`:

| Setting | Default | Description |
|---|---|---|
| Enabled | true | Plugin on/off |
| EOpensChat | false | E also opens chat directly |
| AiIdleTalk | false | Idle AI (Mita speaks on her own) — experimental |
| AiTopics | true | Talk menu uses AI |
| HistoryLimit | 2000 | Context messages count |
| MaxTokens | 800 | Response token limit |
| TTS | false | Speak answers aloud |
| Voice | en-US-AnaNeural | Edge-TTS voice (fits Cappie) |

## 🧠 AI settings (kr.miside.peacemode.cfg)
In the `[AiChat]` section:
```
Enabled = true
Endpoint = https://integrate.api.nvidia.com/v1/chat/completions
Model = qwen/qwen4-35b-a3b
ApiKey = <YOUR KEY>
```
Enter your own API key (not included in this repo — for security).

## 📁 Repository structure
```
MiSide/
├── AlwaysAI/            # Main mod (Harmony patches, AI chat, HUD)
│   ├── Plugin.cs
│   ├── AlwaysAIHooks.cs
│   ├── FullAIHooks.cs   # Event AI (pat/hug/gift/meal/sleep)
│   ├── HudContextPatch.cs
│   ├── VoicePlayback.cs # TTS playback
│   └── InputLimitPatch.cs
├── TTS/                 # Edge-TTS processor
├── Patcher/             # MiSidePeaceMode.dll characterLimit patcher
├── LoveMod/             # Old kiss/hug mods + icons
├── BepInEx/plugins/     # AlwaysAI.dll + MiSidePeaceMode.dll
└── README.md
```

## ⚖️ License
Fan-mod. MiSide (c) AIHASTO. Code is MIT.

---
**Author**: misrabubakr
**Game**: MiSide 0.93.2 (RePack SE7EN)
**Mod versions**: AlwaysAI v1.0, MiSidePeaceMode v1.1.3
