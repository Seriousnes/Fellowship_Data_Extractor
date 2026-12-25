// Fellowship Codex tooltips for other sites. Each link to a codex entity page has the entity's tooltip on
// hover and on keyboard focus:
//
//     <script src="https://cdn.codex.fellowshipanalyzer.com/js/tooltips.js" async></script>
//
// Links added to the page later have tooltips too. A tap opens the tooltip over the whole screen, with a button to
// the link's address. With data-mobile="false" on the script element, a tap follows the link. A data-codex attribute
// on the script element names another codex origin, such as a local one.
(() => {
    if (window.fellowshipCodexTooltips) return;

    window.fellowshipCodexTooltips = true;

    const script = document.currentScript;
    const mobile = script?.dataset.mobile !== 'false';
    const origin = new URL(script?.dataset.codex ?? 'https://codex.fellowshipanalyzer.com').origin;

    const PAGE = /^\/([a-z-]+)\/(\d+)(?:\/([a-z0-9-]+))?\/?$/;
    const NO_TOOLTIP = new Set(['hero', 'patch-notes']);

    // A pointer crossing a link on its way elsewhere requests nothing.
    const DELAY = 60;
    const EDGE = 8;
    const GAP = 14;

    const TAG = 'fellowship-codex-tooltip';

    // An important declaration here wins over an important one in the host page's own styles. The
    // tooltip moves by its inner element, because these declarations win over the host element's style attribute too.
    const STYLE = `
:host { all: initial !important; display: block !important; position: fixed !important; left: 0 !important;
  top: 0 !important; z-index: 2147483000 !important; pointer-events: none !important }
:host([data-modal]) { pointer-events: auto !important }
:host([hidden]) { display: none !important }
.at { width: max-content; max-width: calc(100vw - 16px); filter: drop-shadow(0 6px 14px #00000073) }
`;

    const responses = new Map();

    let layer = null;
    let content = null;
    let current = null;
    let pointer = null;
    let waiting = 0;
    let following = 0;

    // True from the tap until the tooltip closes, so a tooltip still being requested is modal too.
    let modal = false;
    let taps = 0;
    let overflow = null;

    function address(link) {
        let url;

        try {
            url = new URL(link.href);
        } catch {
            return null;
        }

        const [, slug, id, named] = (url.origin === origin && PAGE.exec(url.pathname)) || [];
        if (!slug || NO_TOOLTIP.has(slug)) return null;

        return `${origin}/embed/${slug}/${id}/${named ? `${named}/` : ''}tooltip${url.search}`;
    }

    // A failed or overloaded response is requested again at the next hover, and a refused address is not.
    function fetched(url) {
        if (!responses.has(url)) {
            responses.set(url, fetch(url, { credentials: 'omit', referrerPolicy: 'no-referrer' })
                .then(response => {
                    if (response.ok) return response.text();
                    if (response.status >= 500 || response.status === 429) responses.delete(url);
                    return null;
                })
                .catch(() => {
                    responses.delete(url);
                    return null;
                }));
        }

        return responses.get(url);
    }

    function box() {
        if (!layer) {
            layer = document.createElement(TAG);
            layer.attachShadow({ mode: 'open' });
        }

        if (!layer.isConnected) document.body.append(layer);

        return layer;
    }

    function place() {
        const at = current.getBoundingClientRect();
        const { offsetWidth: width, offsetHeight: height } = content;
        const right = document.documentElement.clientWidth - EDGE;
        const bottom = window.innerHeight - EDGE;

        let x = (pointer?.x ?? at.right) + GAP;
        if (x + width > right) x = (pointer?.x ?? at.left) - width - GAP;
        if (x < EDGE) x = Math.max(EDGE, right - width);

        let y = pointer ? pointer.y + GAP : at.top;
        if (y + height > bottom) y = pointer ? pointer.y - height - GAP : bottom - height;
        if (y < EDGE) y = EDGE;

        content.style.transform = `translate(${Math.round(x)}px, ${Math.round(y)}px)`;
    }

    function fill(html, name) {
        const root = box().shadowRoot;
        const style = document.createElement('style');
        style.textContent = STYLE;

        content = document.createElement('div');
        content.className = name;
        content.innerHTML = html;

        layer.toggleAttribute('data-modal', modal);
        layer.hidden = false;
        root.replaceChildren(style, content);
    }

    async function draw(link, url) {
        const html = await fetched(url);

        if (html === null || modal || current !== link || !link.isConnected) return;

        fill(html, 'at');
        place();
    }

    // The tap's own navigation is prevented before the request, so a link with no tooltip is followed here.
    async function present(link, url) {
        hide();

        modal = true;

        const tap = ++taps;
        const html = await fetched(`${url}${url.includes('?') ? '&' : '?'}mobile=true`);

        if (!modal || tap !== taps) return;

        if (html === null) {
            hide();
            window.location.assign(link.href);
            return;
        }

        fill(html, 'over');

        const open = content.querySelector('.open');
        if (open) open.href = link.href;

        const { style } = document.documentElement;
        overflow = [style.getPropertyValue('overflow'), style.getPropertyPriority('overflow')];
        style.setProperty('overflow', 'hidden', 'important');

        content.querySelector('.shut')?.focus();
    }

    function show(link, at) {
        if (link === current) return;

        hide();

        const url = address(link);
        if (!url) return;

        current = link;
        pointer = at;
        waiting = window.setTimeout(() => draw(link, url), DELAY);
    }

    function hide() {
        window.clearTimeout(waiting);
        current = null;
        pointer = null;
        modal = false;

        if (overflow) {
            document.documentElement.style.setProperty('overflow', ...overflow);
            overflow = null;
        }

        if (layer) {
            layer.hidden = true;
            layer.shadowRoot.replaceChildren();
        }
    }

    function leave() {
        if (!modal && !pointer) hide();
    }

    // Some browsers give a click event no pointerType. Their clicks are taps where the device has no hover.
    const tapped = event =>
        event.pointerType ? event.pointerType !== 'mouse' : !window.matchMedia('(hover: hover)').matches;

    // The composed path reaches a link inside another component's open shadow root.
    const linkOf = event => event.composedPath().find(node => node instanceof HTMLAnchorElement && node.href);

    document.addEventListener('pointerover', event => {
        if (event.pointerType !== 'mouse' || modal) return;

        const link = linkOf(event);
        if (link) show(link, { x: event.clientX, y: event.clientY });
        else if (current && pointer) hide();
    });

    document.addEventListener('pointermove', event => {
        if (event.pointerType !== 'mouse' || !current || !pointer) return;

        pointer = { x: event.clientX, y: event.clientY };

        if (following || !layer || layer.hidden) return;

        following = window.requestAnimationFrame(() => {
            following = 0;
            if (current && !layer.hidden) place();
        });
    }, { passive: true });

    document.documentElement.addEventListener('pointerleave', () => {
        if (!modal) hide();
    });

    document.addEventListener('focusin', event => {
        if (modal) return;

        const link = linkOf(event);
        if (link?.matches(':focus-visible')) show(link, null);
    });

    document.addEventListener('focusout', leave);

    document.addEventListener('keydown', event => {
        if (event.key === 'Escape') hide();
    });

    document.addEventListener('click', event => {
        const path = event.composedPath();

        if (modal && layer && path.includes(layer)) {
            if (path[0].hasAttribute('data-dismiss')) {
                event.preventDefault();
                event.stopPropagation();
                hide();
            } else if (path.some(node => node instanceof Element && node.matches('.open'))) {
                hide();
            }

            return;
        }

        const link = mobile && tapped(event) ? linkOf(event) : null;
        const url = link ? address(link) : null;

        if (!url) {
            hide();
            return;
        }

        event.preventDefault();
        event.stopPropagation();
        present(link, url);
    }, true);

    window.addEventListener('scroll', leave, { capture: true, passive: true });
})();
