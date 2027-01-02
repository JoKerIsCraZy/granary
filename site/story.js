// The evening with Granary: one window stays in view and moves with the scrolling, from step to step. It changes its place
// (beside the words, wide, or filling the view) and what it shows. Nothing moves by itself, and with reduced motion the
// page keeps its plain form, where the steps show their own pictures.
(() => {
  'use strict';

  const story = document.querySelector('.story');
  if (!story) { return; }

  const root = document.documentElement;
  const stage = story.querySelector('.stage');
  const box = stage.querySelector('.window');
  const glow = stage.querySelector('.glow');
  const calm = matchMedia('(prefers-reduced-motion: reduce)');
  const narrow = matchMedia('(max-width: 60rem)');

  const frame = document.createElement('div');
  frame.className = 'frame';
  box.append(frame);

  const pictures = new Map();
  const steps = [...story.querySelectorAll('[data-shot]')].map(element => {
    const { shot, view, place, opens } = element.dataset;
    if (!pictures.has(shot)) {
      const picture = document.createElement('img');
      picture.alt = '';
      picture.decoding = 'async';
      const cover = document.createElement('div'); // what of the picture is uncovered, apart from how it is moved
      cover.append(picture);
      frame.append(cover);
      pictures.set(shot, { cover, picture });
    }
    const [x, y, zoom] = view.split(' ').map(Number);
    return { element, words: element.querySelector('.words'), shot, place, opens: opens?.split(' ').map(Number), view: { x, y, zoom } };
  });

  const clamp = (value, low, high) => Math.min(high, Math.max(low, value));
  const mix = (a, b, part) => a + (b - a) * part;
  const ease = part => part * part * (3 - 2 * part);

  // Where the window stands, as a move and a scale from its own place beside the words.
  function placed(place, home, view) {
    if (place === 'side' || narrow.matches) { return { x: 0, y: 0, scale: 1 }; }
    const share = place === 'full' ? 1 : .9;
    const scale = Math.min(view.width * share / home.width, view.height * share / home.height);
    return { x: (view.width - home.width * scale) / 2 - home.left, y: (view.height - home.height * scale) / 2 - home.top, scale };
  }

  // The part of a picture a view shows, never past its edges.
  const shown = ({ x, y, zoom }) => ({ x: clamp(.5 - x * zoom, 1 - zoom, 0), y: clamp(.5 - y * zoom, 1 - zoom, 0), zoom });

  // How much of the next picture is uncovered: it comes up from below with the scrolling, or opens in a circle from a point
  // of the picture before, as the film does from the Play button. Both have a clear edge wherever the scrolling stops.
  function uncovered(step, before, part) {
    if (!step.opens) { return `inset(${(1 - part) * 100}% 0 0 0)`; }
    const view = shown(before.view);
    const [x, y] = step.opens.map((at, i) => (i ? view.y : view.x) + at * view.zoom);
    return `circle(${part * 130}% at ${x * 100}% ${y * 100}%)`;
  }

  // The step being read, and how far the way to the next one has come. Each step holds still around its middle.
  function position() {
    const line = narrow.matches ? innerHeight * .62 : stage.clientHeight / 2;
    const middles = steps.map(({ element }) => { const r = element.getBoundingClientRect(); return r.top + r.height / 2; });
    const next = middles.findIndex(middle => middle > line);
    const from = next < 0 ? steps.length - 1 : Math.max(0, next - 1);
    const to = Math.min(steps.length - 1, from + 1);
    const way = from === to || next === 0 ? 0 : (line - middles[from]) / (middles[to] - middles[from]);
    return { from, to, part: ease(clamp((way - .28) / .44, 0, 1)), line, middles };
  }

  function draw() {
    const { from, to, part, line, middles } = position();
    const [a, b] = [steps[from], steps[to]];

    const home = { left: box.offsetLeft, top: box.offsetTop - (narrow.matches ? 0 : box.offsetHeight / 2), width: box.offsetWidth, height: box.offsetHeight };
    const view = { width: stage.clientWidth, height: stage.clientHeight };
    const [pa, pb] = [placed(a.place, home, view), placed(b.place, home, view)];
    const scale = mix(pa.scale, pb.scale, part);
    frame.style.transform = `translate(${mix(pa.x, pb.x, part)}px, ${mix(pa.y, pb.y, part)}px) scale(${scale})`;
    const full = mix(Number(a.place === 'full'), Number(b.place === 'full'), part);
    frame.style.borderRadius = narrow.matches ? '0' : `${10 * (1 - full) / scale}px`;

    pictures.forEach(({ cover, picture }, shot) => {
      const near = steps.some((step, i) => step.shot === shot && i >= from - 1 && i <= to + 1);
      if (near && !picture.src) { picture.src = `images/${shot}.jpg`; }
      const [inA, inB] = [a.shot === shot, b.shot === shot];
      const comes = inB && !inA;
      picture.style.visibility = inA || (inB && part > 0) ? 'visible' : 'hidden';
      cover.style.zIndex = comes ? 1 : 0;
      cover.style.clipPath = comes ? uncovered(b, a, part) : 'none';
      if (!inA && !inB) { return; }
      const [va, vb] = [shown(inA ? a.view : b.view), shown(inB ? b.view : a.view)];
      picture.style.transform = `translate(${mix(va.x, vb.x, part) * 100}%, ${mix(va.y, vb.y, part) * 100}%) scale(${mix(va.zoom, vb.zoom, part)})`;
    });

    glow.style.opacity = .5 * mix(Number(a.shot === 'player'), Number(b.shot === 'player'), part);
    steps.forEach(({ words }, i) => {
      if (words) { words.style.opacity = narrow.matches ? '' : 1 - ease(clamp((Math.abs(middles[i] - line) / view.height - .2) / .22, 0, 1)); }
    });
  }

  let waiting = false;
  const redraw = () => {
    if (waiting || calm.matches) { return; }
    waiting = true;
    requestAnimationFrame(() => { waiting = false; draw(); });
  };
  const begin = () => {
    root.classList.toggle('told', !calm.matches);
    if (calm.matches) { steps.forEach(({ words }) => { if (words) { words.style.opacity = ''; } }); } else { draw(); }
  };

  addEventListener('scroll', redraw, { passive: true });
  addEventListener('resize', redraw);
  calm.addEventListener('change', begin);
  begin();
})();
