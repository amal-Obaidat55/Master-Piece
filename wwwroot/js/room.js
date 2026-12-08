
const questionItems = $$('#questions li');
const lobby = $('#s-lobby');
const stage = $('#s-room');
const doneBtn = $('#btn-done');
const recBtn = $('#btn-rec');
const finishForm = $('#finish-form');
const voiceNotes = $('#voice-notes');
const typeInput = $('#type-input');
const answerWait = $('#answer-wait');
const answerWaitText = $('#answer-wait-text');
const transcriptStatus = $('#transcript-status') ?? document.createElement('p');
if (!transcriptStatus.isConnected) {
  transcriptStatus.className = 'small rm__muted';
  transcriptStatus.setAttribute('role', 'status');
  voiceNotes.after(transcriptStatus);
}
const readQuestions = $('#opt-read');
const interviewer = $('#virtual-interviewer');
const interviewerStatus = $('#interviewer-status');
const interviewerFace = createInterviewerFace(interviewer.querySelector('.interviewer__portrait'));
const lobbyLevel = $('#mic-level');
const roomLevel = $('#room-level');
const cameraPreview = $('#cam');
const cameraVideo = $('#cam-video');
const cameraButtons = $$('[data-camera-toggle]');
const hasMediaDevices = typeof navigator.mediaDevices?.getUserMedia === 'function';
const localVoice = finishForm.dataset.localVoice === 'true';
const arabicInterview = (finishForm.dataset.interviewLanguage || '').toLowerCase().split('-')[0] === 'ar';
const durationSeconds = Number(finishForm.dataset.duration) * 60;
const typedAnswers = [];
const audioAnswers = [];
const transcriptAnswers = [];
const deliveryObservations = [];
const clearedAnswers = new Set();
let recorder;
let audioReady;
let busy = false;
let submitting = false;
let stopping;
let speechContext;
let speechSource;
let speechRequest;
let playbackVersion = 0;

let current = 0;                
let typeMode = false;            
let recording = false;
let answerSeconds = 0;           
let timePerQuestion = 120;       
let questionTimer = null;
let clockTimer = null;
let totalSeconds = Math.max(0, durationSeconds - Number(finishForm.dataset.seconds));
let micStream = null;
let cameraStream = null;
let cameraRequest = null;
let stopLevelMeter;

function formatTime(sec) {
  const m = Math.floor(sec / 60);
  const s = sec % 60;
  return m + ':' + String(s).padStart(2, '0');
}


function updateBeginButton() {
  const ready = typeMode || micStream;
  $('#btn-begin').disabled = !ready;
  $('#begin-note').textContent = ready
    ? (typeMode ? 'You will type your answers.' : 'Your microphone is ready.')
    : 'Test your microphone, or choose to type your answers.';
}

$('#btn-mic').addEventListener('click', function () {
  this.disabled = true;
  stopLevelMeter?.();
  micStream?.getTracks().forEach(track => track.stop());
  micStream = null;
  updateBeginButton();
  navigator.mediaDevices.getUserMedia({ audio: true }).then(function (stream) {
    if (!stage.hidden || submitting) {
      stream.getTracks().forEach(track => track.stop());
      return;
    }
    micStream = stream;
    $('#mic-status').textContent = 'Listening. Say a few words';
    $('#mic-pill').className = 'pill pill--brand';
    $('#mic-pill').textContent = 'Listening';
    $('#btn-mic span').textContent = 'Test again';
    watchMicLevel(lobbyLevel, level => {
      if (level <= .12 || $('#mic-pill').classList.contains('pill--ok')) return;
      $('#mic-status').textContent = 'We can hear you';
      $('#mic-pill').className = 'pill pill--ok';
      $('#mic-pill').textContent = 'Working';
    });
    updateBeginButton();
  }).catch(function () {
    $('#mic-status').textContent = 'Microphone access is blocked';
    $('#mic-pill').className = 'pill pill--bad';
    $('#mic-pill').textContent = 'Blocked';
    $('#mic-help').textContent = 'Allow microphone access in your browser, then test again. Or choose to type your answers.';
  }).finally(() => { this.disabled = false; });
});

