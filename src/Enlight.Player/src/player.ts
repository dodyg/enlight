// Draws a course into an element. A page is built once and then refreshed, so focus and media playback
// survive every change. Author text is only ever set as text.
import type { Components } from './components.js';
import type { LearnerCourse, LearnerEvent, SessionState } from './contract.js';
import { drawMarkdown, type MarkdownNode } from './markdown.js';
import { loadCourse, type Activity, type CourseAsset, type CourseNode, type Cue } from './course.js';
import { Session } from './session.js';
import { drawExercise } from './exercise.js';
import { learnerTools } from './tools.js';
import { drawInteraction } from './interactions.js';
import { drawParts, markTerms } from './parts.js';
import { directionOf, say, speak, spoken } from './words.js';

export type Theme = {
    background?: string; surface?: string; text?: string; muted?: string; accent?: string; accentText?: string;
    font?: string; spacing?: string; logo?: { url: string; alt: string };
    /** False leaves the progress bar and its count out of the header. */
    progress?: boolean;
    /** A picture above the first lesson. */
    cover?: { url: string; alt: string };
    /** Offers a printable completion record, with this note on it. */
    certificate?: string;
    /** Search, bookmarks and notes, kept in this browser. */
    tools?: boolean;
    /** Each graded answer is reported beside the score. */
    reports?: boolean;
    /** The language of the course, which the player speaks too. Taken when the player is made. */
    language?: string;
};

export const themes = {
    light: {
        background: '#ffffff', surface: '#f2f4f7', text: '#1a1d23', muted: '#4a5160',
        accent: '#1f4fbf', accentText: '#ffffff', font: 'system-ui, sans-serif', spacing: '1rem',
    },
    dark: {
        background: '#14171c', surface: '#1f242c', text: '#eef0f4', muted: '#b6bdc9',
        accent: '#9dbcff', accentText: '#0b1020', font: 'system-ui, sans-serif', spacing: '1rem',
    },
} satisfies Record<string, Theme>;

export type PlayerOptions = {
    course: LearnerCourse;
    state?: SessionState | null;
    theme?: Theme;
    onEvent?: (event: LearnerEvent) => void;
    onState?: (state: SessionState) => void;
    assetUrl?: (asset: CourseAsset) => string;
    newId?: () => string;
    /** Modules that have their own code at modules/<id>.js, and the characters of state each may save. */
    components?: Components;
};

export type Player = {
    session: Session;
    setTheme(theme: Theme): void;
    suspend(): void;
    resume(): void;
    exit(): void;
    /** Starts a fresh course attempt. */
    restart(): void;
    destroy(): void;
};

type Attributes = Record<string, string | boolean | ((event: Event) => void)>;

function element<K extends keyof HTMLElementTagNameMap>(tag: K, attributes: Attributes = {},
    ...children: (Node | string)[]): HTMLElementTagNameMap[K] {
    const made = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) {
        if (typeof value === 'function') made.addEventListener(name, value);
        else if (typeof value === 'boolean') made.toggleAttribute(name, value);
        else made.setAttribute(name, value);
    }
    made.append(...children);
    return made;
}

const button = (label: string, click: () => void, attributes: Attributes = {}) =>
    element('button', { type: 'button', click, ...attributes }, label);

// **bold** and *italic*, only where the marks hug the words, so "2 * 3 * 4" stays as typed.
const marks = /(\*\*[^*\s](?:[^*]*[^*\s])?\*\*|\*[^*\s](?:[^*]*[^*\s])?\*)/;
const inline = (text: string): (Node | string)[] => text.split(marks).map((part, at) => at % 2 === 0 ? part
    : part.startsWith('**') ? element('strong', {}, part.slice(2, -2)) : element('em', {}, part.slice(1, -1)));

// Blank lines separate paragraphs and lists. A block is a list when every line starts "- " or "1. ". Each
// block and list item takes its own direction from its first strong character. Nothing is read as markup.
const prose = (text: string): HTMLElement[] => text.split(/\n\s*\n/).filter(p => p.trim()).map(block => {
    const lines = block.split('\n').filter(line => line.trim());
    for (const [tag, start] of [['ul', /^\s*-\s+/], ['ol', /^\s*\d+[.)]\s+/]] as const)
        if (lines.every(line => start.test(line)))
            return element(tag, {}, ...lines.map(line => element('li', { dir: 'auto' }, ...inline(line.replace(start, '')))));
    return element('p', { dir: 'auto' }, ...inline(block));
});

let players = 0;

