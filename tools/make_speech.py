#!/usr/bin/env python3
"""Pre-record every answer the quiz can read aloud with Piper (neural TTS), as small MP3s for the web app.

Usage: make_speech.py <answers.txt> <out dir> <voice.onnx>
Run it with the Piper venv's python. Incremental: existing recordings are kept, recordings for answers that
no longer exist are removed, and <out dir>/index.json maps each answer (NFC) to its file.
"""
import hashlib, json, os, subprocess, sys, tempfile, unicodedata, wave
from piper import PiperVoice, SynthesisConfig

answers_path, out_dir, voice_path = sys.argv[1:4]
os.makedirs(out_dir, exist_ok=True)
answers = [unicodedata.normalize("NFC", a.strip()) for a in open(answers_path, encoding="utf-8") if a.strip()]

# Slightly slower than normal speech, for dictation.
config = SynthesisConfig(length_scale=1.15, noise_scale=0.6, noise_w_scale=0.8, normalize_audio=True)
voice = None
index, made = {}, 0
for text in answers:
    # The voice and settings are part of the name, so a new voice never reuses a file cached by Cloudflare.
    tag = f"{os.path.basename(voice_path)}|{config.length_scale}|{text}"
    name = hashlib.sha1(tag.encode("utf-8")).hexdigest()[:16] + ".mp3"
    index[text] = name
    target = os.path.join(out_dir, name)
    if os.path.exists(target):
        continue
    voice = voice or PiperVoice.load(voice_path)
    with tempfile.NamedTemporaryFile(suffix=".wav") as tmp:
        with wave.open(tmp.name, "wb") as wav:
            voice.synthesize_wav(text, wav, syn_config=config)
        # A short lead-in keeps phones from clipping the first syllable.
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", tmp.name,
                        "-af", "adelay=120,apad=pad_dur=0.1", "-ac", "1", "-ar", "22050", "-b:a", "48k", target], check=True)
    made += 1

for old in os.listdir(out_dir):
    if old.endswith(".mp3") and old not in index.values():
        os.remove(os.path.join(out_dir, old))
with open(os.path.join(out_dir, "index.json"), "w", encoding="utf-8") as f:
    json.dump(index, f, ensure_ascii=False, sort_keys=True)
print(f"speech: {len(index)} answers, {made} newly recorded")