function watchMicLevel(meter, onLevel) {
  stopLevelMeter?.();
  const stream = micStream;
  if (!stream?.active || typeof AudioContext !== 'function') return;
  let audio;
  let analyser;
  try {
    audio = new AudioContext();
    analyser = audio.createAnalyser();
    analyser.fftSize = 1024;
    audio.createMediaStreamSource(stream).connect(analyser);
  } catch {
    audio?.close().catch(() => {});
    return;
  }
  const data = new Uint8Array(analyser.fftSize);
  let frame;
  function stop() {
    cancelAnimationFrame(frame);
    stopLevelMeter = undefined;
    meter.style.width = '0%';
    audio.close().catch(() => {});
  }
  function tick() {
    if (!stream.active) { stop(); return; }
    analyser.getByteTimeDomainData(data);
    let sum = 0;
    data.forEach(function (v) { sum += Math.pow((v - 128) / 128, 2); });
    const level = Math.min(1, Math.sqrt(sum / data.length) * 4);
    meter.style.width = (level * 100) + '%';
    onLevel?.(level);
    frame = requestAnimationFrame(tick);
  }
  stopLevelMeter = stop;
  audio.resume().catch(() => {});
  tick();
}

function updateCameraControls() {
  cameraPreview.hidden = !cameraStream;
  for (const button of cameraButtons) {
    button.disabled = !hasMediaDevices || !!cameraRequest;
    button.setAttribute('aria-expanded', String(!!cameraStream));
    $('span', button).textContent = cameraStream ? 'Hide camera' : 'Show camera';
  }
}

function stopCamera() {
  cameraRequest = null;
  cameraStream?.getTracks().forEach(track => track.stop());
  cameraStream = null;
  cameraVideo.srcObject = null;
  updateCameraControls();
}

async function toggleCamera() {
  if (cameraStream) { stopCamera(); return; }
  if (!hasMediaDevices || cameraRequest) return;
  const request = navigator.mediaDevices.getUserMedia({ video: true, audio: false });
  cameraRequest = request;
  updateCameraControls();
  try {
    const stream = await request;
    if (cameraRequest !== request) {
      stream.getTracks().forEach(track => track.stop());
      return;
    }
    cameraStream = stream;
    cameraVideo.srcObject = stream;
    for (const track of stream.getVideoTracks()) {
      track.addEventListener('ended', () => { if (cameraStream === stream) stopCamera(); }, { once: true });
    }
  } catch {
    if (cameraRequest === request) showToast('We couldn’t open your camera. You can continue without it.', 'bad');
  } finally {
    if (cameraRequest === request) {
      cameraRequest = null;
      updateCameraControls();
    }
  }
}

for (const button of cameraButtons) button.addEventListener('click', toggleCamera);
updateCameraControls();
window.addEventListener('pagehide', stopCamera);

$('#opt-type').addEventListener('change', function () { typeMode = this.checked; updateBeginButton(); });


if (!hasMediaDevices) {
  $('#opt-type').checked = true;
  $('#opt-type').disabled = true;
  $('#btn-mic').disabled = true;
  typeMode = true;
  updateBeginButton();
}
if (!window.MediaRecorder) {
  $('#opt-type').checked = true;
  $('#opt-type').disabled = true;
  $('#btn-mic').disabled = true;
  typeMode = true;
  updateBeginButton();
}



$('#btn-begin').addEventListener('click', async function () {
  const position = Number(finishForm.dataset.position);
  if (readQuestions.checked) {
    const unlocked = unlockQuestionSpeech();
    this.disabled = true;
    $('#begin-note').textContent = 'Preparing question audio…';
    const audio = await waitForQuestionSpeech(position);
    if (!audio) {
      this.disabled = false;
      $('#begin-note').textContent = arabicInterview ? 'الصوت ما جهز. جرّب بدء المقابلة مرة ثانية.' : 'Audio is not ready. Try starting the interview again.';
      showToast(arabicInterview ? 'ما ظهر السؤال لأن صوته ما جهز.' : 'The question stayed hidden because its audio was not ready.', 'bad');
      return;
    }
    await unlocked;
  }
  stopLevelMeter?.();
  $('#room-camera').append(cameraPreview);
  lobby.hidden = true;
  stage.hidden = false;
  if (cameraStream) cameraVideo.play().catch(() => {});
  $('#ans-voice').hidden = typeMode;
  $('#ans-type').hidden = !typeMode;
  if (typeMode) typeInput.parentElement.append(answerWait);
  recBtn.hidden = typeMode;
  $('#rm-clock').hidden = false;
  $('#rm-clock-t').textContent = formatTime(totalSeconds);

  clockTimer = setInterval(function () {                 
    if (busy || stopping) return;
    totalSeconds--;
    $('#rm-clock-t').textContent = formatTime(totalSeconds);
    $('#rm-clock').classList.toggle('is-low', totalSeconds <= 60);
    if (totalSeconds <= 0) finishInterview();
  }, 1000);

  showQuestion(position);
});

