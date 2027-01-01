// Search, bookmarks and personal notes. They are the learner's own: kept in this browser where it allows it,
// and never sent to the learning system.
import type { Course, CourseNode } from './course.js';
import { say } from './words.js';

type Host = { go(pageId: string): void; current(): string; domId(id: string): string; unlocked(id: string): boolean };
type Kept = { bookmarks: string[]; notes: Record<string, string> };

function make<K extends keyof HTMLElementTagNameMap>(tag: K, attributes: Record<string, string> = {},
    ...children: (Node | string)[]): HTMLElementTagNameMap[K] {
    const made = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) made.setAttribute(name, value);
    made.append(...children);
    return made;
}

function action(label: string, click: () => void) {
    const made = make('button', { type: 'button' }, label);
    made.addEventListener('click', click);
    return made;
}

// Every text a learner can read in a lesson, to search it.
function words(course: Course, page: CourseNode): string {
    const found: string[] = [page.title];
    const read = (value: unknown, key: string) => {
        if (typeof value === 'string') {
            if (!['correct', 'accepted', 'path', 'type', 'href', 'page', 'kind', 'feedbackCorrect', 'feedbackIncorrect'].includes(key))
                found.push(value);
        } else if (Array.isArray(value)) { if (key !== 'accepted') value.forEach(item => read(item, key)); }
        else if (value && typeof value === 'object') Object.entries(value).forEach(([name, inner]) => read(inner, name));
    };
    const walk = (node: CourseNode) => {
        found.push(node.title);
        if (node.activity) read(node.activity.data, '');
        course.children(node.id).forEach(walk);
    };
    course.children(page.id).forEach(walk);
    return found.join(' ').replace(/\s+/g, ' ');
}

export function learnerTools(course: Course, host: Host) {
    const storage = `enlight.tools.${course.source.courseId}`;
    let kept: Kept = { bookmarks: [], notes: {} };
    let lasting = true;
    try { kept = { ...kept, ...JSON.parse(localStorage.getItem(storage) ?? '{}') }; } catch { lasting = false; }
    const save = () => {
        try { localStorage.setItem(storage, JSON.stringify(kept)); lasting = true; } catch { lasting = false; }
    };

    const panel = make('section', { class: 'enl-tools', 'aria-label': say('Learner tools'), id: host.domId('tools') });
    panel.hidden = true;
    const results = make('ul', {});
    const search = make('input', { type: 'search', 'aria-label': say('Search the course'), placeholder: say('Search the course') });
    const marks = make('ul', {});
    const note = make('textarea', { rows: '4', 'aria-label': say('Your note on this lesson') });
    const about = make('p', { class: 'enl-hint' });
    const pageLink = (id: string, extra = '') => {
        const page = course.pages.find(p => p.id === id)!;
        const go = action(page.title, () => { if (host.unlocked(id)) { close(); host.go(id); } });
        return make('li', {}, go, ...extra ? [make('span', { class: 'enl-hint' }, ` ${extra}`)] : []);
    };
    search.addEventListener('input', () => {
        const wanted = search.value.trim().toLowerCase();
        results.replaceChildren(...wanted.length < 2 ? [] : course.pages.flatMap(page => {
            const text = words(course, page), at = text.toLowerCase().indexOf(wanted);
            return at < 0 ? [] : [pageLink(page.id, `…${text.slice(Math.max(0, at - 30), at + wanted.length + 30)}…`)];
        }));
    });
    const mark = action(say('Bookmark this lesson'), () => {
        const id = host.current();
        kept.bookmarks = kept.bookmarks.includes(id) ? kept.bookmarks.filter(b => b !== id) : [...kept.bookmarks, id];
        save();
        refresh();
    });
    note.addEventListener('input', () => { kept.notes[host.current()] = note.value; save(); });
    const toggle = action(say('Tools'), () => {
        panel.hidden = !panel.hidden;
        toggle.setAttribute('aria-expanded', String(!panel.hidden));
        if (!panel.hidden) { refresh(); search.focus(); }
    });
    toggle.className = 'enl-tools-toggle';
    toggle.hidden = true;
    toggle.setAttribute('aria-expanded', 'false');
    function close() {
        panel.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
    }
    function refresh() {
        const id = host.current();
        mark.textContent = kept.bookmarks.includes(id) ? say('Remove this bookmark') : say('Bookmark this lesson');
        marks.replaceChildren(...kept.bookmarks.filter(b => course.pages.some(p => p.id === b)).map(b => pageLink(b)));
        note.value = kept.notes[id] ?? '';
        about.textContent = lasting ? say('Bookmarks and notes stay in this browser. Your learning system does not receive them.')
            : say('This browser does not keep data here. Bookmarks and notes last until you close the page.');
    }
    panel.append(search, results, mark, marks, make('label', {}, say('Your note on this lesson'), note), about, action(say('Close tools'), () => { close(); toggle.focus(); }));
    return { button: toggle, panel };
}
