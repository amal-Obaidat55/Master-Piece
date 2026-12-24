// Recording is requested only after the learner clicks the record button.
window.SpeakUpTrainingRecorder = class {
  constructor(button, status, playback, language, changed) {
    Object.assign(this, { button, status, playback, language, changed });
    this.generation = 0;
    button.addEventListener('click', () => void this.toggle());
  }
  async toggle() {
    if (this.recorder?.state === 'recording') { this.recorder.stop(); return; }
    const ar = this.language() === 'ar';
    if (!navigator.mediaDevices?.getUserMedia || !window.MediaRecorder) {
      this.status.textContent = ar ? 'التسجيل غير متاح في هذا المتصفح. استخدم متصفحًا يدعم الميكروفون على HTTPS أو localhost.' : 'Recording needs a supported browser on HTTPS or localhost.';
      return;
    }
    this.reset();
    const generation = this.generation;
    this.busy = true;
    this.changed();
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      if (generation !== this.generation) { stream.getTracks().forEach(track => track.stop()); return; }
      this.stream = stream;
      this.recorder = new MediaRecorder(stream);
      const chunks = [];
      this.recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
      this.recorder.onstop = async () => {
        clearTimeout(this.timeout);
        stream.getTracks().forEach(track => track.stop());
        this.button.disabled = true;
        try {
          const blob = await this.wav(new Blob(chunks, { type: this.recorder.mimeType }));
          if (generation !== this.generation) return;
          this.data = blob;
          this.url = URL.createObjectURL(blob);
          this.playback.src = this.url;
          this.playback.hidden = false;
          this.status.textContent = ar ? 'التسجيل جاهز. أرسله للمراجعة أو سجّل مرة أخرى.' : 'Recording ready. Submit it for feedback or record again.';
        } catch {
          this.status.textContent = ar ? 'تعذّر تجهيز التسجيل. حاول التسجيل مرة أخرى.' : 'Could not prepare the recording. Record again.';
        } finally {
          if (generation === this.generation) { this.busy = false; this.button.disabled = false; this.button.textContent = ar ? 'سجّل إجابتك' : 'Record answer'; this.changed(); }
        }
      };
      this.recorder.start();
      this.timeout = setTimeout(() => { if (this.recorder?.state === 'recording') this.recorder.stop(); }, 120000);
      this.button.textContent = ar ? 'أوقف التسجيل' : 'Stop recording';
      this.status.textContent = ar ? 'جاري التسجيل… حد أقصى دقيقتين.' : 'Recording… up to two minutes.';
    } catch {
      this.busy = false;
      this.stream?.getTracks().forEach(track => track.stop());
      this.status.textContent = ar ? 'تعذّر الوصول للميكروفون. اسمح باستخدامه أو اكتب إجابتك للتدريب النصّي.' : 'Could not access the microphone. Allow it or type an answer for text practice.';
      this.changed();
    }
  }
  reset() {
    this.generation++;
    clearTimeout(this.timeout);
    if (this.recorder?.state === 'recording') { this.recorder.onstop = null; this.recorder.stop(); }
    this.stream?.getTracks().forEach(track => track.stop());
    if (this.url) URL.revokeObjectURL(this.url);
    this.data = null;
    this.url = null;
    this.busy = false;
    this.playback.pause();
    this.playback.removeAttribute('src');
    this.playback.hidden = true;
    this.status.textContent = '';
    this.button.disabled = false;
    this.button.textContent = this.language() === 'ar' ? 'سجّل إجابتك' : 'Record answer';
    this.changed();
  }
  async wav(blob) {
    const context = new AudioContext();
    let decoded;
    try { decoded = await context.decodeAudioData(await blob.arrayBuffer()); }
    finally { await context.close(); }
    const offline = new OfflineAudioContext(1, Math.ceil(decoded.duration * 16000), 16000);
    const source = offline.createBufferSource();
    source.buffer = decoded;
    source.connect(offline.destination);
    source.start();
    const samples = (await offline.startRendering()).getChannelData(0);
    const bytes = new ArrayBuffer(44 + samples.length * 2);
    const view = new DataView(bytes);
    const text = (offset, value) => [...value].forEach((char, index) => view.setUint8(offset + index, char.charCodeAt(0)));
    text(0, 'RIFF'); view.setUint32(4, bytes.byteLength - 8, true); text(8, 'WAVE'); text(12, 'fmt ');
    view.setUint32(16, 16, true); view.setUint16(20, 1, true); view.setUint16(22, 1, true);
    view.setUint32(24, 16000, true); view.setUint32(28, 32000, true); view.setUint16(32, 2, true); view.setUint16(34, 16, true);
    text(36, 'data'); view.setUint32(40, samples.length * 2, true);
    samples.forEach((value, index) => { const sample = Math.max(-1, Math.min(1, value)); view.setInt16(44 + index * 2, sample * (sample < 0 ? 32768 : 32767), true); });
    return new Blob([bytes], { type: 'audio/wav' });
  }
};