function showAnswerLoading(message) {
  const field = typeMode ? typeInput : voiceNotes;
  field.readOnly = true;
  field.setAttribute('aria-busy', 'true');
  answerWait.hidden = false;
  answerWaitText.textContent = message;
  return () => {
    answerWaitText.textContent = '';
    answerWait.hidden = true;
    field.removeAttribute('aria-busy');
    field.readOnly = false;
  };
}


function showQuestion(i) {
  current = i;
  const item = questionItems[i];
  const total = questionItems.length;
  timePerQuestion = Number(item.dataset.time);

  $('#q-label').textContent = 'Question ' + (i + 1);
  $('#q-text').textContent = item.textContent.trim();
  $('#q-hint').textContent = item.dataset.hint;
  $('#q-hint').hidden = !item.dataset.hint;
  $('#q-count').textContent = 'Question ' + (i + 1) + ' of ' + total;
  $('#q-progress').style.width = (i / total * 100) + '%';
  $('#done-label').textContent = (i === total - 1) ? 'Finish' : 'Done';
  $('#type-input').value = typedAnswers[i] ?? (clearedAnswers.has(i) ? '' : item.dataset.answer ?? '');
  voiceNotes.value = item.dataset.transcript || item.dataset.answer || '';
  const transcriptDetails = voiceNotes.closest('details');
  if (transcriptDetails) transcriptDetails.open = true;
  voiceNotes.readOnly = false;
  transcriptStatus.textContent = voiceNotes.value ? 'Edit the transcript if needed.' : '';
  $('#type-input').dispatchEvent(new Event('input'));

 
  const card = $('#q-card');
  card.classList.remove('is-swapping');
  void card.offsetWidth;                                 
  card.classList.add('is-swapping');

  answered = hasRecording(i);
  setRecording(false);
  if (!answered) recBtn.querySelector('#rec-btn-label').textContent = 'Start answering';
  if (typeMode) doneBtn.disabled = false;

  answerSeconds = 0;
  paintTimer();
  clearInterval(questionTimer);
  questionTimer = setInterval(tickQuestion, 1000);
  if (readQuestions.checked) speakQuestion();
}

function paintTimer() {
  const text = formatTime(answerSeconds) + ' / ' + formatTime(timePerQuestion);
  $('#a-time').textContent = text;
  $('#a-time-t').textContent = text;
}

function tickQuestion() {
  if (typeMode || recording && !stopping) answerSeconds++;
  paintTimer();
  if (answerSeconds >= timePerQuestion) nextQuestion();  
}

$('#type-input').addEventListener('input', function () {
  const words = this.value.trim().split(/\s+/).filter(Boolean).length;
  $('#type-count').textContent = words ? words + (words === 1 ? ' word' : ' words') : '';
});


let answered = false;                                    

function hasRecording(index) {
  return Boolean(audioAnswers[index]) || !clearedAnswers.has(index) && typedAnswers[index] === undefined &&
    questionItems[index].dataset.recorded === 'true';
}

function storeTypedAnswer() {
  const text = $('#type-input').value.trim();
  if (text) {
    if (text !== questionItems[current].dataset.answer || clearedAnswers.has(current)) typedAnswers[current] = text;
    else delete typedAnswers[current];
    delete audioAnswers[current];
    delete transcriptAnswers[current];
    clearedAnswers.delete(current);
  } else if (questionItems[current].dataset.answer || typedAnswers[current] !== undefined) {
    delete typedAnswers[current];
    clearedAnswers.add(current);
  }
}

function setRecording(on) {
  recording = on;
  if (on) answered = true;
  $('#rec-state').classList.toggle('is-live', on);
  $('#rec-label').textContent = on ? 'Recording' : (answered ? 'Answer recorded' : 'Ready');
  recBtn.classList.toggle('is-live', on);
  if (on) watchMicLevel(roomLevel);
  else stopLevelMeter?.();
  if (on) $('#rec-btn-label').textContent = 'Stop';
  else if (answered) $('#rec-btn-label').textContent = 'Record again';
  recBtn.setAttribute('aria-label', $('#rec-btn-label').textContent);
  if (!typeMode) doneBtn.disabled = !answered;
}

