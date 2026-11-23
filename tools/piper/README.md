# Piper TTS — голоси реплік

Офлайн-синтез мовлення для реплік гри (`tools/audio/voices.py` → `Assets/_Project/Audio/Voice/`).
Бінарник і модель у git не входять (`.gitignore`) — завантажити:

```bash
cd tools/piper
curl -L https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_linux_x86_64.tar.gz | tar xz
mkdir -p voices && B=https://huggingface.co/rhasspy/piper-voices/resolve/main/uk/uk_UA/ukrainian_tts/medium
for f in uk_UA-ukrainian_tts-medium.onnx uk_UA-ukrainian_tts-medium.onnx.json MODEL_CARD; do curl -L -o voices/$f $B/$f; done
```

## Ліцензії
- Piper (rhasspy/piper, реліз 2023.11.14-2) — MIT.
- Голос `uk_UA-ukrainian_tts-medium` (3 мовці: lada, mykyta, tetiana) — датасет під **CC0**
  (MODEL_CARD: https://github.com/OHF-Voice/voice-datasets). Згенеровані кліпи можна вільно класти в репозиторій.
