const cvForm = $('#cv-form');
const dropzone = $('#dz');
const fileInput = $('#cv-file');
const cvError = $('#cv-error');
const descriptionBox = cvForm.jobDescription;
const analyzing = $('#analyzing');
const analyzeButton = $('#btn-analyze');
let stopReading;

function takeFile(file) {
  if (!file) return;
  const allowed = fileInput.accept.split(',').filter(Boolean);
  const accepted = !fileInput.disabled && allowed.some(extension => file.name.toLowerCase().endsWith(extension)) &&
    file.size > 0 && file.size <= Number(fileInput.dataset.maxSize);
  if (!accepted) {
    fileInput.value = '';
    cvError.textContent = fileInput.disabled ? 'New uploads are disabled.' :
      `Choose an allowed CV file up to ${Number(fileInput.dataset.maxSize) / 1000000} MB.`;
    cvError.hidden = false;
    return;
  }
  const files = new DataTransfer();
  files.items.add(file);
  fileInput.files = files.files;
  dropzone.classList.add('has-file');
  $('[data-dz-title]', dropzone).textContent = file.name;
  $('[data-dz-sub]', dropzone).textContent = Math.round(file.size / 1024) + ' KB — click to replace';
  $$('input[name="savedCv"]').forEach(radio => { radio.checked = false; });
  cvError.hidden = true;
}

fileInput.addEventListener('change', () => takeFile(fileInput.files[0]));
['dragenter', 'dragover'].forEach(name => dropzone.addEventListener(name, event => {
  event.preventDefault();
  dropzone.classList.add('is-over');
}));
['dragleave', 'drop'].forEach(name => dropzone.addEventListener(name, event => {
  event.preventDefault();
  dropzone.classList.remove('is-over');
}));
dropzone.addEventListener('drop', event => takeFile(event.dataTransfer.files[0]));

cvForm.addEventListener('change', event => {
  if (event.target.name !== 'savedCv') return;
  fileInput.value = '';
  dropzone.classList.remove('has-file');
  $('[data-dz-title]', dropzone).textContent = 'Drop your CV here';
  $('[data-dz-sub]', dropzone).textContent = 'or click to choose a file';
  cvError.hidden = true;
});

$('#saved-jd').addEventListener('change', function () {
  const option = this.selectedOptions[0];
  if (!option.value) return;
  cvForm.jobTitle.value = option.dataset.title;
  descriptionBox.value = option.dataset.text.slice(0, descriptionBox.maxLength);
  this.value = '';
  updateCount();
});

function updateCount() {
  const length = descriptionBox.value.length;
  $('#jd-count').textContent = length ? length.toLocaleString() + ' / ' + descriptionBox.maxLength.toLocaleString() : '';
}
descriptionBox.addEventListener('input', updateCount);
updateCount();

cvForm.addEventListener('submit', event => {
  if (!validateForm(cvForm)) { event.preventDefault(); return; }
  if (event.submitter?.id === 'btn-save-description') {
    if (!descriptionBox.value.trim()) {
      event.preventDefault();
      descriptionBox.focus();
      showToast('Enter a job description to save it.', 'bad');
    } else fileInput.value = '';
    return;
  }
  if (!fileInput.files.length && !$('input[name="savedCv"]:checked')) {
    event.preventDefault();
    cvError.hidden = false;
    cvError.textContent = 'Upload a CV or choose a saved one.';
    return;
  }
  if (descriptionBox.value.trim()) $('#cv-progress-message').textContent = 'Comparing your CV with the job posting.';
  cvForm.hidden = true;
  analyzing.hidden = false;
  // The desk scene replaces the general loading window here.
  cvForm.setAttribute('data-no-loading', '');
  const saved = $('input[name="savedCv"]:checked')?.closest('label')?.querySelector('.item__title')?.textContent.trim();
  stopReading = window.SpeakUpPaper?.loop($('[data-paper-reading]'), 'reading', fileInput.files[0]?.name ?? saved);
  analyzing.scrollIntoView({ block: 'center' });
  analyzeButton.disabled = true;
});

window.addEventListener('pageshow', () => {
  if (analyzing.hidden) return;
  stopReading?.();
  cvForm.removeAttribute('data-no-loading');
  analyzing.hidden = true;
  analyzeButton.disabled = false;
  cvForm.hidden = false;
});

function openCvInputs(focusSelector = '#jobDescription') {
  $('#results').hidden = true;
  cvForm.hidden = false;
  window.scrollTo({ top: 0, behavior: 'smooth' });
  ($(focusSelector, cvForm) || descriptionBox).focus({ preventScroll: true });
}
$('#btn-reanalyze')?.addEventListener('click', () => openCvInputs());
$$('[data-cv-research-action]').forEach(button => button.addEventListener('click', () => openCvInputs('#companyName')));
$$('[data-cv-company-tab]').forEach(button => button.addEventListener('click', () => {
  const tab = $('#tab-company');
  if (tab) { tab.click(); tab.focus(); }
}));

$('#results-tabs')?.addEventListener('keydown', event => {
  const tabs = $$('[role="tab"]', event.currentTarget);
  const index = tabs.indexOf(event.target);
  if (index < 0) return;

  let next;
  switch (event.key) {
    case 'ArrowLeft': next = (index + tabs.length - 1) % tabs.length; break;
    case 'ArrowRight': next = (index + 1) % tabs.length; break;
    case 'Home': next = 0; break;
    case 'End': next = tabs.length - 1; break;
    default: return;
  }
  event.preventDefault();
  tabs[next].click();
  tabs[next].focus();
});

$('#btn-optimize')?.addEventListener('click', () => {
  $('#opt-start').hidden = true;
  $('#opt-result').hidden = false;
  recheckOptimizedMatch();
});

