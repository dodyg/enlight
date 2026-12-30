// Draws the content that the author's Markdown means. The nodes are checked when the course is loaded, text is
// only ever set as text and no node becomes markup of the author's choosing. Keep in step with Markdown.cs.
import type { Data } from './contract.js';

export type MarkdownNode = {
    type: string; text?: string; href?: string; level?: number; checked?: boolean; children?: MarkdownNode[];
};

const types = new Set(['p', 'heading', 'quote', 'callout', 'ul', 'ol', 'li', 'hr', 'code', 'table', 'row', 'th', 'td',
    'dl', 'dt', 'dd', 'footnotes', 'footnote', 'text', 'br', 'em', 'strong', 'del', 'codeSpan', 'link', 'courseLink',
    'footnoteRef', 'image', 'componentRef']);
const callouts = new Set(['note', 'tip', 'important', 'warning', 'caution']);
const web = /^(https?:|mailto:)/i;
const identity = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/;

/** The nodes, or null when the value is not content that this player draws. */
export function readMarkdown(value: unknown, depth = 0): MarkdownNode[] | null {
    if (!Array.isArray(value) || depth > 64) return null;
    const made: MarkdownNode[] = [];
    for (const item of value as Data[]) {
        const { type, text, href, level, checked, children } = item ?? {};
        if (typeof type !== 'string' || !types.has(type)
            || text !== undefined && typeof text !== 'string'
            || level !== undefined && !Number.isInteger(level)
            || checked !== undefined && typeof checked !== 'boolean'
            || href !== undefined && typeof href !== 'string'
            || type === 'link' && !web.test(String(href))
            || (type === 'image' || type === 'componentRef') && !identity.test(String(href))) return null;
        const inner = children === undefined ? undefined : readMarkdown(children, depth + 1);
        if (inner === null) return null;
        made.push({ type, text, href, level, checked, children: inner } as MarkdownNode);
    }
    return made;
}

export type MarkdownOptions = {
    /** The heading element level that a first level Markdown heading takes. */
    heading: number;
    /** Keeps footnote targets apart from those of other components. */
    prefix: string;
    /** A button that goes to the lesson, or null when the course has no such lesson. */
    courseLink(target: string, label: (Node | string)[]): Node | null;
    /** The address of a picture the course holds, or null. */
    image(target: string): string | null;
    /** A button that goes to the activity, or null when the course has no such activity. */
    component(target: string): Node | null;
};

function make(tag: string, attributes: Record<string, string> = {}, ...children: (Node | string)[]): HTMLElement {
    const made = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) made.setAttribute(name, value);
    made.append(...children);
    return made;
}

export function drawMarkdown(nodes: MarkdownNode[], options: MarkdownOptions): Node[] {
    const all = (children: MarkdownNode[] = []): Node[] => children.map(draw);

    // A link to an element of this component. A fragment address would be read as the preview's theme.
    const jump = (id: string, label: string, name: string, own?: string) => {
        const link = make('a', { href: `#${id}`, 'aria-label': name, ...own ? { id: own } : {} }, label);
        link.addEventListener('click', event => {
            event.preventDefault();
            document.getElementById(id)?.focus();
        });
        return link;
    };

    function draw(node: MarkdownNode): Node {
        const { type, children } = node;
        switch (type) {
            case 'text': return document.createTextNode(node.text ?? '');
            case 'br': case 'hr': return make(type);
            case 'p': case 'dt': case 'dd': return make(type, { dir: 'auto' }, ...all(children));
            case 'em': case 'strong': case 'del': return make(type, {}, ...all(children));
            case 'codeSpan': return make('code', {}, node.text ?? '');
            case 'code': return make('pre', { tabindex: '0', dir: 'ltr' }, make('code', {}, node.text ?? ''));
            case 'heading': {
                const level = Math.min(6, options.heading + Math.max(0, (node.level ?? 1) - 1));
                return make(`h${level}`, { dir: 'auto' }, ...all(children));
            }
            case 'quote': return make('blockquote', {}, ...all(children));
            case 'callout': {
                const kind = callouts.has(node.text ?? '') ? node.text! : 'note';
                return make('div', { class: `enl-callout enl-callout-${kind}`, role: 'note' },
                    make('p', { class: 'enl-callout-label' }, kind[0]!.toUpperCase() + kind.slice(1)), ...all(children));
            }
            case 'ul': return make('ul', {}, ...all(children));
            case 'ol': return make('ol', node.level !== undefined ? { start: String(node.level) } : {}, ...all(children));
            case 'li': {
                if (node.checked === undefined) return make('li', { dir: 'auto' }, ...all(children));
                // Part of the text, not an activity: it cannot be ticked and nothing is recorded.
                const mark = make('span', { class: 'enl-task', role: 'img', 'aria-label': node.checked ? 'Done:' : 'To do:' },
                    node.checked ? '☑' : '☐');
                return make('li', { class: 'enl-task-item', dir: 'auto' }, mark, ' ', ...all(children));
            }
            case 'table': {
                const rows = children ?? [];
                const head = rows.filter(r => r.children?.every(c => c.type === 'th'));
                const body = rows.filter(r => !head.includes(r));
                // A wide table scrolls on its own, reachable by keyboard.
                return make('div', { class: 'enl-table', tabindex: '0', role: 'region', 'aria-label': 'Table' },
                    make('table', {}, make('thead', {}, ...all(head)), make('tbody', {}, ...all(body))));
            }
            case 'row': return make('tr', {}, ...all(children));
            case 'th': return make('th', { scope: 'col', dir: 'auto' }, ...all(children));
            case 'td': return make('td', { dir: 'auto' }, ...all(children));
            case 'dl': return make('dl', {}, ...all(children));
            case 'link':
                return make('a', { href: node.href!, target: '_blank', rel: 'noopener noreferrer' }, ...all(children));
            case 'courseLink': {
                const label = all(children);
                return options.courseLink(node.href ?? '', label) ?? make('span', {}, ...label);
            }
            case 'image': {
                const source = options.image(node.href ?? '');
                return source === null ? document.createTextNode(node.text ?? '')
                    : make('img', { class: 'enl-inline', src: source, alt: node.text ?? '' });
            }
            case 'componentRef': return options.component(node.href ?? '') ?? document.createTextNode('');
            case 'footnoteRef': {
                const n = node.level ?? 0;
                return make('sup', {}, jump(`${options.prefix}-note-${n}`, String(n), `Footnote ${n}`,
                    `${options.prefix}-ref-${n}`));
            }
            case 'footnotes':
                return make('section', { class: 'enl-footnotes', 'aria-label': 'Footnotes' },
                    make('ol', {}, ...all(children)));
            case 'footnote': {
                const n = node.level ?? 0;
                return make('li', { id: `${options.prefix}-note-${n}`, value: String(n), tabindex: '-1' }, ...all(children),
                    jump(`${options.prefix}-ref-${n}`, '↩', `Back to the text of footnote ${n}`));
            }
            default: return document.createTextNode('');
        }
    }
    return all(nodes);
}