export function createPlayer(root: HTMLElement, options: PlayerOptions): Player {
    const language = options.theme?.language ?? 'en';
    speak(language);
    root.lang = language;
    root.dir = directionOf(language);
    const course = loadCourse(options.course, options.components);
    const session = new Session(course, options.state ?? null,
        { event: options.onEvent, state: options.onState }, options.newId);
    const url = options.assetUrl ?? ((asset: CourseAsset) => asset.path);
    const prefix = `enl${++players}`;
    const domId = (name: string) => `${prefix}-${name}`;

    let pageId = '';
    let updates: (() => void)[] = [];

    const logo = element('img', { class: 'enl-logo', hidden: true, alt: '' });
    const progressText = element('span', { class: 'enl-progress-text' });
    const bar = element('progress', { 'aria-label': say('Required activities done') });
    const toggleMenu = button(say('Menu'), () => setMenu(!menuOpen()),
        { class: 'enl-menu-button', 'aria-expanded': 'false', 'aria-controls': domId('menu') });
    const progressBox = element('div', { class: 'enl-progress' }, bar, progressText);
    const menu = element('nav', { id: domId('menu'), class: 'enl-menu', 'aria-label': say('Course menu') });
    const main = element('main', { id: domId('main'), class: 'enl-main', tabindex: '-1' });
    const skip = element('a', {
        href: `#${domId('main')}`, class: 'enl-skip',
        click: e => { e.preventDefault(); main.focus(); },
    }, say('Skip to lesson'));
    const kit = learnerTools(course, { go: (pageId: string) => go(pageId), current: () => pageId, domId,
        unlocked: id => session.unlocked(id) });
    const shell = element('div', { class: 'enl-player' },
        skip,
        element('header', { class: 'enl-header' },
            toggleMenu, logo, element('h1', { dir: 'auto' }, course.source.title),
            progressBox, kit.button),
        kit.panel,
        element('div', { class: 'enl-body' }, menu, main));

    const menuOpen = () => shell.classList.contains('enl-menu-open');
    function setMenu(open: boolean) {
        shell.classList.toggle('enl-menu-open', open);
        toggleMenu.setAttribute('aria-expanded', String(open));
    }
    shell.addEventListener('keydown', e => {
        if (e.key !== 'Escape' || !menuOpen()) return;
        setMenu(false);
        toggleMenu.focus();
    });

    const cover = element('img', { class: 'enl-cover', alt: '' });
    let note: string | undefined;
    const learner = element('input', { type: 'text', maxlength: '80', 'aria-label': say('Your name'), autocomplete: 'name' });
    const named = element('p', { class: 'enl-certificate-name' });
    const noted = element('p', {});
    const earned = element('p', {});
    learner.addEventListener('input', () => { named.textContent = learner.value; });
    const certificate = element('section', { class: 'enl-certificate', hidden: true },
        element('h3', {}, say('Certificate of completion')), element('label', { class: 'enl-no-print' }, `${say('Your name')} `, learner),
        named, element('p', { dir: 'auto' }, course.source.title), earned, noted,
        element('p', { class: 'enl-hint' }, say('Made on this device. It is not a verified record of your learning system.')),
        button(say('Print certificate'), () => print(), { class: 'enl-no-print enl-print' }));
    const today = () => {
        // An English course without a region, or a tag the browser does not know, takes the browser's own form.
        try { return new Date().toLocaleDateString(spoken() === 'en' ? undefined : spoken()); } catch { return new Date().toLocaleDateString(); }
    };
    function certify() {
        certificate.hidden = note === undefined || session.pending
            || session.completion !== 'completed' || session.success === 'failed';
        noted.textContent = note ?? '';
        earned.textContent = session.bestPercent === null ? say('Completed {0}', today())
            : say('Completed {0} with a score of {1}%', today(), Math.floor(session.bestPercent));
    }

    function setTheme(theme: Theme) {
        const { logo: brand, progress, cover: picture, certificate: offered, tools, reports: _, language: __, ...values } = theme;
        kit.button.hidden = !tools;
        if (!tools) kit.panel.hidden = true;
        note = offered;
        if (picture) Object.assign(cover, { src: picture.url, alt: picture.alt });
        cover.toggleAttribute('data-set', !!picture);
        cover.hidden = !picture || session.bookmark !== null && session.bookmark.pageId !== course.pages[0]!.id;
        certify();
        progressBox.hidden = progress === false;
        for (const [name, value] of Object.entries(values))
            shell.style.setProperty(`--enl-${name.replace(/[A-Z]/g, c => `-${c.toLowerCase()}`)}`, value);
        logo.hidden = !brand;
        if (brand) Object.assign(logo, { src: brand.url, alt: brand.alt });
    }

    function go(nextPage: string, nodeId: string | null = null, focus = true) {
        if (!session.unlocked(nextPage)) return;
        pageId = nextPage;
        setMenu(false);
        session.visit(nextPage, nodeId);
        build();
        const target = nodeId ? document.getElementById(domId(nodeId)) : null;
        if (focus) (target ?? main.querySelector('h2'))?.focus();
        else target?.scrollIntoView({ block: 'nearest' });
    }

    function buildMenu(parent: string): HTMLUListElement {
        const list = element('ul');
        for (const node of course.children(parent)) {
            if (node.kind === 'group') {
                list.append(element('li', {}, element('span', { class: 'enl-group', dir: 'auto' }, node.title), buildMenu(node.id)));
            } else if (node.kind === 'page') {
                const note = element('span', { class: 'enl-note' });
                const link = element('button', { type: 'button', click: () => go(node.id) },
                    element('span', { dir: 'auto' }, node.title), ' ', note);
                menuUpdates.push(() => {
                    const locked = !session.unlocked(node.id);
                    link.disabled = locked;
                    if (node.id === pageId) link.setAttribute('aria-current', 'page');
                    else link.removeAttribute('aria-current');
                    const complete = course.required.some(a => a.pageId === node.id) && session.satisfied(node.id);
                    note.textContent = locked ? say('(locked)') : complete ? say('(done)') : '';
                });
                list.append(element('li', {}, link));
            }
        }
        return list;
    }

    // A node's prerequisites hide its content behind a note saying what to finish first.
    function gate(node: CourseNode, content: HTMLElement): HTMLElement {
        if (!node.prerequisites.length) return content;
        const titles = node.prerequisites.map(id => `“${course.node(id)!.title}”`).join(', ');
        const note = element('p', { class: 'enl-locked' }, say('Complete {0} to unlock this part.', titles));
        updates.push(() => {
            const locked = !session.unlocked(node.id);
            content.hidden = locked;
            note.hidden = !locked;
        });
        return element('div', {}, note, content);
    }

    function links(node: CourseNode): HTMLElement[] {
        const targets = node.links.map(id => course.node(id)).filter(n => n !== undefined);
        if (!targets.length) return [];
        const list = element('ul', { class: 'enl-links' });
        for (const target of targets) {
            const activity = course.activity(target.id);
            let page: CourseNode | undefined = target;
            while (page && page.kind !== 'page') page = course.node(page.parentId);
            if (!page) continue;
            const destination = page.id;
            const link = button(say('Go to {0}', target.title), () => go(destination, activity?.id ?? null));
            updates.push(() => { link.disabled = !session.unlocked(target.id); });
            list.append(element('li', {}, link));
        }
        return [list];
    }

    function build() {
        updates = [];
        const page = course.node(pageId)!;
        const content = element('div', {});
        const articles = course.children(page.id);
        for (const article of articles) {
            const section = element('section', { class: 'enl-article', 'data-part': article.id });
            const titled = article.title !== page.title || articles.length > 1;
            if (titled)
                section.append(element('h3', { dir: 'auto' }, article.title));
            for (const block of course.children(article.id)) {
                const group = element('div', { class: block.paired ? 'enl-block enl-paired' : 'enl-block', 'data-part': block.id });
                for (const node of course.children(block.id)) {
                    const part = gate(node, component(course.activity(node.id)!, titled ? 'h4' : 'h3'));
                    group.append(asked([node.id], part));
                }
                group.append(...links(block));
                section.append(gate(block, group));
            }
            section.append(...links(article));
            content.append(gate(article, section));
        }
        content.append(...links(page));
        const here = course.questions.filter(q => q.pageId === page.id).map(q => q.id);
        if (here.length) content.append(asked(here, assessmentPanel()));

        const at = course.pages.indexOf(page);
        const pager = element('div', { class: 'enl-pager' });
        for (const [label, step] of [['Previous', -1], ['Next', 1]] as const) {
            const target = course.pages[at + step];
            if (!target) continue;
            const move = button(say(label), () => go(target.id), { class: `enl-${label.toLowerCase()}` });
            updates.push(() => { move.disabled = !session.unlocked(target.id); });
            pager.append(move);
        }
        cover.hidden = !cover.hasAttribute('data-set') || page !== course.pages[0];
        markTerms(content, course, domId);
        main.replaceChildren(cover, element('h2', { tabindex: '-1', dir: 'auto', 'data-part': page.id }, page.title), gate(page, content), certificate, pager);
        refresh();
    }

    // What this attempt did not draw from a question bank is not shown. A new attempt draws again.
    function asked(ids: string[], part: HTMLElement): HTMLElement {
        const banked = new Set(course.source.assessment?.draws?.flatMap(d => d.questions));
        if (!ids.every(id => banked.has(id))) return part;
        const holder = element('div', {}, part);
        updates.push(() => { holder.hidden = !ids.some(id => session.isAsked(id)); });
        return holder;
    }

    function component(activity: Activity, heading: 'h3' | 'h4'): HTMLElement {
        const { module, node, id } = activity;
        const box = element('div', {
            class: `enl-component enl-${module.kind}`, id: domId(id), tabindex: '-1', 'data-node': id,
        }, element(heading, { dir: 'auto' }, node.title));
        const formatted = (nodes: MarkdownNode[], part: number) => drawMarkdown(nodes, {
            heading: heading === 'h3' ? 4 : 5, prefix: domId(`${id}-${part}`), courseLink,
            image: target => {
                const held = course.source.assets.find(a => a.id.toLowerCase() === target && node.assetIds.includes(a.id));
                return held?.mediaType.startsWith('image/') ? url(held) : null;
            },
            component: componentLink,
        });

        switch (module.kind) {
            case 'text':
                box.append(...prose(module.text), ...assetImages(activity));
                if (module.summary)
                    box.append(disclosure(activity, 0, { title: module.summary, body: module.detail },
                        () => session.data(id).open === true));
                break;
            case 'formatted':
                box.append(...formatted(module.body, 0),
                    ...assetImages(activity, [...pictured(module.body), ...pictured(module.detail)]));
                if (module.summary)
                    box.append(disclosure(activity, 0, { title: module.summary, body: formatted(module.detail, 1) },
                        () => session.data(id).open === true));
                break;
            case 'accordion':
                module.sections.forEach((section, index) => box.append(disclosure(activity, index, section, () => {
                    const open = session.data(id).open;
                    return Array.isArray(open) && open.includes(index);
                })));
                break;
            case 'flashcards':
                box.append(flashcards(activity));
                break;
            case 'tabs':
                box.append(tabs(activity));
                break;
            case 'hotspots':
                box.append(hotspots(activity));
                break;
            case 'image': {
                const image = element('img', { src: url(module.asset), alt: module.alt });
                box.append(element('figure', {}, image,
                    ...module.caption ? [element('figcaption', { dir: 'auto' }, module.caption)] : []));
                break;
            }
            case 'audio':
            case 'video': {
                const media = element(module.kind, {
                    src: url(module.asset), controls: true, preload: 'metadata',
                    'aria-label': node.title, ended: () => session.mediaEnded(id),
                });
                if (module.captions)
                    media.append(element('track', { kind: 'captions', src: url(module.captions), label: say('Captions'), default: true }));
                if (module.kind === 'video' && module.poster) media.setAttribute('poster', url(module.poster));
                box.append(element('figure', {}, media,
                    ...module.caption ? [element('figcaption', { dir: 'auto' }, module.caption)] : []));
                if (module.transcript)
                    box.append(element('details', {}, element('summary', {}, say('Transcript')), ...prose(module.transcript)));
                break;
            }
            case 'interactive':
                box.append(...interactive(activity));
                break;
            case 'interaction':
                updates.push(drawInteraction(activity, box, session, { domId, formatted, url }));
                break;
            case 'timeline':
            case 'process':
            case 'glossary':
            case 'scenario':
            case 'carousel':
                updates.push(drawParts(activity, box, session, { domId, prose, url }));
                break;
            case 'question':
                if (module.form === 'choice') question(activity, box);
                else updates.push(drawExercise(activity, box, session, { domId, url }));
                break;
            case 'survey':
                updates.push(drawExercise(activity, box, session, { domId, url }));
                break;
            case 'component':
                box.append(isolated(activity));
                break;
        }
        box.append(...links(node));
        completionRow(activity, box);
        updates.push(() => { if (!box.closest('[hidden]')) session.view(id); });
        return box;
    }

    // Files a text activity carries have no alternative text in its data, so they are shown as decoration.
    const assetImages = (activity: Activity, inText: string[] = []) => activity.node.assetIds
        .filter(id => !inText.includes(id.toLowerCase()))
        .map(id => course.source.assets.find(a => a.id === id)!)
        .filter(a => a.mediaType.startsWith('image/'))
        .map(a => element('img', { src: url(a), alt: '' }));

    // The pictures the text places itself.
    const pictured = (nodes: MarkdownNode[]): string[] =>
        nodes.flatMap(n => n.type === 'image' ? [n.href!] : pictured(n.children ?? []));

    // An activity the text refers to: a button that goes to it, under the same locks as the menu.
    function componentLink(target: string): Node | null {
        const activity = course.activities.find(a => a.id.toLowerCase() === target);
        if (!activity) return null;
        const link = button(`Go to ${activity.node.title}`, () => go(activity.pageId, activity.id),
            { class: 'enl-component-link' });
        updates.push(() => { link.disabled = !session.unlocked(activity.id); });
        return element('p', {}, link);
    }

    // A link written in the text to another lesson. It follows the same locks as the menu.
    function courseLink(target: string, label: (Node | string)[]): Node | null {
        if (!course.pages.some(p => p.id.toLowerCase() === target)) return null;
        const page = course.pages.find(p => p.id.toLowerCase() === target)!.id;
        const link = element('button', { type: 'button', class: 'enl-course-link', click: () => go(page) }, ...label);
        updates.push(() => { link.disabled = !session.unlocked(page); });
        return link;
    }

    function disclosure(activity: Activity, index: number, section: { title: string; body: string | Node[] },
        isOpen: () => boolean) {
        const panelId = domId(`${activity.id}-${index}`);
        const panel = element('div', { id: panelId, class: 'enl-panel' },
            ...typeof section.body === 'string' ? prose(section.body) : section.body);
        const header = element('button', {
            type: 'button', class: 'enl-disclosure', 'aria-controls': panelId, dir: 'auto',
            click: () => session.toggle(activity.id, index),
        }, section.title);
        updates.push(() => {
            const open = isOpen();
            header.setAttribute('aria-expanded', String(open));
            panel.hidden = !open;
        });
        return element('div', {}, header, panel);
    }

    // One card at a time. Its back is read out when it is turned, and cards to see again can be taken alone.
    function flashcards(activity: Activity): HTMLElement {
        const { module, id } = activity;
        if (module.kind !== 'flashcards') throw new Error('Not flashcards.');
        const cards = module.sections;
        let turned = false, again = false;
        const position = element('p', { class: 'enl-card-position' });
        const front = element('p', { class: 'enl-card-front', dir: 'auto' });
        const back = element('div', { class: 'enl-card-back', role: 'status' });
        const summary = element('p', {});
        // The cards being gone through: all, or those not yet known.
        const deck = () => cards.map((_, i) => i).filter(i => !again || !session.cards(id).known.includes(i));
        const current = () => {
            const at = Math.min(session.cards(id).at, cards.length - 1), list = deck();
            return list.includes(at) ? at : list.find(i => i > at) ?? list[0] ?? at;
        };
        const move = (step: number) => {
            const list = deck();
            if (!list.length) return;
            turned = false;
            session.card(id, list[(list.indexOf(current()) + step + list.length) % list.length]!);
            refresh();
        };
        const turn = button(say('Turn card'), () => {
            turned = !turned;
            session.card(id, current(), turned ? { turned: true } : {});
            refresh();
        }, { class: 'enl-turn' });
        const mark = (known: boolean) => {
            const at = current();
            session.card(id, at, { known });
            move(1);
        };
        const knew = button(say('I knew it'), () => mark(true)), not = button(say('See again'), () => mark(false));
        const only = button(say('Only cards to see again'), () => { again = !again; turned = false; refresh(); });
        function refresh() {
            const at = current(), list = deck(), { known } = session.cards(id);
            if (again && !list.length) again = false;
            const card = cards[at]!;
            position.textContent = say('Card {0} of {1}', deck().indexOf(at) + 1, deck().length);
            front.textContent = card.title;
            back.replaceChildren(...turned ? prose(card.body) : []);
            turn.textContent = turned ? say('Show the front') : say('Turn card');
            knew.hidden = not.hidden = !turned;
            only.setAttribute('aria-pressed', String(again));
            only.hidden = !again && (!known.length || known.length === cards.length);
            summary.textContent = say('{0} of {1} known.', known.length, cards.length);
        }
        updates.push(refresh);
        return element('div', {}, position, element('div', { class: 'enl-card' }, front, back),
            element('div', { class: 'enl-card-actions' }, button(say('Previous card'), () => move(-1)), turn,
                button(say('Next card'), () => move(1)), knew, not), summary, only);
    }

    // One panel shows at a time. Arrow keys, Home and End move between the tabs.
    function tabs(activity: Activity): HTMLElement {
        const { module, id, node } = activity;
        if (module.kind !== 'tabs') throw new Error('Not tabs.');
        const count = module.sections.length;
        const current = () => {
            const open = session.data(id).open;
            return Array.isArray(open) ? open[0] ?? 0 : 0;
        };
        const headers = module.sections.map((section, index) => element('button', {
            type: 'button', role: 'tab', class: 'enl-tab', dir: 'auto', id: domId(`${id}-tab-${index}`),
            'aria-controls': domId(`${id}-${index}`), click: () => session.tab(id, index),
        }, section.title));
        const list = element('div', { role: 'tablist', class: 'enl-tablist', 'aria-label': node.title }, ...headers);
        list.addEventListener('keydown', event => {
            const back = getComputedStyle(list).direction === 'rtl' ? 'ArrowRight' : 'ArrowLeft';
            const on = back === 'ArrowLeft' ? 'ArrowRight' : 'ArrowLeft';
            const next = event.key === on ? (current() + 1) % count : event.key === back ? (current() + count - 1) % count
                : event.key === 'Home' ? 0 : event.key === 'End' ? count - 1 : -1;
            if (next < 0) return;
            event.preventDefault();
            session.tab(id, next);
            headers[next]!.focus();
        });
        const panels = module.sections.map((section, index) => element('div', {
            id: domId(`${id}-${index}`), role: 'tabpanel', class: 'enl-panel', tabindex: '0',
            'aria-labelledby': domId(`${id}-tab-${index}`),
        }, ...prose(section.body)));
        updates.push(() => {
            const at = current();
            headers.forEach((header, index) => {
                header.setAttribute('aria-selected', String(index === at));
                header.tabIndex = index === at ? 0 : -1;
                panels[index]!.hidden = index !== at;
            });
        });
        return element('div', {}, list, ...panels);
    }

    // Numbered buttons on the picture open the same places that the list under it names.
    function hotspots(activity: Activity): HTMLElement {
        const { module, id } = activity;
        if (module.kind !== 'hotspots') throw new Error('Not hotspots.');
        const state = () => {
            const { open, seen } = session.data(id);
            return { open: Array.isArray(open) ? open : [], seen: seen ?? [] };
        };
        const picture = element('div', { class: 'enl-hotspots' }, element('img', { src: url(module.asset), alt: module.alt }));
        const list = element('ol', { class: 'enl-places' });
        module.sections.forEach((spot, index) => {
            const marker = button(String(index + 1), () => session.toggle(id, index), {
                class: 'enl-spot', 'aria-label': say('Place {0}: {1}', index + 1, spot.title),
                'aria-controls': domId(`${id}-${index}`), style: `left:${spot.x}%;top:${spot.y}%`,
            });
            picture.append(marker);
            updates.push(() => {
                const { open, seen } = state();
                marker.setAttribute('aria-expanded', String(open.includes(index)));
                marker.classList.toggle('enl-visited', seen.includes(index));
            });
            list.append(element('li', {}, disclosure(activity, index, spot, () => state().open.includes(index))));
        });
        return element('figure', {}, picture,
            ...module.caption ? [element('figcaption', { dir: 'auto' }, module.caption)] : [], list);
    }

    // A video that stops at its moments. The same stops are listed under it, so none depends on playing it.
    function interactive(activity: Activity): HTMLElement[] {
        const { module, id, node } = activity;
        if (module.kind !== 'interactive') throw new Error('Not a video.');
        const video = element('video', {
            src: url(module.asset), controls: true, preload: 'metadata', 'aria-label': node.title,
            ended: () => session.mediaEnded(id),
        });
        if (module.captions)
            video.append(element('track', { kind: 'captions', src: url(module.captions), label: say('Captions'), default: true }));
        if (module.poster) video.setAttribute('poster', url(module.poster));
        const panel = element('div', { class: 'enl-cue', role: 'region', 'aria-label': say('Video stop'), tabindex: '-1', hidden: true });
        const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
        let open = -1, last = 0;

        function show(index: number) {
            const cue = (module as { cues: Cue[] }).cues[index]!;
            open = index;
            const resume = () => { panel.hidden = true; open = -1; void video.play()?.catch(() => {}); video.focus(); };
            const parts: Node[] = [element('p', { class: 'enl-cue-title', dir: 'auto' }, cue.title),
                ...prose(cue.text)];
            if (cue.kind === 'question') {
                const multiple = cue.correct.length > 1;
                const inputs = cue.choices.map(() => element('input', {
                    type: multiple ? 'checkbox' : 'radio', name: domId(`cue-${id}-${index}`),
                }));
                const feedback = element('p', { class: 'enl-feedback', role: 'status' });
                const go_ = button(say('Continue'), resume, { class: 'enl-continue', hidden: !session.video(id).done.includes(index) });
                const check = button(say('Check answer'), () => {
                    const chosen = inputs.flatMap((input, i) => input.checked ? [i] : []);
                    if (!chosen.length) return;
                    const right = chosen.length === cue.correct.length && cue.correct.every(i => chosen.includes(i));
                    feedback.textContent = right ? say('Correct.') : say('Not correct. You can try again.');
                    session.passed(id, index);
                    go_.hidden = false;
                }, { class: 'enl-check' });
                parts.push(element('fieldset', {}, element('legend', {}, multiple ? say('Choose every correct answer.') : say('Choose one answer.')),
                    ...cue.choices.map((choice, i) => element('label', {}, inputs[i]!, element('span', { dir: 'auto' }, choice)))),
                    feedback, check, go_);
            } else {
                if (cue.kind === 'link') {
                    const target = course.pages.find(p => p.id.toLowerCase() === cue.page);
                    if (target) parts.push(button(say('Go to {0}', target.title), () => { session.passed(id, index); go(target.id); }));
                }
                parts.push(button(say('Continue'), () => { session.passed(id, index); resume(); }, { class: 'enl-continue' }));
            }
            panel.replaceChildren(...parts);
            panel.hidden = false;
        }

        // The first stop not yet passed holds the video: a question also when the learner seeks past it.
        function stop(seeking: boolean) {
            const done = session.video(id).done, now = video.currentTime;
            const due = module.kind === 'interactive' ? module.cues.findIndex((c, i) =>
                !done.includes(i) && c.at <= now && (c.kind === 'question' || !seeking && c.at >= last - 0.5)) : -1;
            last = now;
            if (due < 0) return;
            const at = (module as { cues: Cue[] }).cues[due]!.at;
            video.pause();
            if (now > at + 0.5) video.currentTime = at;
            if (open !== due) { show(due); panel.focus(); }
        }
        video.addEventListener('timeupdate', () => {
            stop(video.seeking);
            if (Math.abs(video.currentTime - session.video(id).at) >= 10) session.watched(id, video.currentTime);
        });
        video.addEventListener('seeked', () => stop(true));
        video.addEventListener('pause', () => { if (video.currentTime > 0) session.watched(id, video.currentTime); });
        video.addEventListener('play', () => { if (open >= 0 && !session.video(id).done.includes(open)) video.pause(); else panel.hidden = true; });
        video.addEventListener('loadedmetadata', () => {
            const { at } = session.video(id);
            if (at > 0 && at < video.duration - 1) { last = at; video.currentTime = at; }
        });

        const list = element('ol', { class: 'enl-cues' });
        module.cues.forEach((cue, index) => {
            const kind = say(({ question: 'Question', note: 'Note', link: 'Link' } as const)[cue.kind]);
            const note = element('span', { class: 'enl-note' });
            list.append(element('li', {}, button(`${clock(cue.at)} · ${kind}: ${cue.title}`, () => { show(index); panel.focus(); }), ' ', note));
            updates.push(() => {
                note.textContent = !session.video(id).done.includes(index) ? '' : cue.kind === 'question' ? say('(answered)') : say('(seen)');
            });
        });
        return [
            element('figure', {}, video,
                ...module.caption ? [element('figcaption', { dir: 'auto' }, module.caption)] : []),
            panel, ...module.cues.length ? [list] : [],
            ...module.transcript ? [element('details', {}, element('summary', {}, say('Transcript')), ...prose(module.transcript))] : [],
        ];
    }

    // Another module's code never shares a document with the player: it has a frame without an origin, and
    // what it sends is checked here.
    const frames = new Map<Window, Activity>();
    function isolated(activity: Activity): HTMLIFrameElement {
        const { module, id, node } = activity;
        if (module.kind !== 'component') throw new Error('Not a component.');
        const frame = element('iframe', {
            class: 'enl-frame', sandbox: 'allow-scripts', title: node.title,
            src: `component.html?module=${encodeURIComponent(module.moduleId)}`,
        });
        frame.addEventListener('load', () => {
            const inside = frame.contentWindow!;
            frames.set(inside, activity);
            inside.postMessage({ type: 'init', data: module.data, state: session.data(id).component ?? null }, '*');
        });
        return frame;
    }
    function heard(event: MessageEvent) {
        const activity = frames.get(event.source as Window);
        const frame = [...main.querySelectorAll('iframe')].find(f => f.contentWindow === event.source);
        if (!activity || !frame || event.origin !== 'null') return;
        const message = event.data;
        if (message?.type === 'complete') session.completed(activity.id);
        else if (message?.type === 'save') {
            // Kept as the JSON that was measured, against what the module declared. Publishing counts on that.
            const most = activity.module.kind === 'component' ? options.components!.get(activity.module.moduleId)! : 0;
            const state = message.state;
            if (!state || typeof state !== 'object' || Array.isArray(state)) return;
            const json = JSON.stringify(state);
            if (json.length <= most) session.keep(activity.id, JSON.parse(json));
        } else if (message?.type === 'size' && Number.isFinite(message.height))
            frame.style.height = `${Math.min(2000, Math.max(40, message.height))}px`;
    }
    addEventListener('message', heard);
    // Time counts only while the course is open and visible.
    const ticking = course.source.assessment?.rules?.minutes
        ? setInterval(() => { if (document.visibilityState === 'visible') session.passTime(); }, 1000) : 0;

    function completionRow(activity: Activity, box: HTMLElement) {
        const { id, trigger, required, graded, module } = activity;
        if (module.kind === 'question' || module.kind === 'survey' || !required) return;
        const hint = {
            view: '', acknowledge: '', completed: module.kind === 'interactive' ? say('Answer the questions in the video to complete this.')
                : module.kind === 'flashcards' ? say('Turn every card to complete this.') : '', ended: say(module.kind === 'audio' ? 'Play the audio to the end to complete this.' : 'Play the video to the end to complete this.'),
            open: module.kind === 'tabs' ? say('Visit every tab to complete this.') : say('Open every section to complete this.'), submit: '',
        }[trigger];
        const state = element('p', { class: 'enl-state', role: 'status' });
        if (trigger === 'acknowledge') {
            const done = button(say('Mark as done'), () => session.acknowledge(id), { class: 'enl-acknowledge' });
            // aria-disabled rather than disabled, so keyboard focus stays where it was.
            updates.push(() => done.setAttribute('aria-disabled', String(session.isDone(id))));
            box.append(done);
        }
        updates.push(() => { state.textContent = session.isDone(id) ? say('Completed') : graded ? '' : hint; });
        box.append(state);
    }

    function question(activity: Activity, box: HTMLElement) {
        const { module, id, graded } = activity;
        if (module.kind !== 'question') return;
        const hint = `${module.multiple ? say('Choose every correct answer.') : say('Choose one answer.')} ${graded ? say('Graded.') : say('Practice, not graded.')}`;
        const inputs = module.choices.map((_, index) => element('input', {
            type: module.multiple ? 'checkbox' : 'radio', name: domId(`q-${id}`), value: String(index),
            change: () => session.select(id, inputs.flatMap((input, i) => input.checked ? [i] : [])),
        }));
        const labels = module.choices.map((choice, i) => element('label', {}, inputs[i]!, element('span', { dir: 'auto' }, choice)));
        const fieldset = element('fieldset', {},
            element('legend', { dir: 'auto' }, module.question),
            element('p', { class: 'enl-hint' }, hint), ...labels);
        const feedback = element('p', { class: 'enl-feedback', role: 'status', tabindex: '-1' });
        box.append(fieldset, ...hintOf(module.hint), feedback);

        let order = '';
        let check: HTMLButtonElement | undefined, again: HTMLButtonElement | undefined;
        if (!graded) {
            check = button(say('Check answer'), () => { session.check(id); feedback.focus(); }, { class: 'enl-check' });
            again = button(say('Try again'), () => { session.tryAgain(id); inputs[0]!.focus(); }, { class: 'enl-again' });
            box.append(check, again);
        }
        updates.push(() => {
            const selected = session.selected(id), submitted = session.isSubmitted(id);
            const places = session.order(id, labels.length);
            if (order !== places.join()) {
                order = places.join();
                fieldset.append(...places.map(i => labels[i]!));
            }
            inputs.forEach((input, i) => {
                input.checked = selected.includes(i);
                input.disabled = submitted || graded && session.awaitsStart;
            });
            const right = submitted && session.isCorrect(id);
            const extra = right ? module.feedbackCorrect : module.feedbackIncorrect;
            feedback.textContent = submitted ? `${say(right ? 'Correct.' : 'Not correct.')}${extra && ` ${extra}`}` : '';
            if (check) {
                check.hidden = submitted;
                check.disabled = !selected.length;
                again!.hidden = !submitted;
            }
        });
    }

    function hintOf(hint: string) {
        return hint ? [element('details', { class: 'enl-question-hint' }, element('summary', {}, say('Show a hint')),
            element('p', { dir: 'auto' }, hint))] : [];
    }

    function assessmentPanel(): HTMLElement {
        const limit = course.source.assessment!.rules;
        const clock = element('p', { class: 'enl-clock' });
        const extra = element('input', { type: 'checkbox' });
        const extraLabel = element('label', {}, extra, ` ${say('I need extra time (half as much again)')}`);
        const begin = button(say('Start the assessment'), () => {
            session.startTimer(extra.checked);
            (main.querySelector<HTMLElement>('.enl-question :is(input, select, button):not(:disabled)') ?? status).focus();
        }, { class: 'enl-start' });
        const clockText = (seconds: number) => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
        const status = element('p', { role: 'status', tabindex: '-1', class: 'enl-result' });
        const submit = button(say('Submit answers'), () => { session.submit(); status.focus(); }, { class: 'enl-submit' });
        const retry = button(say('Try again'), () => {
            session.retry();
            (main.querySelector<HTMLElement>('.enl-question :is(input, select, button):not(:disabled)') ?? status).focus();
        }, { class: 'enl-retry' });
        updates.push(() => {
            const a = session.assessment!;
            const best = session.bestPercent;
            let text: string;
            if (a.submitted) {
                text = [say('You scored {0} ({1} of {2}).', percent(a.percent!, a.passPercent), a.correct, a.total),
                    say('The pass mark is {0}%.', a.passPercent), say(a.percent! >= a.passPercent ? 'Passed.' : 'Not passed.'),
                    say('Best score {0}.', percent(best!, a.passPercent)), attempts(a.remaining),
                    ...session.completion === 'completed' ? [] : [say('Other required activities are still to do.')]].join(' ');
            } else {
                text = [say('{0} of {1} graded questions answered.', a.answered, a.total), say('The pass mark is {0}%.', a.passPercent),
                    attempts(a.remaining), ...best === null ? [] : [say('Best score {0}.', percent(best, a.passPercent))]].join(' ');
            }
            status.textContent = text;
            const waiting = session.awaitsStart && !a.submitted && a.remaining > 0;
            begin.hidden = !waiting;
            extraLabel.hidden = !waiting || !limit?.extraTime;
            clock.hidden = !limit?.minutes || a.submitted || a.remaining === 0;
            clock.textContent = waiting ? say('You have {0} minutes once you start.', limit?.minutes ?? 0)
                : say('Time left {0}. Unanswered questions count as wrong when it ends.', clockText(session.timeLeft));
            submit.hidden = a.submitted || a.remaining === 0;
            submit.disabled = !a.canSubmit;
            retry.hidden = !a.canRetry;
        });
        return element('section', { class: 'enl-assessment' }, element('h3', {}, say('Assessment')), clock, extraLabel, begin, status, submit, retry);
    }

    const attempts = (left: number) => left === 0 ? say('No submissions left.')
        : left === 1 ? say('1 submission left.') : say('{0} submissions left.', left);
    // Rounded, unless rounding would show a failed score as the pass mark.
    const percent = (value: number, pass: number) =>
        `${value < pass && Math.round(value) >= pass ? (Math.floor(value * 10) / 10).toFixed(1) : Math.round(value)}%`;

    const menuUpdates: (() => void)[] = [];
    let refreshing = false, again = false;
    function refresh() {
        if (session.pending) return;
        // Showing a component can complete it, which changes what else is shown.
        if (refreshing) { again = true; return; }
        refreshing = true;
        do {
            again = false;
            updates.forEach(update => update());
            menuUpdates.forEach(update => update());
            certify();
            const { done, total } = session.progress();
            bar.max = total || 1;
            bar.value = done;
            const outcome = session.completion === 'completed'
                ? ` ${say(session.success === 'passed' ? 'Course completed, passed.'
                    : session.success === 'failed' ? 'Course completed, failed.' : 'Course completed.')}` : '';
            progressText.textContent = total ? say('{0} of {1} required activities done.', done, total) + outcome : '';
        } while (again);
        refreshing = false;
    }

    function open(focus: boolean) {
        menuUpdates.length = 0;
        menu.replaceChildren(buildMenu(course.source.courseId));
        menu.hidden = false;
        const bookmark = session.bookmark;
        const first = course.pages.find(p => session.unlocked(p.id)) ?? course.pages[0]!;
        go(bookmark?.pageId ?? first.id, bookmark?.nodeId ?? null, focus);
    }

    // Progress from another revision is not touched until the learner chooses.
    function offer() {
        menu.hidden = true;
        progressText.textContent = '';
        bar.value = 0;
        main.replaceChildren(
            element('h2', {}, say('This course has been updated')),
            element('p', {}, say('Your saved progress is from an earlier version. Continue with what still applies, or start again.')),
            element('div', { class: 'enl-pager' },
                button(say('Continue with saved progress'), () => { session.accept(); open(true); }, { class: 'enl-accept' }),
                button(say('Start again'), () => { session.restart(); open(true); }, { class: 'enl-discard' })));
    }

    const unsubscribe = session.subscribe(() => {
        shell.classList.toggle('enl-stopped', session.stopped);
        main.inert = menu.inert = session.stopped;
        if (session.stopped) main.querySelectorAll<HTMLMediaElement>('audio, video').forEach(media => media.pause());
        refresh();
    });

    setTheme({ ...themes.light, ...options.theme });
    root.replaceChildren(shell);
    if (session.pending) offer();
    else {
        session.start();
        open(false);
    }

    return {
        session, setTheme,
        suspend: () => session.suspend(),
        resume: () => session.resume(),
        exit: () => session.exit(),
        restart: () => {
            // The page on screen belongs to the old attempt, so it must not report anything to the new one.
            updates = [];
            session.restart();
            open(false);
        },
        destroy: () => { clearInterval(ticking); removeEventListener('message', heard); unsubscribe(); root.replaceChildren(); },
    };
}