recBtn.addEventListener('click', async function () {
  if (busy || stopping) return;
  if (recording) { await stopRecording(); return; }
  stopQuestionSpeech();
  answerSeconds = 0;
  const index = current;
  try {
    const mimeType = ['audio/webm;codecs=opus', 'audio/ogg;codecs=opus', 'audio/mp4']
      .find(type => MediaRecorder.isTypeSupported(type));
    recorder = new MediaRecorder(micStream, { audioBitsPerSecond: 32000, ...(mimeType ? { mimeType } : {}) });
    const chunks = [];
    recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
    recorder.start();
    const capture = localVoice ? startTranscriptCapture(index) : null;
    voiceNotes.value = '';
    voiceNotes.readOnly = true;
    transcriptStatus.textContent = arabicInterview
      ? localVoice ? 'رح يظهر نص مبدئي أثناء الحكي، وبنفرّغ التسجيل كامل بعد ما توقف.' : 'رح يظهر التفريغ بعد إيقاف التسجيل.'
      : localVoice ? 'Your words will appear here as you speak.' : 'Your transcript will appear after recording.';
    audioReady = new Promise(resolve => {
      recorder.onstop = async () => {
        try {
          const samples = await capture?.stop();
          const blob = new Blob(chunks, { type: recorder.mimeType });
          if (!blob.size && !samples?.length) return;
          const { audio, delivery, samples: complete } = await prepareRecording(blob, samples);
          audioAnswers[index] = audio;
          deliveryObservations[index] = delivery;
          delete typedAnswers[index];
          clearedAnswers.delete(index);
          const finalTranscript = await transcribeRecording(index, audio, complete).catch(() => '');
          const transcript = finalTranscript || voiceNotes.value.trim();
          transcriptAnswers[index] = transcript;
          voiceNotes.value = transcript;
          transcriptStatus.textContent = arabicInterview
            ? finalTranscript ? 'راجع النص وعدّل أي كلمة لزم تصحيحها.'
              : transcript ? 'ظهر نص مبدئي فقط. راجعه وكمّله قبل الإرسال.' : 'ما قدرنا نفرّغ الكلام بوضوح. بتقدر تكتب إجابتك هون.'
            : transcript ? 'Edit the transcript if needed.' : 'No clear speech was transcribed. You can type what you said.';
        } finally {
          voiceNotes.readOnly = false;
          resolve();
        }
      };
      recorder.onerror = () => {
        capture?.stop();
        voiceNotes.readOnly = false;
        transcriptStatus.textContent = 'Recording failed. You can record again.';
        resolve();
      };
    });
    setRecording(true);
  } catch {
    showToast('Recording could not start. Check your microphone.', 'bad');
  }
});

async function prepareRecording(blob, captured) {
  let context;
  let samples = captured;
  try {
    if (blob.size) {
      context = new AudioContext();
      const decoded = await context.decodeAudioData(await blob.arrayBuffer());
      const frames = Math.ceil(decoded.duration * 16000);
      if (frames && frames <= 600 * 16000) {
        const render = new OfflineAudioContext(1, frames, 16000);
        const source = render.createBufferSource();
        source.buffer = decoded;
        source.connect(render.destination);
        source.start();
        samples = (await render.startRendering()).getChannelData(0);
      }
    }
  } catch {
    // The microphone capture is already PCM if this browser cannot decode its recording format.
  } finally {
    if (context) await context.close().catch(() => {});
  }
  if (!samples?.length) return { audio: blob };
  const wav = (localVoice || !blob.size) && samples.length * 2 + 44 <= 5_000_000 ? waveFile(samples) : null;
  return { audio: wav ?? blob, delivery: measureDelivery(samples), samples };
}

