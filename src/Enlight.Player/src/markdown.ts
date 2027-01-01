// Draws the content that the author's Markdown means. The nodes are checked when the course is loaded, text is
// only ever set as text and no node becomes markup of the author's choosing. Keep in step with Markdown.cs.
import type { Data } from './contract.js';
import { say, type Phrase } from './words.js';

export type MarkdownNode = {
    type: string; text?: string; href?: string; level?: number; checked?: boolean; children?: MarkdownNode[];
    language?: string;
};

const types = new Set(['p', 'heading', 'quote', 'callout', 'ul', 'ol', 'li', 'hr', 'code', 'table', 'row', 'th', 'td',
    'dl', 'dt', 'dd', 'footnotes', 'footnote', 'text', 'br', 'em', 'strong', 'del', 'codeSpan', 'link', 'courseLink',
    'footnoteRef', 'image', 'componentRef']);
// Highlighting marks comments, strings, numbers and keywords. It only adds colour: the text is unchanged, and
// code in a language that is not listed is shown plain.
type Grammar = { words: string; comment: string; anyCase?: boolean };
const slashes = String.raw`\/\/[^\n]*|\/\*[\s\S]*?(?:\*\/|$)`, hash = String.raw`#[^\n]*`;
const script: Grammar = { comment: slashes, words: 'async await break case catch class const continue default delete '
    + 'do else export extends false finally for from function if import in instanceof interface let new null of '
    + 'return static super switch this throw true try type typeof undefined var void while yield' };
const csharp: Grammar = { comment: slashes, words: 'abstract async await bool break byte case catch char class const '
    + 'continue decimal default do double else enum false final finally float for foreach if implements import in int '
    + 'interface internal long namespace new null override package private protected public readonly record return '
    + 'sealed short static string struct switch this throw true try using var virtual void while' };
const python: Grammar = { comment: hash, words: 'False None True and as assert async await break class continue def '
    + 'del elif else except finally for from global if import in is lambda not or pass raise return try while with yield' };
const shell: Grammar = { comment: hash, words: 'case do done elif else esac exit export fi for function if in local '
    + 'return then while param foreach' };
const sql: Grammar = { comment: String.raw`--[^\n]*|\/\*[\s\S]*?(?:\*\/|$)`, anyCase: true, words: 'and as asc between '
    + 'by create delete desc distinct drop from group having in inner insert into is join left like limit not null '
    + 'on or order outer primary key right select set table union update values where' };
const grammars: Record<string, Grammar> = {
    js: script, javascript: script, ts: script, typescript: script, json: script,
    cs: csharp, csharp, 'c#': csharp, java: csharp, c: csharp, cpp: csharp, 'c++': csharp,
    py: python, python, sh: shell, bash: shell, shell, powershell: shell, ps1: shell, sql,
};

export function highlight(source: string, language?: string): [kind: string, text: string][] {
    const grammar = language && Object.hasOwn(grammars, language) ? grammars[language]! : null;
    if (!grammar) return [['', source]];
    const words = new Set(grammar.words.split(' '));
    // Strings end at their line, so that a stray apostrophe colours no more than one.
    const tokens = new RegExp(`(${grammar.comment})|("(?:\\\\.|[^"\\\\\n])*"|'(?:\\\\.|[^'\\\\\n])*'|\`(?:\\\\.|[^\`\\\\])*\`)`
        + `|(\\b\\d+(?:\\.\\d+)?\\b)|([A-Za-z_]\\w*)`, 'g');
    const made: [string, string][] = [];
    let last = 0;
    for (const match of source.matchAll(tokens)) {
        const [text, comment, string, number, word] = match;
        const kind = comment ? 'comment' : string ? 'string' : number ? 'number'
            : words.has(grammar.anyCase ? word!.toLowerCase() : word!) ? 'keyword' : '';
        if (!kind) continue;
        if (match.index > last) made.push(['', source.slice(last, match.index)]);
        made.push([kind, text]);
        last = match.index + text.length;
    }
    if (last < source.length) made.push(['', source.slice(last)]);
    return made;
}

