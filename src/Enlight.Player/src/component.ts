// Runs inside the sandboxed frame of one third-party activity. It has an opaque origin, so it reaches neither
// the player nor the host, and speaks to the player only through the messages below. Not an ES module: a
// frame without an origin could not load one.
(() => {
    type Activity = {
        root: HTMLElement; data: unknown; state: unknown;
        complete(): void; save(state: unknown): void;
    };
    let mount: ((activity: Activity) => void) | null = null;
    let init: { data: unknown; state: unknown } | null = null;

    const post = (message: object) => parent.postMessage(message, '*');
    const start = () => {
        if (!mount || !init) return;
        const root = document.getElementById('root')!;
        mount({
            root, ...init,
            complete: () => post({ type: 'complete' }),
            save: state => post({ type: 'save', state }),
        });
        init = null;
        const size = () => post({ type: 'size', height: Math.ceil(document.body.scrollHeight) });
        new ResizeObserver(size).observe(document.body);
        size();
    };
    (window as unknown as { enlightComponent: (code: typeof mount) => void }).enlightComponent = code => {
        mount = code;
        start();
    };
    addEventListener('message', event => {
        if (event.source !== parent || event.data?.type !== 'init') return;
        init = { data: event.data.data, state: event.data.state };
        start();
    });

    const module = new URLSearchParams(location.search).get('module') ?? '';
    // A module ID and nothing else, so the address cannot name another file.
    if (!/^[a-z][a-z0-9-]*(\.[a-z][a-z0-9-]*){2,}$/.test(module)) return;
    const script = document.createElement('script');
    script.src = `modules/${module}.js`;
    script.addEventListener('load', () => post({ type: 'loaded' }));
    document.head.append(script);
})();