function waveFile(samples) {
  const wav = new DataView(new ArrayBuffer(44 + samples.length * 2));
  for (const [offset, tag] of [[0, 'RIFF'], [8, 'WAVE'], [12, 'fmt '], [36, 'data']]) {
    [...tag].forEach((letter, index) => wav.setUint8(offset + index, letter.charCodeAt(0)));
  }
  for (const [offset, value] of [[4, 36 + samples.length * 2], [16, 16], [24, 16000], [28, 32000], [40, samples.length * 2]])
    wav.setUint32(offset, value, true);
  for (const [offset, value] of [[20, 1], [22, 1], [32, 2], [34, 16]]) wav.setUint16(offset, value, true);
  for (let i = 0; i < samples.length; i++) wav.setInt16(44 + i * 2, Math.max(-1, Math.min(1, samples[i])) * 32767, true);
  return new Blob([wav.buffer], { type: 'audio/wav' });
}

function startTranscriptCapture(index) {
  const chunks = [];
  const preview = new AbortController();
  let context;
  let node;
  let drained;
  let finished = false;
  let previewing = false;
  let previewOffset = 0;
  const previewBlocks = arabicInterview ? 32 : 16;

  async function sendPreview() {
    if (finished || previewing || chunks.length - previewOffset < previewBlocks) return;
    const clip = joinSamples(chunks.slice(previewOffset, previewOffset + previewBlocks));
    previewOffset += previewBlocks;
    if (!clip.some(sample => Math.abs(sample) > .008)) return;
    previewing = true;
    try {
      const text = await requestTranscript(index, waveFile(clip), true, preview.signal);
      if (text && !finished && index === current) {
        voiceNotes.value = `${voiceNotes.value} ${text}`.trim().slice(0, 12000);
        voiceNotes.scrollTop = voiceNotes.scrollHeight;
      }
    } catch {
      // A preview may be unavailable while the final transcription is still usable.
    } finally {
      previewing = false;
      void sendPreview();
    }
  }

  const ready = (async () => {
    try {
      context = new AudioContext();
      if (!context.audioWorklet) return;
      await Promise.all([context.resume(), context.audioWorklet.addModule('/js/practice-audio-capture.js')]);
      if (finished) return;
      node = new AudioWorkletNode(context, 'practice-audio-capture', { channelCount: 1, channelCountMode: 'explicit' });
      node.port.onmessage = ({ data }) => {
        if (data === null) { drained?.(); return; }
        chunks.push(resampleMic(data, context.sampleRate));
        void sendPreview();
      };
      context.createMediaStreamSource(micStream).connect(node).connect(context.destination);
    } catch {
      // MediaRecorder remains available for a full transcript when the microphone worklet cannot start.
    }
  })();

  return {
    async stop() {
      if (finished) return;
      finished = true;
      preview.abort();
      await Promise.race([ready, new Promise(resolve => setTimeout(resolve, 200))]);
      if (node) {
        await new Promise(resolve => {
          const timer = setTimeout(resolve, 150);
          drained = () => { clearTimeout(timer); resolve(); };
          node.port.postMessage('finish');
        });
        node.disconnect();
        node.port.close();
      }
      if (context) await context.close().catch(() => {});
      return chunks.length ? joinSamples(chunks) : undefined;
    }
  };
}

function resampleMic(samples, sampleRate) {
  if (sampleRate === 16000) return samples;
  const step = sampleRate / 16000;
  const output = new Float32Array(Math.floor(samples.length / step));
  for (let i = 0; i < output.length; i++) {
    const start = Math.floor(i * step);
    const end = Math.min(samples.length, Math.max(start + 1, Math.floor((i + 1) * step)));
    let sum = 0;
    for (let j = start; j < end; j++) sum += samples[j];
    output[i] = sum / (end - start);
  }
  return output;
}

function joinSamples(chunks) {
  const samples = new Float32Array(chunks.reduce((count, chunk) => count + chunk.length, 0));
  let offset = 0;
  for (const chunk of chunks) {
    samples.set(chunk, offset);
    offset += chunk.length;
  }
  return samples;
}

async function requestTranscript(index, audio, preview, signal) {
  if (!finishForm.dataset.transcribe) return '';
  const data = new FormData();
  data.set('__RequestVerificationToken', finishForm.elements.__RequestVerificationToken.value);
  data.set('interview', finishForm.elements.interview.value);
  data.set('question', questionItems[index].dataset.question);
  data.set('audio', audio, 'answer');
  data.set('preview', preview);
  const response = await fetch(finishForm.dataset.transcribe, { method: 'POST', body: data, signal });
  return response.ok && response.status !== 204 ? (await response.json()).transcript ?? '' : '';
}

