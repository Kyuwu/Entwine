// The Copy button beside the install address.
(() => {
  document.querySelectorAll('[data-copy]').forEach((button) => {
    const label = button.textContent;
    let timer;
    const say = (text, ms) => {
      button.textContent = text;
      clearTimeout(timer);
      timer = setTimeout(() => (button.textContent = label), ms);
    };
    button.addEventListener('click', async () => {
      const source = document.querySelector(button.dataset.copy);
      if (!source) return;
      try {
        await navigator.clipboard.writeText(source.textContent.trim());
        say('copied', 1600);
      } catch {
        // No clipboard to write to: select the text, so it can be copied by hand.
        const range = document.createRange();
        range.selectNodeContents(source);
        const selection = window.getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        say('press ctrl+c', 4000);
      }
    });
  });
})();