const optimizedText = $('#opt-text');
const optimizedPaper = $('#opt-paper');
let matchTimer;
let matchRequest;
function queueMatch() {
  clearTimeout(matchTimer);
  matchTimer = setTimeout(recheckOptimizedMatch, 350);
}

// The page is the editor; the hidden field keeps the plain text that is checked and downloaded.
function readPaper() {
  const lines = [];
  for (const line of optimizedPaper.querySelectorAll('[data-line]')) {
    const value = line.textContent.replace(/\s+/g, ' ').trim();
    if (!value) continue;
    if (line.matches('.cvpaper__title')) lines.push('');
    lines.push(line.dataset.kind === 'bullet' ? `• ${value}` : value);
  }
  optimizedText.value = lines.join('\n');
}

optimizedPaper?.addEventListener('input', () => {
  readPaper();
  queueMatch();
});
optimizedPaper?.addEventListener('keydown', event => {
  if (event.key === 'Enter') event.preventDefault();
});

async function redrawPaper() {
  const body = new FormData($('#opt-export'));
  const response = await fetch(optimizedPaper.dataset.previewUrl, {
    method: 'POST', body, headers: { 'X-Requested-With': 'XMLHttpRequest' }
  });
  if (!response.ok) throw new Error('Preview failed');
  optimizedPaper.innerHTML = await response.text();
}

for (const button of document.querySelectorAll('[data-undo]')) {
  button.addEventListener('click', async () => {
    const change = button.closest('[data-change]');
    const bare = value => value.replace(/^\s*(?:[•●▪‣]|[-*]\s)\s*/, '').replace(/\s+/g, ' ').trim();
    const after = bare(change.dataset.after);
    const before = bare(change.dataset.before);
    const lines = optimizedText.value.split(/\r?\n/);
    const index = lines.findIndex(line => bare(line) === after);
    if (index < 0) {
      showToast('That line was already edited on the page.', 'bad');
      return;
    }
    // Undoing the summary also removes its heading.
    if (before) lines[index] = lines[index].replace(after, () => before);
    else lines.splice(index > 0 ? index - 1 : index, index > 0 ? 2 : 1);
    const previous = optimizedText.value;
    optimizedText.value = lines.join('\n');
    button.disabled = true;
    try {
      await redrawPaper();
      change.hidden = true;
      queueMatch();
    } catch {
      optimizedText.value = previous;
      button.disabled = false;
      showToast('Could not update the page. Try again.', 'bad');
    }
  });
}

async function recheckOptimizedMatch() {
  const form = $('#opt-export');
  const panel = $('#opt-match');
  if (!form || !panel || !optimizedText) return;
  matchRequest?.abort();
  matchRequest = new AbortController();
  const status = $('#opt-match-status');
  const result = $('#opt-match-result');
  status.hidden = false;
  status.textContent = 'Rechecking your edited CV…';
  result.hidden = true;
  try {
    const body = new FormData(form);
    const response = await fetch(form.dataset.matchUrl, {
      method: 'POST', body, signal: matchRequest.signal,
      headers: { 'X-Requested-With': 'XMLHttpRequest' }
    });
    if (!response.ok) throw new Error('Match check failed');
    const data = await response.json();
    const original = Number($('#pane-score .ring__label')?.textContent?.replace('%', ''));
    $('#opt-match-score').textContent = data.score == null ? '—' : `${data.score}%`;
    $('#opt-match-evidence').textContent = data.total
      ? `${data.demonstrated} of ${data.total} requirements demonstrated`
      : 'No clear requirements found in the job description';
    $('#opt-match-delta').textContent = Number.isFinite(original) && data.score != null
      ? `Change from the original CV: ${Number(data.score) - original > 0 ? '+' : ''}${(Number(data.score) - original).toFixed(1)} points.`
      : 'This score reflects the edited text against the same job description.';
    const fill = (list, values, empty) => {
      if (!list) return;
      list.replaceChildren();
      if (!values.length) {
        const item = document.createElement('li');
        item.textContent = empty;
        list.append(item);
        return;
      }
      for (const value of values) {
        const item = document.createElement('li');
        item.textContent = typeof value === 'string' ? value : `${value.name} · ${value.coverageLabel}`;
        list.append(item);
      }
    };
    fill($('#opt-match-found'), data.matches, 'No requirements found in the edited text.');
    fill($('#opt-match-gaps'), data.gaps, 'No missing requirements found.');
    status.hidden = true;
    result.hidden = false;
  } catch (error) {
    if (error.name === 'AbortError') return;
    status.textContent = 'Could not recheck the match. Try editing the CV again.';
  }
}

$('#opt-copy')?.addEventListener('click', async () => {
  await navigator.clipboard.writeText($('#opt-text').value);
  showToast('Copied to clipboard.', 'ok');
});

$('#opt-export')?.addEventListener('submit', async event => {
  event.preventDefault();
  const form = event.currentTarget;
  const button = $('#opt-download');
  if (button.disabled) return;
  button.disabled = true;
  const done = window.speakUpLoading?.begin();
  try {
    const response = await fetch(form.action, { method: 'POST', body: new FormData(form) });
    if (!response.ok || !response.headers.get('content-type')?.includes('wordprocessingml.document'))
      throw new Error('Word download failed');
    const disposition = response.headers.get('content-disposition') ?? '';
    const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
    const filename = encoded ? decodeURIComponent(encoded[1].trim()) :
      /filename="?([^";]+)/i.exec(disposition)?.[1] ?? 'resume-optimized.docx';
    const url = URL.createObjectURL(await response.blob());
    const link = document.createElement('a');
    link.href = url;
    link.download = filename;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 30_000);
  } catch {
    showToast('Could not download the Word file. Try again.', 'bad');
  } finally {
    done?.();
    button.disabled = false;
  }
});
