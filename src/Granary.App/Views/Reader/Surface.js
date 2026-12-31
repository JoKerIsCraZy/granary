// Granary's offline typesetter. Only the host creates markup, from a bounded vocabulary of book elements.
// All navigation, search, notes, preferences and sync live in the WinUI reader.
(() => {
    'use strict';
    const main = document.querySelector('main');
    const bridge = window.chrome.webview;
    const clamp = n => Math.max(0, Math.min(1, n));
    let serial = 0, settings, place = 0, index = 0, find, marks = [];
    let wheelUntil = 0, scrolling = false, timer, touch;
    const send = (type, data = {}) => bridge.postMessage({ type, serial, ...data });
    const paged = () => settings.flow !== 'scrolled';
    const vertical = () => settings.writingMode === 'vertical-rl';
    const yAxis = () => paged() === vertical();
    const gap = () => Math.max(20, 2 * settings.margin);
    const stride = () => (yAxis() ? main.clientHeight : main.clientWidth) + gap();
    const extent = () => Math.max(0, yAxis() ? main.scrollHeight - main.clientHeight : main.scrollWidth - main.clientWidth);
    const distance = () => Math.abs(yAxis() ? main.scrollTop : main.scrollLeft);
    const pages = () => 1 + Math.ceil(Math.max(0, extent() - 1) / stride());
    function scrollToOffset(value) {
        const sign = vertical() ? (yAxis() && settings.rtl ? -1 : yAxis() ? 1 : -1) : (!yAxis() && settings.rtl ? -1 : 1);
        const offset = sign * Math.min(extent(), Math.max(0, value));
        if (yAxis()) main.scrollTop = offset;
        else main.scrollLeft = offset;
    }

    function padLastSpread() {
        // An odd last column needs a blank partner. Otherwise Chromium clamps the final turn to half a spread.
        main.classList.remove('pad');
        if (main.style.columnCount === '2' && main.clientWidth) {
            const columns = Math.round(2 * extent() / stride());
            if (columns % 2) main.classList.add('pad');
        }
    }

    function position(value) {
        place = clamp(value);
        if (paged()) {
            index = Math.min(pages() - 1, Math.floor(place * pages() + 1e-8));
            scrollToOffset(index * stride());
        } else {
            scrollToOffset(place * extent());
        }
    }

    function turn(direction) {
        if (!settings || !main.clientWidth || !main.clientHeight) return;
        if (!paged()) {
            const offset = distance();
            if (direction > 0 ? offset >= extent() - 1 : offset < 1) {
                send('edge', { direction });
            } else {
                scrolling = true;
                const step = (yAxis() ? main.clientHeight : main.clientWidth) * .93;
                scrollToOffset(offset + direction * step);
            }
            return;
        }
        const next = index + direction;
        if (next < 0 || next >= pages()) {
            send('edge', { direction });
            return;
        }
        position(next / pages());
        send('moved', { place });
    }

    function apply(next) {
        settings = next;
        const [bg, fg, link] = next.theme === 'dark' ? ['#111827', '#f8fafc', '#93c5fd'] :
            next.theme === 'sepia' ? ['#f4ecd8', '#2f261b', '#8b5a2b'] : ['#ffffff', '#171717', '#2563eb'];
        const body = document.body;
        body.style.background = bg;
        body.style.padding = next.margin + 'px';
        body.style.color = fg;
        body.style.setProperty('--link', link);
        const spread = paged() && next.spread === 'auto' && !vertical() && innerWidth >= 1060 ? 2 : 1;
        main.classList.toggle('scroll', !paged());
        main.style.direction = next.rtl ? 'rtl' : 'ltr';
        main.style.writingMode = vertical() ? 'vertical-rl' : 'horizontal-tb';
        main.style.fontFamily = next.fontFamily;
        main.style.fontSize = next.fontSize + '%';
        main.style.fontWeight = String(next.fontWeight);
        main.style.lineHeight = String(next.lineHeight);
        main.style.filter = 'brightness(' + next.fontBrightness + '%)';
        main.style.hyphens = next.hyphenation ? 'auto' : 'none';
        main.style.width = vertical() ? '100%' : 'min(100%, ' + next.maxWidth * spread + 'ch)';
        main.style.columnCount = paged() ? String(spread) : 'auto';
        main.style.columnFill = paged() ? 'auto' : 'balance';
        main.style.columnGap = gap() + 'px';
        padLastSpread();
    }

    function decorate(jump) {
        if (!CSS.highlights || !window.Highlight) return;
        CSS.highlights.clear();
        if (!marks.length && !find) return;
        const walker = document.createTreeWalker(main, NodeFilter.SHOW_TEXT);
        const nodes = [];
        let offset = 0, node;
        while ((node = walker.nextNode())) {
            if (node.length) nodes.push({ node, start: offset, end: offset + node.length });
            offset += node.length;
        }
        function boundary(n) {
            let low = 0, high = nodes.length - 1;
            while (low < high) {
                const mid = (low + high) >> 1;
                if (nodes[mid].end <= n) low = mid + 1;
                else high = mid;
            }
            return nodes[low];
        }
        function range(mark) {
            if (!nodes.length || mark.start < 0 || mark.length <= 0 || mark.start + mark.length > offset) return;
            const a = boundary(mark.start), b = boundary(mark.start + mark.length - 1);
            const r = document.createRange();
            r.setStart(a.node, mark.start - a.start);
            r.setEnd(b.node, mark.start + mark.length - b.start);
            return r;
        }
        const highlights = new Highlight();
        for (const mark of marks) {
            const r = range(mark);
            if (r) highlights.add(r);
        }
        CSS.highlights.set('notes', highlights);
        const target = find && range(find);
        if (!target) return;
        CSS.highlights.set('found', new Highlight(target));
        if (jump) {
            const bounds = main.getBoundingClientRect();
            const box = target.getClientRects()[0];
            if (!box) return;
            // Match the inline start used by scrollToOffset, including bottom-to-top vertical pages.
            const delta = yAxis()
                ? vertical() && settings.rtl ? bounds.bottom - box.bottom : box.top - bounds.top
                : settings.rtl || vertical() ? bounds.right - box.right : box.left - bounds.left;
            const loc = distance() + delta;
            if (paged()) {
                position(Math.min(pages() - 1, Math.max(0, Math.floor(loc / stride()))) / pages());
            } else {
                scrollToOffset(loc - 32);
                place = extent() > 0 ? clamp(distance() / extent()) : 0;
            }
        }
    }

    bridge.addEventListener('message', async event => {
        const m = event.data;
        if (m.type === 'chapter') {
            clearTimeout(timer);
            scrolling = false;
            serial = m.serial;
            marks = m.marks;
            find = m.find;
            place = m.place;
            document.title = m.title;
            document.documentElement.lang = m.language;
            main.setAttribute('aria-label', m.title);
            main.innerHTML = m.html;
            apply(m.settings);
            position(place);
            await Promise.allSettled([...main.querySelectorAll('img')].map(image => image.decode()));
            if (serial !== m.serial) return;
            padLastSpread();
            position(place);
            decorate(true);
            send('shown');
            return;
        }
        if (m.serial !== serial || !settings) return;
        switch (m.type) {
            case 'turn': turn(m.direction); break;
            case 'settings':
                scrolling = false;
                clearTimeout(timer);
                apply(m.settings);
                position(place);
                break;
            case 'marks': marks = m.marks; decorate(false); break;
            case 'unselect': getSelection()?.removeAllRanges(); break;
        }
    });

    main.addEventListener('click', e => {
        const link = e.target.closest('a[data-to]');
        if (!link) return;
        e.preventDefault();
        send('chapter', { index: Number(link.dataset.to) });
    });
    document.addEventListener('selectionchange', () => {
        const selection = getSelection();
        if (!selection || selection.isCollapsed || !selection.rangeCount) return send('selection', { start: 0, length: 0 });
        const r = selection.getRangeAt(0);
        if (!main.contains(r.commonAncestorContainer)) return;
        const prefix = document.createRange();
        prefix.selectNodeContents(main);
        prefix.setEnd(r.startContainer, r.startOffset);
        send('selection', { start: prefix.toString().length, length: r.toString().length });
    });

    document.addEventListener('keydown', e => {
        if (!settings || e.ctrlKey || e.altKey || e.metaKey || e.key === 'Tab') return;
        if (e.key === 'Escape') { e.preventDefault(); send('back'); return; }
        const right = settings.rtl || vertical() ? -1 : 1;
        const direction = { ArrowLeft: -right, ArrowRight: right, PageDown: 1, PageUp: -1,
            ' ': e.shiftKey ? -1 : 1, ArrowDown: 1, ArrowUp: -1 }[e.key];
        if (direction) {
            e.preventDefault();
            turn(direction);
        }
    });
    main.addEventListener('wheel', e => {
        if (!settings || e.ctrlKey) return;
        const delta = Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.deltaY;
        if (!paged()) {
            scrolling = true;
            if (vertical() && Math.abs(e.deltaY) > Math.abs(e.deltaX)) {
                e.preventDefault();
                scrollToOffset(distance() + delta);
            }
            return;
        }
        e.preventDefault();
        if (performance.now() >= wheelUntil && Math.abs(delta) > 1) {
            wheelUntil = performance.now() + 260;
            turn(Math.sign(delta));
        }
    }, { passive: false });
    main.addEventListener('pointerdown', e => {
        scrolling = true;
        if (e.pointerType === 'touch') touch = e.clientX;
    });
    main.addEventListener('pointerup', e => {
        if (touch != null && settings && paged() && Math.abs(e.clientX - touch) > 55 && getSelection().isCollapsed) {
            turn(Math.sign(touch - e.clientX) * (settings.rtl || vertical() ? -1 : 1));
        }
        touch = null;
    });
    main.addEventListener('pointercancel', () => { touch = null; });
    main.addEventListener('scroll', () => {
        if (!settings || paged() || !scrolling) return;
        clearTimeout(timer);
        timer = setTimeout(() => {
            place = extent() > 0 ? clamp(distance() / extent()) : 0;
            send('moved', { place });
        }, 75);
    });
    window.addEventListener('resize', () => {
        if (!settings) return;
        scrolling = false;
        clearTimeout(timer);
        apply(settings);
        position(place);
    });
    send('ready');
})();
