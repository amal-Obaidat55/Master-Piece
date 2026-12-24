(() => {
  const input = document.getElementById('code');
  const group = input?.closest('.account-otp');
  const boxes = group?.querySelector('.account-otp-boxes');
  if (!input || !group || !boxes || boxes.children.length !== 6) return;
  const digits = Array.from(boxes.children);
  const normalize = value => value.replace(/[\u0660-\u0669\u06f0-\u06f9]/g, ch => String(ch.charCodeAt(0) & 15)).replace(/[^0-9]/g, '').slice(0, 6);
  function sync() {
    const value = normalize(input.value);
    if (input.value !== value) input.value = value;
    const index = Math.min(input.selectionStart ?? value.length, 5);
    digits.forEach((box, i) => {
      box.textContent = value[i] || '';
      box.classList.toggle('is-filled', Boolean(value[i]));
      box.classList.toggle('is-current', i === index);
    });
  }
  ['input','focus','click','keyup','select','change'].forEach(type => input.addEventListener(type, sync));
  input.addEventListener('paste', event => {
    const text = event.clipboardData?.getData('text');
    if (!text) return;
    event.preventDefault();
    const pasted = normalize(text);
    if (pasted.length === 6) input.value = pasted;
    else {
      const start = input.selectionStart ?? input.value.length;
      const end = input.selectionEnd ?? start;
      input.value = normalize(input.value.slice(0, start) + pasted + input.value.slice(end));
      const caret = Math.min(start + pasted.length, input.value.length);
      input.setSelectionRange(caret, caret);
    }
    sync();
  });
  boxes.hidden = false;
  group.classList.add('has-boxes');
  sync();
})();