async function transcribeRecording(index, audio, samples) {
  if (!localVoice || audio.type === 'audio/wav' || !samples?.length) return requestTranscript(index, audio, false);
  const chunkSize = 60 * 16000;
  const transcript = [];
  for (let start = 0; start < samples.length; start += chunkSize) {
    transcript.push(await requestTranscript(index, waveFile(samples.subarray(start, start + chunkSize)), false));
  }
  return transcript.filter(Boolean).join(' ').slice(0, 12000);
}

function measureDelivery(samples) {
  const levels = [];
  const frameMs = 20;
  const frameSize = 16 * frameMs;
  for (let start = 0; start + frameSize <= samples.length; start += frameSize) {
    let energy = 0;
    for (let i = start; i < start + frameSize; i++) energy += samples[i] * samples[i];
    levels.push(Math.sqrt(energy / frameSize));
  }
  if (levels.length < 250) return;

  const sorted = [...levels].sort((a, b) => a - b);
  const noise = sorted[Math.floor(sorted.length * .2)];
  const voice = sorted[Math.floor(sorted.length * .85)];
  if (voice < .004 || voice < noise * 1.8) return;

  const threshold = Math.max(.003, noise * 2.2, voice * .12);
  const active = levels.map((level, i) => level > threshold &&
    (levels[i - 1] > threshold || levels[i + 1] > threshold));
  const last = active.lastIndexOf(true);
  if (last < 0) return;

  let speaking = 0;
  let pause = 0;
  let longestPause = 0;
  for (let i = 0; i <= last; i++) {
    if (active[i]) {
      speaking++;
      longestPause = Math.max(longestPause, pause);
      pause = 0;
    } else pause++;
  }
  return { speakingMs: speaking * frameMs, spanMs: (last + 1) * frameMs, longestPauseMs: longestPause * frameMs,
    pitchRangeTenths: measurePitchRange(samples, active, frameSize) };
}

function measurePitchRange(samples, active, frameSize) {
  const pitches = [];
  const window = 160;
  const stride = 4;
  const scores = new Float32Array(50);
  for (let frame = 0; frame < active.length - 3; frame += 6) {
    if (!active[frame] || !active[frame + 1]) continue;
    const offset = frame * frameSize;
    for (let lag = 9; lag < scores.length; lag++) {
      let dot = 0;
      let firstEnergy = 0;
      let secondEnergy = 0;
      for (let point = 0; point < window; point++) {
        const first = samples[offset + point * stride];
        const second = samples[offset + (point + lag) * stride];
        dot += first * second;
        firstEnergy += first * first;
        secondEnergy += second * second;
      }
      scores[lag] = dot / Math.sqrt(firstEnergy * secondEnergy || 1);
    }
    for (let lag = 10; lag < scores.length - 1; lag++) {
      if (scores[lag] < .72 || scores[lag] < scores[lag - 1] || scores[lag] <= scores[lag + 1]) continue;
      pitches.push(4000 / lag);
      break;
    }
  }
  if (pitches.length < 10) return undefined;
  pitches.sort((a, b) => a - b);
  const low = pitches[Math.floor(pitches.length * .2)];
  const high = pitches[Math.floor(pitches.length * .8)];
  return Math.min(360, Math.round(120 * Math.log2(high / low)));
}

async function stopRecording() {
  if (stopping) return stopping;
  if (!recording) return;
  recBtn.disabled = true;
  stopLevelMeter?.();
  transcriptStatus.textContent = '';
  const done = showAnswerLoading(arabicInterview ? 'جاري تفريغ التسجيل…' : 'Finishing your transcript…');
  if (recorder.state !== 'inactive') recorder.stop();
  stopping = audioReady.then(() => {
    done();
    answered = hasRecording(current);
    setRecording(false);
    recBtn.disabled = false;
    stopping = null;
  });
  return stopping;
}

