# MiSide — AlwaysAI Mod (Peace Mode uchun)

> AI bilan to'liq gaplashish moduli. MiSide o'yinining Peace Mode rejimiga
> qo'shimcha: Mita/Cappie endi **AI bilan haqiqiy suhbat quradi** — tayyor (scripted) gaplar emas.

## ⚠️ Ogohlantirish
- Bu **fan-mod**, AIHASTO bilan aloqasi yo'q.
- O'yin 0.93.2 (RePack SE7EN, 7launcher) bilan sinovdan o'tgan.
- O'yinni ruxsatingizsiz ochish yo'q — o'zingiz ochasiz.

## 🚀 Imkoniyatlar (AlwaysAI)

### Asosiy tugmalar
| Tugma | Vazifa |
|---|---|
| **T** | AI chat oynasini ochadi (menyu emas, darhol yozish) |
| **Enter** | Yozganingizni yuboradi |
| **ESC** | Chatni yopadi (mouse bo'shaydi) |
| **E** | Interaksiya (Peace Mode menyusi) |

### To'liq AI
- **Har xil joyda AI**: yurib yurganingizda Mita o'zi AI bilan gapiradi (idle talk).
- **Har bir hodisada AI**: sillash (head pat), quchoqlash (hug), sovg'a (gift), ovqat (meal/cook), uyqu (sleep) — hammasi AI reaksiyasi bilan.
- **Kontekst 1M token**: 2000 xabar suhbat tarixi, model `qwen/qwen4-35b-a3b` (native 1M context).
- **Xotira**: har Mita uchun alohida memory fayl, avtomatik compact qilinadi.
- **HUD ko'rsatkichi**: yuqori o'ng burchakda `2.2K/1M (1%)` — qancha kontekst ishlatilgani.
- **Ovoz (TTS)**: Edge-TTS orqali Mita AI javoblarini ovoz bilan aytadi (default o'chiq, yoqish mumkin).

## 📦 O'rnatish

```
1. D:\MiSide papkasini oching (o'yin papkasi).
2. BepInEx\plugins\ papkasida AlwaysAI.dll va MiSidePeaceMode.dll tursin.
3. O'yinni oching (MiSideFull.exe yoki 7launcher).
4. Asosiy menyu → Peaceful Mode.
5. 7 Mita ichidan tanlang (masalan Cappie).
6. T tugmasini bosing va gaplashishni boshlang!
```

## 🔧 Sozlamalar
`BepInEx\config\com.abubakr.miside.alwaysai.cfg`:

| Sozlama | Default | Tavsif |
|---|---|---|
| Enabled | true | Plugin yoqilganmi |
| EOpensChat | false | E ham darhol chat ochsinmi |
| AiIdleTalk | false | Idle AI (o'zi gapirishi) — eksperimental |
| AiTopics | true | Talk mavzulari AI orqali |
| HistoryLimit | 2000 | Kontekst xabarlar soni |
| MaxTokens | 800 | Javob token limiti |
| TTS | false | Ovoz bilan gapirish |
| Voice | en-US-AnaNeural | Edge-TTS ovozi (Cappie'ga mos) |

## 🧠 AI sozlamalari (kr.miside.peacemode.cfg)
`[AiChat]` bo'limida:
```
Enabled = true
Endpoint = https://integrate.api.nvidia.com/v1/chat/completions
Model = qwen/qwen4-35b-a3b
ApiKey = <SIZNING KALITINGIZ>
```
API kalitini **o'zingiz kiriting** (bu repoda yo'q — xavfsizlik uchun).

## 📁 Repozitoriya tuzilishi
```
MiSide/
├── AlwaysAI/            # Asosiy mod (Harmony patchlar, AI chat, HUD)
│   ├── Plugin.cs
│   ├── AlwaysAIHooks.cs
│   ├── FullAIHooks.cs   # Hodisalar AI (pat/hug/gift/meal/sleep)
│   ├── HudContextPatch.cs
│   ├── VoicePlayback.cs # TTS ijro
│   └── InputLimitPatch.cs
├── TTS/                 # Edge-TTS protsessori
├── Patcher/             # MiSidePeaceMode.dll characterLimit patchi
├── LoveMod/             # Eski sevgi modlari (Kiss/Hug) + ikonka
├── BepInEx/plugins/     # AlwaysAI.dll + MiSidePeaceMode.dll
└── README.md
```

## ⚖️ Litsenziya
Fan-mod. MiSide (c) AIHASTO. Kod MIT.

---
**Yaratuvchi**: misrabubakr
**O'yin**: MiSide 0.93.2 (RePack SE7EN)
**Mod turlari**: AlwaysAI v1.0, MiSidePeaceMode v1.1.3
