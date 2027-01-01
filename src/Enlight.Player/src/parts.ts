// Timelines, processes and glossaries: named parts, each drawn as its kind reads best.
import type { Activity, Course, CourseAsset } from './course.js';
import type { Session } from './session.js';
import { say } from './words.js';

type Host = { domId(id: string): string; prose(text: string): HTMLElement[]; url(asset: CourseAsset): string };

function make<K extends keyof HTMLElementTagNameMap>(tag: K, attributes: Record<string, string> = {},
    ...children: (Node | string)[]): HTMLElementTagNameMap[K] {
    const made = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) made.setAttribute(name, value);
    made.append(...children);
    return made;
}

export function drawParts(activity: Activity, box: HTMLElement, session: Session, host: Host): () => void {
    const { module, id } = activity;
    if (module.kind === 'timeline') {
        box.append(make('ol', { class: 'enl-timeline' }, ...module.sections.map(section => {
            const [first, ...rest] = section.title.split('|');
            const dated = rest.length > 0;
            return make('li', {},
                ...dated ? [make('p', { class: 'enl-when', dir: 'auto' }, first!.trim())] : [],
                make('p', { dir: 'auto' }, make('strong', {}, (dated ? rest.join('|') : section.title).trim())),
                ...host.prose(section.body));
        })));
        return () => { };
    }
    if (module.kind === 'glossary') {
        box.append(make('dl', { class: 'enl-glossary' }, ...module.sections.flatMap(section =>
            [make('dt', { dir: 'auto' }, section.title), make('dd', {}, ...host.prose(section.body))])));
        return () => { };
    }
    if (module.kind === 'scenario') return scenario(activity, box, session, host);
    if (module.kind !== 'process' && module.kind !== 'carousel') return () => { };
    const carousel = module.kind === 'carousel';
    const count = module.sections.length;
    const position = make('p', { class: 'enl-hint', role: 'status' });
    const panels = module.kind === 'carousel'
        ? module.sections.map(item => make('figure', { class: 'enl-step enl-slide' },
            ...item.picture ? [make('img', { src: host.url(item.picture), alt: item.alt })] : [],
            make('figcaption', { dir: 'auto' }, make('strong', {}, item.title)), ...host.prose(item.body)))
        : module.sections.map(section => make('div', { class: 'enl-step' },
            make('p', { dir: 'auto' }, make('strong', {}, section.title)), ...host.prose(section.body)));
    let at = 0;
    const move = (label: string, by: number) => {
        const button = make('button', { type: 'button', class: by < 0 ? 'enl-back' : 'enl-forward' }, label);
        button.addEventListener('click', () => {
            const next = at + by;
            if (next >= 0 && next < count) session.tab(id, next);
        });
        return button;
    };
    const back = move(say(carousel ? 'Previous' : 'Back'), -1), forward = move(say(carousel ? 'Next' : 'Next step'), 1);
    box.append(position, ...panels, make('div', { class: 'enl-pager' }, back, forward));
    if (carousel) box.addEventListener('keydown', event => {
        const turned = getComputedStyle(box).direction === 'rtl' ? -1 : 1;
        const by = event.key === 'ArrowLeft' ? -turned : event.key === 'ArrowRight' ? turned : 0;
        if (!by) return;
        event.preventDefault();
        (by < 0 ? back : forward).click();
    });
    return () => {
        const open = session.data(id).open;
        at = Array.isArray(open) ? open[0] ?? 0 : 0;
        panels.forEach((panel, i) => { panel.hidden = i !== at; });
        position.textContent = say(carousel ? 'Item {0} of {1}' : 'Step {0} of {1}', at + 1, count);
        back.setAttribute('aria-disabled', String(at === 0));
        forward.setAttribute('aria-disabled', String(at === count - 1));
    };
}

function scenario(activity: Activity, box: HTMLElement, session: Session, host: Host): () => void {
    const { module, id } = activity;
    if (module.kind !== 'scenario') return () => { };
    const panel = make('div', { class: 'enl-scenario', tabindex: '-1', 'aria-live': 'polite' });
    box.append(...host.prose(module.intro), panel);
    let shown = -1;
    return () => {
        const at = Math.min(session.step(id), module.steps.length - 1);
        if (at === shown) return;
        const moved = shown >= 0;
        shown = at;
        const step = module.steps[at]!;
        const go = (label: string, to: number) => {
            const button = make('button', { type: 'button', class: 'enl-choice', dir: 'auto' }, label);
            button.addEventListener('click', () => { session.choose(id, to); panel.focus(); });
            return button;
        };
        panel.replaceChildren(...host.prose(step.text),
            ...step.choices.length ? [make('div', { class: 'enl-choices' }, ...step.choices.map(c => go(c.label, c.to)))]
                : [make('p', {}, make('strong', {}, say('The end.'))), go(say('Start the scenario again'), 0)]);
        if (moved) panel.focus();
    };
}

/** Marks the first use of each glossary term in a lesson's text, with its definition a click away. */
export function markTerms(content: HTMLElement, course: Course, domId: (id: string) => string) {
    const terms = new Map<string, { term: string; body: string }>();
    for (const activity of course.activities)
        if (activity.module.kind === 'glossary')
            for (const { title, body } of activity.module.sections)
                if (title.trim() && !terms.has(title.trim().toLowerCase())) terms.set(title.trim().toLowerCase(), { term: title.trim(), body });
    if (!terms.size) return;
    // Longer terms first, so that "loading bay" is not taken as "bay".
    const wanted = [...terms.keys()].sort((a, b) => b.length - a.length);
    const escaped = wanted.map(t => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
    const pattern = new RegExp(`(?<![\\p{L}\\p{N}])(${escaped.join('|')})(?![\\p{L}\\p{N}])`, 'iu');

    const dialog = make('dialog', { class: 'enl-definition', id: domId('definition'), 'aria-labelledby': domId('definition-term') });
    const heading = make('h3', { id: domId('definition-term'), dir: 'auto' });
    const body = make('p', { dir: 'auto' });
    const close = make('button', { type: 'button' }, say('Close'));
    close.addEventListener('click', () => dialog.close());
    dialog.append(heading, body, close);

    const places = content.querySelectorAll('.enl-text, .enl-formatted, .enl-accordion, .enl-tabs, .enl-process, .enl-carousel, .enl-timeline');
    const used = new Set<string>();
    for (const place of places) {
        const walker = document.createTreeWalker(place, NodeFilter.SHOW_TEXT, {
            acceptNode: node => node.parentElement?.closest('h1,h2,h3,h4,h5,h6,button,a,code,pre,label')
                ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT,
        });
        const texts: Text[] = [];
        while (walker.nextNode()) texts.push(walker.currentNode as Text);
        for (let text of texts) {
            for (let match = pattern.exec(text.data); match; match = pattern.exec(text.data)) {
                const key = match[1]!.toLowerCase();
                const found = text.splitText(match.index);
                const rest = found.splitText(match[1]!.length);
                if (!used.has(key)) {
                    used.add(key);
                    const { term, body: meaning } = terms.get(key)!;
                    const button = make('button', { type: 'button', class: 'enl-term', 'aria-haspopup': 'dialog' }, found.data);
                    button.addEventListener('click', () => {
                        heading.textContent = term;
                        body.textContent = meaning;
                        dialog.showModal();
                    });
                    found.replaceWith(button);
                }
                text = rest;
            }
        }
    }
    if (used.size) content.append(dialog);
}