const callouts = new Map<string, Phrase>([['note', 'Note'], ['tip', 'Tip'], ['important', 'Important'], ['warning', 'Warning'],
    ['caution', 'Caution']]);
const web = /^(https?:|mailto:)/i;
const identity = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/;

/** The nodes, or null when the value is not content that this player draws. */
export function readMarkdown(value: unknown, depth = 0): MarkdownNode[] | null {
    if (!Array.isArray(value) || depth > 64) return null;
    const made: MarkdownNode[] = [];
    for (const item of value as Data[]) {
        const { type, text, href, level, checked, children, language } = item ?? {};
        if (typeof type !== 'string' || !types.has(type)
            || text !== undefined && typeof text !== 'string'
            || level !== undefined && !Number.isInteger(level)
            || checked !== undefined && typeof checked !== 'boolean'
            || href !== undefined && typeof href !== 'string'
            || language !== undefined && typeof language !== 'string'
            || type === 'link' && !web.test(String(href))
            || (type === 'image' || type === 'componentRef') && !identity.test(String(href))) return null;
        const inner = children === undefined ? undefined : readMarkdown(children, depth + 1);
        if (inner === null) return null;
        made.push({ type, text, href, level, checked, children: inner, language } as MarkdownNode);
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
            case 'code': return make('pre', { tabindex: '0', dir: 'ltr' },
                make('code', {}, ...highlight(node.text ?? '', node.language).map(([kind, part]) =>
                    kind ? make('span', { class: `enl-tok-${kind}` }, part) : document.createTextNode(part))));
            case 'heading': {
                const level = Math.min(6, options.heading + Math.max(0, (node.level ?? 1) - 1));
                return make(`h${level}`, { dir: 'auto' }, ...all(children));
            }
            case 'quote': return make('blockquote', {}, ...all(children));
            case 'callout': {
                const kind = callouts.has(node.text ?? '') ? node.text! : 'note';
                return make('div', { class: `enl-callout enl-callout-${kind}`, role: 'note' },
                    make('p', { class: 'enl-callout-label' }, say(callouts.get(kind)!)), ...all(children));
            }
            case 'ul': return make('ul', {}, ...all(children));
            case 'ol': return make('ol', node.level !== undefined ? { start: String(node.level) } : {}, ...all(children));
            case 'li': {
                if (node.checked === undefined) return make('li', { dir: 'auto' }, ...all(children));
                // Part of the text, not an activity: it cannot be ticked and nothing is recorded.
                const mark = make('span', { class: 'enl-task', role: 'img', 'aria-label': say(node.checked ? 'Done:' : 'To do:') },
                    node.checked ? '☑' : '☐');
                return make('li', { class: 'enl-task-item', dir: 'auto' }, mark, ' ', ...all(children));
            }
            case 'table': {
                const rows = children ?? [];
                const head = rows.filter(r => r.children?.every(c => c.type === 'th'));
                const body = rows.filter(r => !head.includes(r));
                // A wide table scrolls on its own, reachable by keyboard.
                return make('div', { class: 'enl-table', tabindex: '0', role: 'region', 'aria-label': say('Table') },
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
                return make('sup', {}, jump(`${options.prefix}-note-${n}`, String(n), say('Footnote {0}', n),
                    `${options.prefix}-ref-${n}`));
            }
            case 'footnotes':
                return make('section', { class: 'enl-footnotes', 'aria-label': say('Footnotes') },
                    make('ol', {}, ...all(children)));
            case 'footnote': {
                const n = node.level ?? 0;
                return make('li', { id: `${options.prefix}-note-${n}`, value: String(n), tabindex: '-1' }, ...all(children),
                    jump(`${options.prefix}-ref-${n}`, '↩', say('Back to the text of footnote {0}', n)));
            }
            default: return document.createTextNode('');
        }
    }
    return all(nodes);
}
