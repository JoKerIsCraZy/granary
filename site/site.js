// The page's seek bar: a part for each chapter, a preview under the pointer, and Play, which scrolls through the page.
(() => {
  'use strict';

  const pixelsPerSecond = 220;
  const secondsPerStep = 6; // with reduced motion, Play goes from chapter to chapter instead of scrolling

  const root = document.documentElement;
  const bar = document.querySelector('.bar');
  const track = bar.querySelector('.track');
  const play = bar.querySelector('.play');
  const nowName = bar.querySelector('.now-name');
  const nowTime = bar.querySelector('.now-time');
  const peek = bar.querySelector('.peek');
  const peekPicture = peek.querySelector('img');
  const peekName = peek.querySelector('span');
  const calm = matchMedia('(prefers-reduced-motion: reduce)');

  root.classList.add('js');

  const chapters = [...document.querySelectorAll('[data-chapter]')].map(section => {
    const link = document.createElement('a');
    link.href = '#' + section.id;
    link.setAttribute('aria-label', section.dataset.chapter);
    const line = document.createElement('i');
    link.append(line);
    track.append(link);
    return { section, link, line, name: section.dataset.chapter, start: 0, end: 0 };
  });

  const end = () => Math.max(1, root.scrollHeight - innerHeight);
  const clock = pixels => {
    const seconds = Math.round(pixels / pixelsPerSecond);
    return Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
  };

  // Where each chapter starts on the page's own timeline, and how wide its part of the bar is.
  function measure() {
    const last = end();
    chapters.forEach(c => { c.start = Math.min(last, c.section.getBoundingClientRect().top + scrollY - parseFloat(getComputedStyle(c.section).scrollMarginTop)); });
    chapters[0].start = 0;
    chapters.forEach((c, i) => {
      c.end = i + 1 < chapters.length ? chapters[i + 1].start : last;
      c.link.style.flexGrow = Math.max(.02, (c.end - c.start) / last);
    });
    show();
  }

  function show() {
    const last = end();
    const at = Math.min(last, Math.max(0, scrollY));
    let current = chapters[0];
    chapters.forEach(c => {
      const length = c.end - c.start;
      const played = length > 0 ? Math.min(1, Math.max(0, (at - c.start) / length)) : Number(at >= last);
      c.line.style.setProperty('--played', played);
      if (at >= c.start - 2 && (length > 0 || at >= last - 1)) { current = c; }
    });
    chapters.forEach(c => c === current ? c.link.setAttribute('aria-current', 'true') : c.link.removeAttribute('aria-current'));
    nowName.textContent = current.name;
    nowTime.textContent = clock(at) + ' of ' + clock(last);
  }

  let waiting = false;
  addEventListener('scroll', () => {
    if (waiting) { return; }
    waiting = true;
    requestAnimationFrame(() => { waiting = false; show(); });
  }, { passive: true });
  new ResizeObserver(measure).observe(document.body);
  addEventListener('resize', measure); // a window that only gets taller leaves the body as it was

  // Play
  let playing = false;
  let frame = 0;
  let step = 0;

  function stop() {
    if (!playing) { return; }
    playing = false;
    cancelAnimationFrame(frame);
    clearInterval(step);
    root.classList.remove('playing');
    play.setAttribute('aria-pressed', 'false');
  }

  function start() {
    playing = true;
    root.classList.add('playing');
    play.setAttribute('aria-pressed', 'true');
    if (scrollY >= end() - 2) { scrollTo(0, 0); }
    if (calm.matches) {
      step = setInterval(() => {
        const next = chapters.find(c => c.start > scrollY + 2);
        if (next) { scrollTo(0, next.start); } else { stop(); }
      }, secondsPerStep * 1000);
      return;
    }
    let place = scrollY;
    let before = performance.now();
    let set = place;
    const go = time => {
      if (Math.abs(scrollY - set) > 3) { stop(); return; } // someone drags the scroll bar
      place += Math.min(100, time - before) / 1000 * pixelsPerSecond;
      before = time;
      scrollTo(0, place);
      set = scrollY;
      if (place >= end()) { stop(); } else { frame = requestAnimationFrame(go); }
    };
    frame = requestAnimationFrame(go);
  }

  play.addEventListener('click', () => playing ? stop() : start());
  // Whoever takes over the page has it. The button itself is left to its click, or Pause would start it again.
  const taken = event => { if (!play.contains(event.target)) { stop(); } };
  ['wheel', 'touchstart', 'pointerdown', 'click'].forEach(kind => addEventListener(kind, taken, { passive: true }));
  addEventListener('keydown', event => { if (!(play.contains(event.target) && ['Enter', ' ', 'Tab'].includes(event.key))) { stop(); } });

  // The preview over a chapter
  function preview(chapter) {
    const { thumb } = chapter.section.dataset;
    peek.classList.toggle('plain', !thumb);
    if (thumb) { peekPicture.src = thumb; }
    peekName.textContent = chapter.name;
    const box = chapter.link.getBoundingClientRect();
    const left = box.left + box.width / 2 - peek.offsetWidth / 2;
    peek.style.left = Math.max(12, Math.min(innerWidth - peek.offsetWidth - 12, left)) + 'px';
    peek.classList.add('shown');
  }
  const hide = () => peek.classList.remove('shown');
  chapters.forEach(c => {
    c.link.addEventListener('pointerenter', event => { if (event.pointerType !== 'touch') { preview(c); } });
    c.link.addEventListener('focus', () => { if (c.link.matches(':focus-visible')) { preview(c); } });
    c.link.addEventListener('blur', hide);
  });
  track.addEventListener('pointerleave', hide);

  measure();
})();
