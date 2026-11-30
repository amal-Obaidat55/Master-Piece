
const questionItems = $$('#questions li');
const lobby = $('#s-lobby');
const stage = $('#s-room');
const doneBtn = $('#btn-done');
const recBtn = $('#btn-rec');
const finishForm = $('#finish-form');
const durationSeconds = Number(finishForm.dataset.duration) * 60;
const typedAnswers = [];
const audioAnswers = [];
let recorder;
let audioReady;
let busy = false;
let submitting = false;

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
  micStream?.getTracks().forEach(track => track.stop());
  micStream = null;
  updateBeginButton();
  navigator.mediaDevices.getUserMedia({ audio: true }).then(function (stream) {
    micStream = stream;
    $('#mic-status').textContent = 'Listening. Say a few words';
    $('#mic-pill').className = 'pill pill--brand';
    $('#mic-pill').textContent = 'Listening';
    $('#btn-mic span').textContent = 'Test again';
    showMicLevel(stream);
    updateBeginButton();
  }).catch(function () {
    $('#mic-status').textContent = 'Microphone access is blocked';
    $('#mic-pill').className = 'pill pill--bad';
    $('#mic-pill').textContent = 'Blocked';
    $('#mic-help').textContent = 'Allow microphone access in your browser, then test again. Or choose to type your answers.';
  });
});

function showMicLevel(stream) {
  const audio = new AudioContext();
  const analyser = audio.createAnalyser();
  analyser.fftSize = 1024;
  audio.createMediaStreamSource(stream).connect(analyser);
  const data = new Uint8Array(analyser.fftSize);

  (function tick() {
    analyser.getByteTimeDomainData(data);
    let sum = 0;
    data.forEach(function (v) { sum += Math.pow((v - 128) / 128, 2); });
    const level = Math.min(1, Math.sqrt(sum / data.length) * 4);
    $('#mic-level').style.width = (level * 100) + '%';
    if (level > 0.12) {
      $('#mic-status').textContent = 'We can hear you';
      $('#mic-pill').className = 'pill pill--ok';
      $('#mic-pill').textContent = 'Working';
    }
    if (!stage.hidden || !stream.active) { audio.close(); return; }
    requestAnimationFrame(tick);
  })();
}

$('#btn-cam').addEventListener('click', function () {
  if (cameraStream) {                                    
    cameraStream.getTracks().forEach(function (t) { t.stop(); });
    cameraStream = null;
    $('#cam').hidden = true;
    this.setAttribute('aria-pressed', 'false');
    $('span', this).textContent = 'Show camera';
    return;
  }
  const btn = this;
  navigator.mediaDevices.getUserMedia({ video: true }).then(function (stream) {
    cameraStream = stream;
    $('#cam-video').srcObject = stream;
    $('#cam').hidden = false;
    btn.setAttribute('aria-pressed', 'true');
    $('span', btn).textContent = 'Hide camera';
  }).catch(function () { showToast('We couldn’t open your camera. You can continue without it.', 'bad'); });
});

$('#opt-type').addEventListener('change', function () { typeMode = this.checked; updateBeginButton(); });


if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
  $('#opt-type').checked = true;
  $('#opt-type').disabled = true;
  $('#btn-mic').disabled = true;
  $('#btn-cam').disabled = true;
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



$('#btn-begin').addEventListener('click', function () {
  lobby.hidden = true;
  stage.hidden = false;
  $('#ans-voice').hidden = typeMode;
  $('#ans-type').hidden = !typeMode;
  recBtn.hidden = typeMode;
  $('#rm-clock').hidden = false;
  $('#rm-clock-t').textContent = formatTime(totalSeconds);

  clockTimer = setInterval(function () {                 
    totalSeconds--;
    $('#rm-clock-t').textContent = formatTime(totalSeconds);
    $('#rm-clock').classList.toggle('is-low', totalSeconds <= 60);
    if (totalSeconds <= 0) finishInterview();
  }, 1000);

  showQuestion(Number(finishForm.dataset.position));
});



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
  $('#type-input').value = '';
  $('#type-count').textContent = '';

 
  const card = $('#q-card');
  card.classList.remove('is-swapping');
  void card.offsetWidth;                                 
  card.classList.add('is-swapping');

  setRecording(false);
  recBtn.querySelector('#rec-btn-label').textContent = 'Start answering';
  doneBtn.disabled = !typeMode;

  answerSeconds = 0;
  paintTimer();
  clearInterval(questionTimer);
  questionTimer = setInterval(tickQuestion, 1000);
  speak(item.textContent.trim());
}

function paintTimer() {
  const text = formatTime(answerSeconds) + ' / ' + formatTime(timePerQuestion);
  $('#a-time').textContent = text;
  $('#a-time-t').textContent = text;
}

