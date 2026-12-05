// Browser helpers for the Blazor UI: focus and keyboard, accents, speech, sounds, confetti.
(() => {
  const isTouch = matchMedia("(pointer: coarse)").matches;

  // Buttons marked data-keep-focus must not take focus from the answer box (that would close a phone keyboard).
  document.addEventListener("mousedown", e => {
    if (e.target.closest("[data-keep-focus]")) e.preventDefault();
  }, true);

  // Buttons marked data-kbd open the keyboard during the tap itself (iOS only opens it inside a user gesture):
  // focus the named input if it exists, else an off-screen proxy; focus then moves to the real box after render.
  document.addEventListener("click", e => {
    const b = e.target.closest("[data-kbd]");
    unlockAudio();
    if (!b || !isTouch) return;
    const target = document.getElementById(b.dataset.kbd || "") || document.getElementById("kbd-proxy");
    if (target) target.focus({ preventScroll: true });
  }, true);

  let audio = null;
  function unlockAudio() {
    if (!audio) {
      try { audio = new (window.AudioContext || window.webkitAudioContext)(); } catch { return; }
    }
    if (audio.state === "suspended") audio.resume();
    // iOS also wants speech started from a tap once.
    if (!window.dictee.spoke && "speechSynthesis" in window) {
      window.dictee.spoke = true;
      speechSynthesis.speak(new SpeechSynthesisUtterance(""));
    }
  }

  function tone(freq, start, dur, type = "sine", gain = 0.12) {
    const t = audio.currentTime + start;
    const o = audio.createOscillator(), g = audio.createGain();
    o.type = type; o.frequency.setValueAtTime(freq, t);
    g.gain.setValueAtTime(0, t);
    g.gain.linearRampToValueAtTime(gain, t + 0.01);
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    o.connect(g).connect(audio.destination);
    o.start(t); o.stop(t + dur + 0.02);
  }

  const sounds = {
    good:  () => { tone(784, 0, .12, "triangle"); tone(1175, .08, .2, "triangle"); },
    combo: () => { tone(784, 0, .1, "triangle"); tone(988, .07, .1, "triangle"); tone(1319, .14, .25, "triangle"); },
    bad:   () => { tone(220, 0, .18, "square", .05); tone(185, .12, .22, "square", .05); },
    tap:   () => tone(660, 0, .07, "sine", .08),
    start: () => { tone(523, 0, .1); tone(659, .1, .1); tone(784, .2, .18); },
    dance: () => [659, 784, 659, 880, 784, 988, 1047].forEach((f, i) => tone(f, i * .13, .12, "square", .05)),
    feather: () => [1568, 1319, 1175, 1047].forEach((f, i) => tone(f, i * .09, .18, "sine", .07)),
    disco: () => [523, 659, 784, 659, 523, 659, 784, 1047, 988, 1047].forEach((f, i) => tone(f, i * .1, .1, "sawtooth", .04)),
    win:   () => [523, 659, 784, 1047, 784, 1047].forEach((f, i) => tone(f, i * .11, .22, "triangle", .1)),
  };

  const reduceMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;

  window.dictee = {
    spoke: false,
    focus(id) {
      const el = document.getElementById(id);
      if (!el) return;
      el.focus({ preventScroll: true });
      // Keep the question and the answer box in view above a phone keyboard.
      const panel = el.closest(".panel");
      if (panel && isTouch) window.scrollTo({ top: panel.getBoundingClientRect().top + scrollY - 8, behavior: "smooth" });
    },
    blur() {
      if (document.activeElement) document.activeElement.blur();
    },
    /** Share a link: the phone's share sheet when there is one, otherwise copy it. Returns what happened. */
    async share(url, title) {
      if (navigator.share && isTouch) {
        try { await navigator.share({ title, url }); return "shared"; }
        catch (e) { if (e.name === "AbortError") return ""; }
      }
      try { await navigator.clipboard.writeText(url); return "copied"; } catch { return ""; }
    },
    insert(id, text) {
      const el = document.getElementById(id);
      if (!el) return "";
      const start = el.selectionStart ?? el.value.length;
      const end = el.selectionEnd ?? el.value.length;
      el.value = el.value.slice(0, start) + text + el.value.slice(end);
      el.focus({ preventScroll: true });
      el.setSelectionRange(start + text.length, start + text.length);
      return el.value;
    },
    voice: null,
    // Neural recordings made with Piper at deploy time (audio/index.json maps answer -> mp3).
    recordings: null,
    buffers: {},
    loadRecordings() {
      if (this.recordings) return this.recordings;
      this.recordings = fetch("audio/index.json", { cache: "no-cache" })
        .then(r => r.ok ? r.json() : {})
        .catch(() => ({}));
      return this.recordings;
    },
    // Best device voice for anything without a recording: natural/neural voices first, then French Canada.
    pickVoice() {
      const voices = speechSynthesis.getVoices().filter(v => v.lang && v.lang.toLowerCase().startsWith("fr"));
      const score = v => {
        const n = v.name.toLowerCase();
        let s = 0;
        if (/natural|neural|online|premium|enhanced|wavenet/.test(n)) s += 50;
        if (/google/.test(n)) s += 30;
        if (/amélie|amelie|audrey|thomas|sylvie|denise|antoine|jean|marie|chantal/.test(n)) s += 15;
        if (v.lang === "fr-CA") s += 5;
        if (/espeak|compact/.test(n)) s -= 40;
        return s;
      };
      this.voice = voices.sort((a, b) => score(b) - score(a))[0] || null;
    },
    speakDevice(text, rate = 1) {
      if (!("speechSynthesis" in window)) return;
      if (!this.voice) this.pickVoice();
      speechSynthesis.cancel();
      const u = new SpeechSynthesisUtterance(text);
      u.lang = this.voice ? this.voice.lang : "fr-FR";
      if (this.voice) u.voice = this.voice;
      u.rate = rate > 1 ? 1.3 : 0.9;
      u.pitch = rate > 1 ? 1.9 : 1;
      speechSynthesis.speak(u);
    },
    current: null,
    // rate > 1 is Coco's parrot voice: the recording played faster, which also raises its pitch.
    async speak(text, rate = 1) {
      const key = (text || "").normalize("NFC").trim();
      const map = await this.loadRecordings();
      const file = map[key];
      if (!file) { this.speakDevice(key, rate); return; }
      try {
        if (!audio) unlockAudio();
        if (!audio) throw new Error("no audio");
        if (audio.state === "suspended") await audio.resume();
        let buf = this.buffers[file];
        if (!buf) {
          const data = await (await fetch("audio/" + file)).arrayBuffer();
          buf = this.buffers[file] = await audio.decodeAudioData(data);
        }
        if (this.current) { try { this.current.stop(); } catch { } }
        if ("speechSynthesis" in window) speechSynthesis.cancel();
        const src = audio.createBufferSource();
        src.buffer = buf;
        src.playbackRate.value = rate;
        src.connect(audio.destination);
        src.start();
        this.current = src;
      } catch {
        this.speakDevice(key, rate);
      }
    },
    sound(name) {
      try {
        if (!audio) unlockAudio();
        if (audio && sounds[name]) sounds[name]();
      } catch { /* sound is a bonus */ }
    },
    shake(id) {
      const el = document.getElementById(id);
      if (!el || reduceMotion) return;
      el.classList.remove("shake");
      void el.offsetWidth;
      el.classList.add("shake");
    },
    confetti(count) {
      if (reduceMotion) return;
      const colors = ["#ff5d8f", "#ffd23f", "#3bceac", "#5aa9e6", "#a66cff", "#ff8c42", "#8ccf5b"];
      const shapes = ["", "", "", "⭐", "🌸", "✨"];
      const layer = document.createElement("div");
      layer.className = "confetti";
      document.body.appendChild(layer);
      for (let i = 0; i < count; i++) {
        const p = document.createElement("span");
        const shape = shapes[Math.floor(Math.random() * shapes.length)];
        p.textContent = shape;
        if (!shape) p.style.background = colors[i % colors.length];
        p.className = shape ? "piece emoji" : "piece";
        p.style.left = Math.random() * 100 + "vw";
        p.style.setProperty("--drift", (Math.random() * 200 - 100) + "px");
        p.style.setProperty("--spin", (Math.random() * 720 - 360) + "deg");
        p.style.animationDuration = (1.6 + Math.random() * 1.6) + "s";
        p.style.animationDelay = (Math.random() * 0.4) + "s";
        layer.appendChild(p);
      }
      setTimeout(() => layer.remove(), 4000);
    }
  };
  if ("speechSynthesis" in window) speechSynthesis.onvoiceschanged = () => window.dictee.pickVoice();
  window.dictee.loadRecordings();
})();