async function nextQuestion(skip) {
  if (submitting || busy) return;
  busy = true;
  stopQuestionSpeech();
  clearInterval(questionTimer);
  await stopRecording();
  if (skip === true) {
    delete audioAnswers[current];
    delete transcriptAnswers[current];
    delete deliveryObservations[current];
    delete typedAnswers[current];
    clearedAnswers.add(current);
  } else if (typeMode) storeTypedAnswer();
  else saveTranscript();
  if (current >= questionItems.length - 1) {
    busy = false;
    finishInterview();
    return;
  }
  const data = new FormData();
  const item = questionItems[current];
  data.set('__RequestVerificationToken', finishForm.elements.__RequestVerificationToken.value);
  data.set('interview', finishForm.elements.interview.value);
  data.set('position', current);
  data.set('question', item.dataset.question);
  data.set('seconds', durationSeconds - Math.max(0, totalSeconds));
  data.set('skip', skip === true);
  if (typedAnswers[current]) data.set('text', typedAnswers[current]);
  if (transcriptAnswers[current] !== undefined) data.set('transcript', transcriptAnswers[current]);
  if (!typeMode && !audioAnswers[current] && transcriptAnswers[current] !== undefined) data.set('keepRecording', 'true');
  if (audioAnswers[current]) data.set('audio', audioAnswers[current], 'answer');
  if (audioAnswers[current] && deliveryObservations[current]) {
    for (const [key, value] of Object.entries(deliveryObservations[current])) data.set('delivery.' + key, value);
  }
  doneBtn.disabled = true;
  const done = showAnswerLoading('Preparing your next question…');
  try {
    const response = await fetch('/Job%20seeker/advance-practice', { method: 'POST', body: data });
    if (!response.ok) throw new Error('Could not save answer');
    const next = await response.json();
    questionItems[current + 1].textContent = next.text;
    questionItems[current + 1].dataset.hint = next.hint ?? '';
    if (readQuestions.checked && !await waitForQuestionSpeech(current + 1))
      throw new Error('Question audio unavailable');
    delete typedAnswers[current];
    delete audioAnswers[current];
    delete transcriptAnswers[current];
    delete deliveryObservations[current];
    clearedAnswers.delete(current);
    showQuestion(current + 1);
  } catch {
    showToast(arabicInterview ? 'السؤال التالي ما ظهر لأن صوته لسه ما جهز. جرّب مرة ثانية؛ إجابتك محفوظة.' : 'The next question stayed hidden until its audio is ready. Try again; your answer is saved.', 'bad');
    doneBtn.disabled = !typeMode && !hasRecording(current);
    questionTimer = setInterval(tickQuestion, 1000);
  } finally {
    done();
    busy = false;
  }
}

async function finishInterview(draft = false) {
  if (submitting || busy) return;
  submitting = true;
  stopQuestionSpeech();
  clearInterval(clockTimer);
  clearInterval(questionTimer);
  await stopRecording();
  if (typeMode && lobby.hidden && !clearedAnswers.has(current)) storeTypedAnswer();
  if (!typeMode && lobby.hidden && !clearedAnswers.has(current)) saveTranscript();
  const size = audioAnswers.reduce((sum, blob) => sum + blob.size, 0);
  if (size > 32_000_000 || audioAnswers.some(blob => blob.size > 5_000_000)) {
    showToast('The recordings are too large. Shorten a recording or skip an answer, then submit again.', 'bad');
    submitting = false;
    return;
  }
  stopCamera();
  stopLevelMeter?.();
  micStream?.getTracks().forEach(track => track.stop());
  finishForm.elements.seconds.value = durationSeconds - Math.max(0, totalSeconds);
  finishForm.elements.draft.value = draft;
  finishForm.elements.position.value = lobby.hidden ? current : finishForm.dataset.position;
  doneBtn.disabled = true;
  if (lobby.hidden) {
    showAnswerLoading(draft ? 'Saving your progress…' : 'Saving your answers and preparing your report. Audio review can take a few minutes.');
  } else window.speakUpLoading?.navigate();
  finishForm.submit();
}

finishForm.addEventListener('formdata', function (event) {
  typedAnswers.forEach((text, index) => event.formData.set('answer' + index, text));
  transcriptAnswers.forEach((text, index) => {
    event.formData.set('transcript' + index, text);
    if (!audioAnswers[index]) event.formData.set('keepRecording' + index, 'true');
  });
  audioAnswers.forEach((blob, index) => {
    event.formData.set('audio' + index, blob, 'answer-' + index);
    if (deliveryObservations[index]) event.formData.set('delivery' + index, JSON.stringify(deliveryObservations[index]));
  });
  clearedAnswers.forEach(index => event.formData.set('clear' + index, 'true'));
});

function saveTranscript() {
  const item = questionItems[current];
  const text = voiceNotes.value.trim();
  const saved = item.dataset.transcript || item.dataset.answer || '';
  if (audioAnswers[current] || (item.dataset.recorded === 'true' && text !== saved)) transcriptAnswers[current] = text;
}