function tickQuestion() {
  if (typeMode || recording) answerSeconds++;           
  paintTimer();
  if (answerSeconds >= timePerQuestion) nextQuestion();  
}

$('#type-input').addEventListener('input', function () {
  const words = this.value.trim().split(/\s+/).filter(Boolean).length;
  $('#type-count').textContent = words ? words + (words === 1 ? ' word' : ' words') : '';
});


let answered = false;                                    

function setRecording(on) {
  recording = on;
  if (on) answered = true;
  $('#rec-state').classList.toggle('is-live', on);
  $('#rec-label').textContent = on ? 'Recording' : (answered ? 'Answer recorded' : 'Ready');
  recBtn.classList.toggle('is-live', on);
  $('#room-wave').classList.toggle('is-live', on);
  if (on) $('#rec-btn-label').textContent = 'Stop';
  else if (answered) $('#rec-btn-label').textContent = 'Record again';
  recBtn.setAttribute('aria-label', $('#rec-btn-label').textContent);
  if (!typeMode) doneBtn.disabled = !answered;
}

recBtn.addEventListener('click', async function () {
  if (busy) return;
  if (recording) { await stopRecording(); return; }
  answerSeconds = 0;
  const index = current;
  try {
    recorder = new MediaRecorder(micStream, { audioBitsPerSecond: 32000 });
    const chunks = [];
    recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
    audioReady = new Promise(resolve => {
      recorder.onstop = () => {
        const blob = new Blob(chunks, { type: recorder.mimeType });
        if (blob.size) audioAnswers[index] = blob;
        resolve();
      };
      recorder.onerror = () => resolve();
    });
    recorder.start();
    setRecording(true);
  } catch {
    showToast('Recording could not start. Check your microphone.', 'bad');
  }
});

async function stopRecording() {
  if (!recording) return;
  if (recorder.state !== 'inactive') recorder.stop();
  await audioReady;
  answered = Boolean(audioAnswers[current]);
  setRecording(false);
}

async function nextQuestion(skip) {
  if (submitting || busy) return;
  busy = true;
  clearInterval(questionTimer);
  await stopRecording();
  if (skip === true) delete audioAnswers[current];
  else if (typeMode) typedAnswers[current] = $('#type-input').value.trim();
  answered = false;
  busy = false;
  if (current >= questionItems.length - 1) finishInterview();
  else showQuestion(current + 1);
}

async function finishInterview(draft = false) {
  if (submitting) return;
  submitting = true;
  clearInterval(clockTimer);
  clearInterval(questionTimer);
  await stopRecording();
  if (typeMode && $('#type-input').value.trim() && typedAnswers[current] === undefined)
    typedAnswers[current] = $('#type-input').value.trim();
  const size = audioAnswers.reduce((sum, blob) => sum + blob.size, 0);
  if (size > 32_000_000 || audioAnswers.some(blob => blob.size > 5_000_000)) {
    showToast('The recording is too large. Your typed answers can still be saved.', 'bad');
    audioAnswers.length = 0;
    submitting = false;
    return;
  }
  [micStream, cameraStream].forEach(function (s) { if (s) s.getTracks().forEach(function (t) { t.stop(); }); });
  if ('speechSynthesis' in window) speechSynthesis.cancel();
  finishForm.elements.seconds.value = durationSeconds - Math.max(0, totalSeconds);
  finishForm.elements.draft.value = draft;
  finishForm.elements.position.value = lobby.hidden ? current : finishForm.dataset.position;
  finishForm.submit();
}

finishForm.addEventListener('formdata', function (event) {
  typedAnswers.forEach((text, index) => event.formData.set('answer' + index, text));
  audioAnswers.forEach((blob, index) => event.formData.set('audio' + index, blob, 'answer-' + index));
});

doneBtn.addEventListener('click', function () {
  if (typeMode && !$('#type-input').value.trim()) {
    showToast('Type your answer first, or skip the question.', 'bad');
    $('#type-input').focus();
    return;
  }
  nextQuestion();
});
$('#skip-confirm').addEventListener('click', () => {
  $('#type-input').value = '';
  nextQuestion(true);
});
$('#save-leave').addEventListener('click', () => finishInterview(true));



function speak(text) {
  if (!('speechSynthesis' in window) || !$('#opt-read').checked) return;
  const language = finishForm.dataset.language || 'en';
  const voice = speechSynthesis.getVoices().find(item => item.localService && item.lang.toLowerCase().startsWith(language.toLowerCase()));
  if (!voice) return;
  speechSynthesis.cancel();
  const utterance = new SpeechSynthesisUtterance(text);
  utterance.voice = voice;
  utterance.lang = voice.lang;
  speechSynthesis.speak(utterance);
}
$('#btn-say').addEventListener('click', function () {
  const wasOn = $('#opt-read').checked;
  $('#opt-read').checked = true;
  speak($('#q-text').textContent);
  $('#opt-read').checked = wasOn;
});
