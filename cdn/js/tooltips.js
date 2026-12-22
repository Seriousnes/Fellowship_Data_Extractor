// Fellowship Codex tooltips for other sites. Each link to a codex entity page has the entity's tooltip on
// hover and on keyboard focus:
//
//     <script src="https://cdn.codex.fellowshipanalyzer.com/js/tooltips.js" async></script>
//
// Links added to the page later have tooltips too. A tap follows the link. A data-codex attribute on the script
// element names another codex origin, such as a local one.
(() => {
    if (window.fellowshipCodexTooltips) return;

    window.fellowshipCodexTooltips = true;

    const origin = new URL(document.currentScript?.dataset.codex ?? 'https://codex.fellowshipanalyzer.com').origin;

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

    async function draw(link, url) {
        const html = await fetched(url);

        if (html === null || current !== link || !link.isConnected) return;

        const root = box().shadowRoot;
        const style = document.createElement('style');
        style.textContent = STYLE;

        content = document.createElement('div');
        content.className = 'at';
        content.innerHTML = html;

        layer.hidden = false;
        root.replaceChildren(style, content);
        place();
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

        if (layer) {
            layer.hidden = true;
            layer.shadowRoot.replaceChildren();
        }
    }

    // The composed path reaches a link inside another component's open shadow root.
    const linkOf = event => event.composedPath().find(node => node instanceof HTMLAnchorElement && node.href);

    document.addEventListener('pointerover', event => {
        if (event.pointerType !== 'mouse') return;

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

    document.documentElement.addEventListener('pointerleave', hide);

    document.addEventListener('focusin', event => {
        const link = linkOf(event);
        if (link?.matches(':focus-visible')) show(link, null);
    });

    document.addEventListener('focusout', () => {
        if (!pointer) hide();
    });

    document.addEventListener('keydown', event => {
        if (event.key === 'Escape') hide();
    });

    document.addEventListener('click', hide, true);
    window.addEventListener('scroll', () => { if (!pointer) hide(); }, { capture: true, passive: true });
})();