doneBtn.addEventListener('click', function () {
  if (typeMode && !$('#type-input').value.trim()) {
    showToast('Type your answer first, or skip the question.', 'bad');
    $('#type-input').focus();
    return;
  }
  nextQuestion();
});
$('#skip-confirm').addEventListener('click', () => {
  if (busy || submitting) return;
  $('#type-input').value = '';
  nextQuestion(true);
});
$('#save-leave').addEventListener('click', () => finishInterview(true));



function unlockQuestionSpeech() {
  try {
    speechContext ??= new AudioContext();
    return speechContext.resume().catch(() => {});
  } catch { return Promise.resolve(); }
}

function loadQuestionSpeech(index) {
  const text = questionItems[index]?.textContent.trim();
  if (speechRequest?.index === index && speechRequest.text === text && !speechRequest.failed) return speechRequest;
  speechRequest?.controller.abort();
  const url = new URL(finishForm.dataset.questionSpeech, document.baseURI);
  url.searchParams.set('interview', finishForm.elements.interview.value);
  url.searchParams.set('question', questionItems[index].dataset.question);
  const request = { index, text, controller: new AbortController() };
  request.bytes = fetch(url, { signal: request.controller.signal }).then(response => {
    if (!response.ok || !response.headers.get('content-type')?.startsWith('audio/'))
      throw new Error('Question audio unavailable (HTTP ' + response.status + ')');
    return response.arrayBuffer();
  }).catch(() => {
    request.failed = true;
    return null;
  });
  speechRequest = request;
  return request;
}

function decodeQuestionSpeech(request) {
  if (!speechContext) return request.bytes;
  request.audio ??= request.bytes.then(bytes => bytes ? speechContext.decodeAudioData(bytes) : null).catch(() => {
    request.failed = true;
    return null;
  });
  return request.audio;
}

async function waitForQuestionSpeech(index) {
  const done = stage.hidden ? window.speakUpLoading?.begin() : null;
  try {
    return await decodeQuestionSpeech(loadQuestionSpeech(index));
  } finally {
    done?.();
  }
}

function stopQuestionSpeech(discard = true) {
  playbackVersion++;
  if (speechSource) {
    speechSource.stop();
    speechSource.disconnect();
    speechSource = null;
  }
  setInterviewerState('ready');
  if (discard) {
    speechRequest?.controller.abort();
    speechRequest = null;
  }
}

function setInterviewerState(state) {
  interviewerFace.stopSpeech();
  interviewer.dataset.state = state;
  interviewerStatus.textContent = { ready: 'Ready', loading: 'Preparing question audio…', speaking: 'Speaking' }[state];
}

async function speakQuestion() {
  stopQuestionSpeech(false);
  const version = playbackVersion;
  await unlockQuestionSpeech();
  if (version !== playbackVersion) return;
  if (!speechContext || speechContext.state !== 'running') {
    showToast('Select Hear it again to play the question.', 'bad');
    return;
  }
  setInterviewerState('loading');
  const audio = await decodeQuestionSpeech(loadQuestionSpeech(current));
  if (version !== playbackVersion) return;
  if (!audio) {
    setInterviewerState('ready');
    showToast('Question audio is unavailable. Try Hear it again.', 'bad');
    return;
  }
  const source = speechContext.createBufferSource();
  source.buffer = audio;
  source.connect(speechContext.destination);
  speechSource = source;
  source.onended = () => {
    if (speechSource !== source) return;
    source.disconnect();
    speechSource = null;
    setInterviewerState('ready');
  };
  const start = speechContext.currentTime;
  source.start(start);
  setInterviewerState('speaking');
  interviewerFace.speak(audio, speechContext, start);
}

window.addEventListener('pagehide', () => stopQuestionSpeech());

const resumePosition = Number(finishForm.dataset.position);
if (readQuestions.checked) loadQuestionSpeech(resumePosition);
readQuestions.addEventListener('change', () => {
  if (readQuestions.checked) loadQuestionSpeech(lobby.hidden ? current : resumePosition);
  else stopQuestionSpeech();
});

$('#btn-say').addEventListener('click', function () {
  if (!busy && !recording && !submitting) {
    void unlockQuestionSpeech().then(speakQuestion);
  }
});
