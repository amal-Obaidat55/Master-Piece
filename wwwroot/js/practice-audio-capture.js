class PracticeAudioCapture extends AudioWorkletProcessor {
  constructor() {
    super();
    this.block = new Float32Array(Math.round(sampleRate / 4));
    this.count = 0;
    this.port.onmessage = () => {
      this.sendBlock();
      this.port.postMessage(null);
    };
  }

  sendBlock() {
    if (!this.count) return;
    const samples = this.count === this.block.length ? this.block : this.block.slice(0, this.count);
    this.port.postMessage(samples, [samples.buffer]);
    this.block = new Float32Array(Math.round(sampleRate / 4));
    this.count = 0;
  }

  process(inputs) {
    const input = inputs[0]?.[0];
    if (!input) return true;
    for (const sample of input) {
      this.block[this.count++] = sample;
      if (this.count === this.block.length) this.sendBlock();
    }
    return true;
  }
}

registerProcessor('practice-audio-capture', PracticeAudioCapture);
