(() => {
  const reveals = document.querySelectorAll('.reveal');
  // site.css shows the rows by itself 3 s in, in case this script never runs. Running that late, show them all
  // now rather than hide them again to scroll in.
  const late = performance.now() > 2500;
  if ('IntersectionObserver' in window && !late) {
    const seen = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (entry.isIntersecting) {
            entry.target.classList.add('in');
            seen.unobserve(entry.target);
          }
        }
      },
      { threshold: 0.15, rootMargin: '0px 0px -40px 0px' },
    );
    reveals.forEach((el) => seen.observe(el));
  } else {
    reveals.forEach((el) => el.classList.add('in'));
  }
  document.documentElement.classList.add('ready');

  const stage = document.querySelector('[data-tilt]');
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (stage && !calm && window.matchMedia('(hover: hover) and (min-width: 921px)').matches) {
    const hero = stage.closest('.hero');
    hero.addEventListener('pointermove', (event) => {
      const box = hero.getBoundingClientRect();
      const x = (event.clientX - box.left) / box.width - 0.5;
      const y = (event.clientY - box.top) / box.height - 0.5;
      stage.style.transform = `rotateY(${-9 + x * 14}deg) rotateX(${4 - y * 10}deg) rotate(1.5deg)`;
    });
    hero.addEventListener('pointerleave', () => {
      stage.style.transform = '';
    });
  }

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
        say('Copied!', 1600);
      } catch {
        // No clipboard to write to: select the text, so it can be copied by hand.
        const range = document.createRange();
        range.selectNodeContents(source);
        const selection = window.getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        say('Press Ctrl+C', 4000);
      }
    });
  });
})();
