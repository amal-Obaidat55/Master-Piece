(function () {
  const language = document.documentElement.lang;
  const phrases = window.speakUpArabicPhrases;
  const normalize = text => text.trim().replace(/\s+/g, ' ').replace(/[‘’]/g, "'");
  const escapePattern = text => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const templates = Object.entries(phrases ?? {}).filter(([source]) => /\{\d+\}/.test(source)).map(([source, translation]) => {
    const slots = [];
    const pattern = source.split(/(\{\d+\})/).map(part => {
      const slot = part.match(/^\{(\d+)\}$/);
      if (!slot) return escapePattern(part);
      slots.push(Number(slot[1]));
      return '(.+?)';
    }).join('');
    return { pattern: new RegExp('^' + pattern + '$'), slots, translation };
  });

  function format(phrase, values) {
    return phrase.replace(/\{(\d+)\}/g, (slot, index) => values[index] ?? slot);
  }

  function translate(text, ...values) {
    if (typeof text !== 'string') return text;
    const key = normalize(text);
    const direct = phrases && Object.hasOwn(phrases, key) ? phrases[key] : undefined;
    if (values.length) return format(direct ?? text, values);
    if (direct !== undefined) return text.replace(/\S[\s\S]*\S|\S/, () => direct);
    if (!phrases || !/[A-Za-z]/.test(key)) return text;
    for (const { pattern, slots, translation } of templates) {
      const match = key.match(pattern);
      if (!match) continue;
      const captures = [];
      slots.forEach((slot, index) => { captures[slot] = match[index + 1]; });
      return text.replace(/\S[\s\S]*\S|\S/, () => format(translation, captures));
    }
    return text;
  }

  window.speakUpLocale = { language, translate };

  document.addEventListener('DOMContentLoaded', () => {
    const toggle = document.querySelector('.platform-language');
    const topbar = document.querySelector('.topbar__spacer');
    const publicActions = document.querySelector('.siteHearderActions');
    if (toggle && topbar) topbar.after(toggle);
    else if (toggle && publicActions) publicActions.prepend(toggle);
    else {
      // Sign-in and plan pages: sit beside the page's own control instead of floating over it.
      const neighbor = document.querySelector('.auth__top .theme-btn, .plans-back');
      if (toggle && neighbor) neighbor.before(toggle);
    }

    if (!phrases) return;

    const attributes = ['aria-label', 'aria-description', 'aria-valuetext', 'alt', 'title', 'placeholder',
      'data-label', 'data-tooltip', 'data-empty', 'data-page-message', 'data-confirm-message'];
    const excluded = '[translate="no"], script, style, textarea, pre, code, svg, [contenteditable="true"]';

    function localize(node) {
      if (node.nodeType === Node.TEXT_NODE) {
        const parent = node.parentElement;
        if (!parent || parent.closest(excluded)) return;
        const translated = translate(node.data);
        if (translated === node.data) return;
        if (parent.matches('option:not([value])')) parent.setAttribute('value', parent.value);
        node.data = translated;
        return;
      }

      // A textarea's content is what the user typed, but its placeholder and label are interface text.
      if (node.nodeType !== Node.ELEMENT_NODE || node.parentElement?.closest(excluded)
        || (node.matches(excluded) && !node.matches('textarea:not([translate="no"])'))) return;
      for (const attr of attributes) {
        const original = node.getAttribute(attr);
        if (original === null) continue;
        const translated = translate(original);
        if (translated !== original) node.setAttribute(attr, translated);
      }
      if (node.matches('meta[name="description"]')) {
        const description = node.getAttribute('content');
        if (description) node.setAttribute('content', translate(description));
      }
      if (node.matches('textarea')) return;
      const children = node instanceof HTMLTemplateElement ? node.content.childNodes : node.childNodes;
      children.forEach(localize);
    }

    localize(document.head);
    localize(document.body);
    const observer = new MutationObserver(records => {
      for (const record of records) {
        if (record.type === 'childList') record.addedNodes.forEach(localize);
        if (record.type === 'characterData') localize(record.target);
        if (record.type === 'attributes') {
          const original = record.target.getAttribute(record.attributeName);
          if (original === null || record.target.closest(excluded)) continue;
          const translated = translate(original);
          if (translated !== original) record.target.setAttribute(record.attributeName, translated);
        }
      }
    });
    observer.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: attributes });
  });
})();
