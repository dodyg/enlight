// What the contract's reader leaves to the player: module data, references and rules that must hold before a
// learner starts. A course that breaks one is refused whole, so a required activity is never silently dropped.
import type { Data, LearnerCourse } from './contract.js';
import { readMarkdown, type MarkdownNode } from './markdown.js';

export class CourseError extends Error {
    override name = 'CourseError';
}

export type CourseNode = LearnerCourse['nodes'][number];
export type CourseAsset = LearnerCourse['assets'][number];
export type Trigger = 'view' | 'acknowledge' | 'open' | 'ended' | 'submit' | 'completed';

export type Section = { title: string; body: string };
export type Cue = {
    at: number; kind: 'question' | 'note' | 'link'; title: string; text: string;
    choices: string[]; correct: number[]; page: string;
};
const interactionForms = ['comparison', 'resources', 'checklist', 'reveal', 'diagram', 'zones', 'sequence', 'chart'] as const;
export type Interaction = {
    kind: 'interaction'; form: typeof interactionForms[number];
    sections: { title: string; body: MarkdownNode[]; asset?: CourseAsset; alt: string; zone: string; targets: number[]; value: number }[];
};
export type Module =
    | Interaction
    | { kind: 'text'; text: string; summary: string; detail: string }
    /** Text written in Markdown, as content to draw. */
    | { kind: 'formatted'; summary: string; body: MarkdownNode[]; detail: MarkdownNode[] }
    | { kind: 'accordion'; sections: Section[] }
    | { kind: 'tabs'; sections: Section[] }
    | { kind: 'timeline' | 'process' | 'glossary'; sections: Section[] }
    | { kind: 'scenario'; intro: string; steps: { name: string; text: string; choices: { label: string; to: number }[] }[] }
    | { kind: 'flashcards'; sections: Section[] }
    | { kind: 'carousel'; sections: (Section & { picture: CourseAsset | null; alt: string })[] }
    /** Places on an image. Also a list of sections, so that nothing depends on seeing the picture. */
    | { kind: 'hotspots'; alt: string; caption: string; asset: CourseAsset; sections: (Section & { x: number; y: number })[] }
    | { kind: 'image'; alt: string; decorative: boolean; caption: string; asset: CourseAsset }
    | { kind: 'audio' | 'video'; caption: string; transcript: string; asset: CourseAsset; captions: CourseAsset | null; poster?: CourseAsset | null }
    /** A video that stops at set moments. Its questions are practice. */
    | { kind: 'interactive'; caption: string; transcript: string; asset: CourseAsset; captions: CourseAsset | null; poster: CourseAsset | null; cues: Cue[] }
    /** Another module's activity, drawn by its own code in an isolated frame. */
    | { kind: 'component'; moduleId: string; data: Data }
    /** Anything that is answered and can be graded. `form` says how. */
    | ({ kind: 'question'; form: Form; multiple: boolean; question: string; choices: string[]; correct: number[];
        feedbackCorrect: string; feedbackIncorrect: string; hint: string } & Exercise)
    /** Rated statements. Nothing is right, and nothing is scored. */
    | { kind: 'survey'; question: string; choices: string[]; options: string[] };

export type Form = 'choice' | 'text' | 'number' | 'blanks' | 'assign' | 'order' | 'pin';
export type Exercise = {
    options: string[]; accepted: string[][]; parts: string[]; value: number; tolerance: number; exactCase: boolean;
    alt: string; places: { title: string; x: number; y: number }[]; asset: CourseAsset | null;
};
const noExercise: Exercise = {
    options: [], accepted: [], parts: [], value: 0, tolerance: 0, exactCase: false, alt: '', places: [], asset: null,
};
const forms: Record<string, Form> = {
    'org.enlight.short-answer': 'text', 'org.enlight.numeric': 'number', 'org.enlight.blanks': 'blanks',
    'org.enlight.categorize': 'assign', 'org.enlight.matching': 'assign', 'org.enlight.ordering': 'order',
    'org.enlight.image-question': 'pin',
};

export type Activity = {
    id: string; node: CourseNode; pageId: string; required: boolean; trigger: Trigger; graded: boolean; module: Module;
};

export type Course = {
    source: LearnerCourse;
    pages: CourseNode[];
    node(id: string): CourseNode | undefined;
    children(id: string): CourseNode[];
    activity(id: string): Activity | undefined;
    activities: Activity[];
    /** The activities completion waits for. */
    required: Activity[];
    /** Graded questions in assessment order, empty for an ungraded course. */
    questions: Activity[];
    /** Whether every prerequisite of the node and of its ancestors is met. */
    unlocked(id: string, done: ReadonlySet<string>): boolean;
    /** Whether every required activity at or below the node is done. */
    satisfied(id: string, done: ReadonlySet<string>): boolean;
};

const triggers: Record<Module['kind'], readonly Trigger[]> = {
    text: ['view', 'acknowledge', 'open'],
    formatted: ['view', 'acknowledge', 'open'],
    accordion: ['view', 'acknowledge', 'open'],
    tabs: ['view', 'acknowledge', 'open'],
    timeline: ['view', 'acknowledge'],
    process: ['view', 'acknowledge', 'open'],
    glossary: ['view', 'acknowledge'],
    interaction: ['view', 'acknowledge', 'completed'],
    carousel: ['view', 'acknowledge', 'open'],
    scenario: ['view', 'acknowledge', 'completed'],
    flashcards: ['view', 'acknowledge', 'completed'],
    hotspots: ['view', 'acknowledge', 'open'],
    image: ['view', 'acknowledge'],
    audio: ['view', 'acknowledge', 'ended'],
    video: ['view', 'acknowledge', 'ended'],
    question: ['submit'],
    survey: ['submit'],
    interactive: ['view', 'acknowledge', 'ended', 'completed'],
    component: ['view', 'acknowledge', 'completed'],
};

function refuse(why: string): never {
    throw new CourseError(why);
}
const string = (data: Data, name: string): string =>
    typeof data[name] === 'string' ? data[name] : refuse(`Activity data needs the text "${name}".`);

function readModule(node: CourseNode, assets: Map<string, CourseAsset>, components: Pick<ReadonlySet<string>, 'has'>): Module {
    const { moduleId, schemaVersion, data } = node.activity!;
    const formatted = moduleId === 'org.enlight.text' && schemaVersion === 2;
    if (schemaVersion !== 1 && !formatted) refuse(`"${node.title}" uses a newer version of ${moduleId}.`);
    const owned = node.assetIds.map(id => assets.get(id) ?? refuse(`"${node.title}" names a missing file.`));
    const media = (type: string) => owned.find(a => a.mediaType.startsWith(type))
        ?? refuse(`"${node.title}" has no ${type.slice(0, -1)} file.`);
    const form = interactionForms.find(f => moduleId === 'org.enlight.' + f);
    if (form) {
        const entries = data['sections'];
        const invalid = () => refuse(`"${node.title}" has incomplete ${form} items.`);
        if (!Array.isArray(entries) || !entries.length || entries.length > 30 ||
            (form === 'comparison' && entries.length !== 2) || (form === 'sequence' && entries.length < 2)) return invalid();
        const titles = entries.map(entry => string(entry ?? {}, 'title').trim());
        if (titles.some(t => !t) || form === 'diagram' && new Set(titles).size !== entries.length) return invalid();
        const sections = entries.map((item: Data, index) => {
            const title = titles[index], body = readMarkdown(item.body) ?? invalid();
            const alt = typeof item.alt === 'string' ? item.alt.trim() : '';
            const zone = typeof item.zone === 'string' ? item.zone.trim() : '';
            const value = typeof item.value === 'string' && item.value.trim() ? Number(item.value) : NaN;
            const targets = typeof item.connections === 'string' ? item.connections.split('\n').map(t => t.trim())
                .filter(Boolean).map(t => titles.indexOf(t)) : [];
            let asset: CourseAsset | undefined;
            if (form === 'comparison' || form === 'sequence') {
                asset = owned.find(a => a.id === item.picture && a.mediaType.startsWith('image/'));
                if (!asset || !alt) return invalid();
            }
            if (form === 'resources') {
                asset = owned.find(a => a.id === item.attachment);
                if (!asset || !/\.(pdf|txt|docx|xlsx|pptx)$/.test(asset.path)) return invalid();
            }
            if (form === 'diagram' && targets.some(i => i < 0 || i === index)
                || form === 'chart' && !Number.isFinite(value) || form === 'zones' && !zone
                || form === 'reveal' && !body.length) return invalid();
            return { title, body, asset, alt, zone, targets: [...new Set(targets)], value };
        });
        if (form === 'diagram' && sections.every(s => !s.targets.length)
            || form === 'zones' && new Set(sections.map(s => s.zone)).size < 2) return invalid();
        return { kind: 'interaction', form, sections };
    }
    switch (moduleId) {
        case 'org.enlight.text': {
            if (!formatted)
                return { kind: 'text', text: string(data, 'text'), summary: string(data, 'summary'), detail: string(data, 'detail') };
            const content = (name: string) =>
                readMarkdown(data[name]) ?? refuse(`"${node.title}" has content that this player cannot draw.`);
            return { kind: 'formatted', summary: string(data, 'summary'), body: content('body'), detail: content('detail') };
        }
        case 'org.enlight.flashcards': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length || sections.length > 100) refuse(`"${node.title}" has no cards.`);
            return {
                kind: 'flashcards',
                sections: sections.map(s => ({ title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body') })),
            };
        }
        case 'org.enlight.tabs': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length) refuse(`"${node.title}" has no tabs.`);
            return {
                kind: 'tabs',
                sections: sections.map(s => ({ title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body') })),
            };
        }
        case 'org.enlight.scenario': {
            const steps = data['steps'];
            const broken = () => refuse(`"${node.title}" has a scenario that this player cannot show.`);
            if (!Array.isArray(steps) || !steps.length || steps.length > 50) broken();
            const read = (steps as Data[]).map(s => {
                const choices = s?.['choices'];
                if (!Array.isArray(choices) || choices.length > 8) broken();
                return {
                    name: string(s, 'name'), text: string(s, 'text'),
                    choices: (choices as Data[]).map(c => {
                        const to = c?.['to'];
                        if (!Number.isInteger(to) || (to as number) < 0 || (to as number) >= (steps as unknown[]).length) broken();
                        return { label: string(c, 'label'), to: to as number };
                    }),
                };
            });
            return { kind: 'scenario', intro: string(data, 'intro'), steps: read };
        }
        case 'org.enlight.timeline':
        case 'org.enlight.process':
        case 'org.enlight.glossary': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length || sections.length > 30) refuse(`"${node.title}" has no parts.`);
            return {
                kind: moduleId.slice('org.enlight.'.length) as 'timeline' | 'process' | 'glossary',
                sections: sections.map(s => ({ title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body') })),
            };
        }
        case 'org.enlight.carousel': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length || sections.length > 30) refuse(`"${node.title}" has no items.`);
            return {
                kind: 'carousel',
                sections: sections.map(s => {
                    const { picture, alt } = (s ?? {}) as Data;
                    const held = picture === undefined ? null : owned.find(a => a.id === picture && a.mediaType.startsWith('image/'))
                        ?? refuse(`"${node.title}" is missing a picture.`);
                    return {
                        title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body'), picture: held,
                        alt: typeof alt === 'string' ? alt : '',
                    };
                }),
            };
        }
        case 'org.enlight.accordion': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length) refuse(`"${node.title}" has no sections.`);
            return {
                kind: 'accordion',
                sections: sections.map(s => ({ title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body') })),
            };
        }
        case 'org.enlight.hotspots': {
            const sections = data['sections'];
            if (!Array.isArray(sections) || !sections.length || sections.length > 30) refuse(`"${node.title}" has no places.`);
            const at = (spot: Data, name: string): number => {
                const value = spot[name];
                return typeof value === 'number' && value >= 0 && value <= 100 ? value
                    : refuse(`"${node.title}" has a place outside its image.`);
            };
            const alt = string(data, 'alt');
            if (!alt.trim()) refuse(`"${node.title}" needs alternative text.`);
            return {
                kind: 'hotspots', alt, caption: string(data, 'caption'), asset: media('image/'),
                sections: sections.map(s => ({
                    title: string(s ?? {}, 'title'), body: string(s ?? {}, 'body'), x: at(s ?? {}, 'x'), y: at(s ?? {}, 'y'),
                })),
            };
        }
        case 'org.enlight.interactive-video': {
            const cues = data['cues'];
            if (!Array.isArray(cues) || cues.length > 30) refuse(`"${node.title}" has too many stops.`);
            return {
                kind: 'interactive', caption: string(data, 'caption'), transcript: string(data, 'transcript'),
                asset: media('video/'), captions: owned.find(a => a.mediaType === 'text/vtt') ?? null,
                poster: owned.find(a => a.mediaType.startsWith('image/')) ?? null,
                cues: (cues as Data[]).map(c => {
                    const { at, kind, choices, correct } = c ?? {};
                    if (typeof at !== 'number' || at < 0 || kind !== 'question' && kind !== 'note' && kind !== 'link'
                        || !Array.isArray(choices) || !choices.every(x => typeof x === 'string')
                        || !Array.isArray(correct) || !correct.every(i => Number.isInteger(i) && i >= 0 && i < choices.length)
                        || kind === 'question' && (choices.length < 2 || !correct.length))
                        refuse(`"${node.title}" has a stop that this player cannot show.`);
                    return {
                        at, kind, title: string(c, 'title'), text: string(c, 'text'), choices, correct,
                        page: string(c, 'page'),
                    } as Cue;
                }).sort((a, b) => a.at - b.at),
            };
        }
        case 'org.enlight.image': {
            const decorative = data['decorative'] === true;
            const alt = string(data, 'alt');
            if (!decorative && !alt.trim()) refuse(`"${node.title}" needs alternative text.`);
            return { kind: 'image', alt: decorative ? '' : alt, decorative, caption: string(data, 'caption'), asset: media('image/') };
        }
        case 'org.enlight.audio':
        case 'org.enlight.video': {
            const kind = moduleId === 'org.enlight.audio' ? 'audio' : 'video';
            return {
                kind, caption: string(data, 'caption'), transcript: string(data, 'transcript'), asset: media(`${kind}/`),
                captions: owned.find(a => a.mediaType === 'text/vtt') ?? null,
                poster: owned.find(a => a.mediaType.startsWith('image/')) ?? null,
            };
        }
        // One activity type per module: single choice and multiple response differ only by module ID.
        case 'org.enlight.quiz':
        case 'org.enlight.multiple-response': {
            const multiple = moduleId === 'org.enlight.multiple-response';
            const choices = data['choices'], correct = data['correct'];
            if (!Array.isArray(choices) || choices.length < 2 || !choices.every(c => typeof c === 'string'))
                refuse(`"${node.title}" needs at least two choices.`);
            if (!Array.isArray(correct) || !correct.length || new Set(correct).size !== correct.length
                || !correct.every(i => Number.isInteger(i) && i >= 0 && i < choices.length)
                || !multiple && correct.length !== 1)
                refuse(`"${node.title}" has an invalid answer key.`);
            const extra = (name: string) => data[name] === undefined ? '' : string(data, name);
            return {
                ...noExercise, hint: data['hint'] === undefined ? '' : string(data, 'hint'), kind: 'question', form: 'choice', multiple, question: string(data, 'question'), choices, correct,
                feedbackCorrect: extra('feedbackCorrect'), feedbackIncorrect: extra('feedbackIncorrect'),
            };
        }
        case 'org.enlight.survey':
        case 'org.enlight.short-answer':
        case 'org.enlight.numeric':
        case 'org.enlight.blanks':
        case 'org.enlight.categorize':
        case 'org.enlight.matching':
        case 'org.enlight.ordering':
        case 'org.enlight.image-question': {
            const broken = () => refuse(`"${node.title}" has a question that this player cannot show.`);
            const list = <T>(name: string, fits: (item: unknown) => item is T): T[] => {
                const value = data[name];
                return Array.isArray(value) && value.length <= 20 && value.every(fits) ? value : broken();
            };
            const text = (x: unknown): x is string => typeof x === 'string';
            const whole = (x: unknown): x is number => Number.isInteger(x);
            const choices = list('choices', text), options = list('options', text);
            if (moduleId === 'org.enlight.survey') {
                if (!choices.length || options.length < 2) broken();
                return { kind: 'survey', question: string(data, 'question'), choices, options };
            }
            const form = forms[moduleId]!;
            const correct = list('correct', whole), parts = list('parts', text);
            const accepted = list('accepted', (x): x is string[] => Array.isArray(x) && x.every(text));
            const places = list('places', (x): x is { title: string; x: number; y: number } => {
                const p = x as { title?: unknown; x?: unknown; y?: unknown };
                return typeof p?.title === 'string' && typeof p.x === 'number' && typeof p.y === 'number';
            });
            if (form === 'text' && accepted.length !== 1 || form === 'blanks' && (!accepted.length || parts.length !== accepted.length + 1)
                || form === 'assign' && (correct.length !== choices.length || !choices.length
                    || !correct.every(i => i >= 0 && i < options.length))
                || form === 'order' && (correct.length !== choices.length || choices.length < 2
                    || new Set(correct).size !== choices.length || !correct.every(i => i >= 0 && i < choices.length))
                || form === 'pin' && (correct.length !== 1 || !places[correct[0]!])) broken();
            const number = (name: string) => typeof data[name] === 'number' ? data[name] : broken();
            const extra = (name: string) => data[name] === undefined ? '' : string(data, name);
            return {
                hint: extra('hint'), kind: 'question', form, multiple: false, question: string(data, 'question'), choices, options, correct,
                accepted, parts, places, value: number('value'), tolerance: number('tolerance'),
                exactCase: data['exactCase'] === true, alt: extra('alt'),
                asset: form === 'pin' ? media('image/') : null,
                feedbackCorrect: extra('feedbackCorrect'), feedbackIncorrect: extra('feedbackIncorrect'),
            };
        }
        default:
            if (components.has(moduleId)) return { kind: 'component', moduleId, data };
            return refuse(`"${node.title}" needs ${moduleId}, which this player does not have.`);
    }
}

export function loadCourse(source: LearnerCourse, components: Pick<ReadonlySet<string>, 'has'> = new Set()): Course {
    const nodes = new Map(source.nodes.map(n => [n.id, n]));
    const assets = new Map(source.assets.map(a => [a.id, a]));
    if (nodes.size !== source.nodes.length || nodes.has(source.courseId)) refuse('Node IDs are not unique.');

    const childMap = new Map<string, CourseNode[]>();
    for (const node of source.nodes) {
        const siblings = childMap.get(node.parentId);
        if (siblings) siblings.push(node); else childMap.set(node.parentId, [node]);
    }
    for (const siblings of childMap.values())
        if (siblings.every(n => n.kind === 'component')) siblings.sort((a, b) => a.readingOrder - b.readingOrder);
    const children = (id: string) => childMap.get(id) ?? [];

    const parents: Record<CourseNode['kind'], readonly string[]> = {
        group: ['course', 'group'], page: ['course', 'group'], article: ['page'], block: ['article'], component: ['block'],
    };
    const pages: CourseNode[] = [];
    const activities: Activity[] = [];
    const questionIds = source.assessment?.questions ?? [];
    let reached = 0;
    const walk = (parent: string, parentKind: string, pageId: string) => {
        for (const node of children(parent)) {
            reached++;
            if (!parents[node.kind].includes(parentKind)) refuse(`"${node.title}" is in the wrong place.`);
            if ((node.kind === 'component') !== (node.activity !== null)) refuse(`"${node.title}" has the wrong content.`);
            if (node.prerequisites.some(id => !nodes.has(id))) refuse(`"${node.title}" has a missing prerequisite.`);
            const page = node.kind === 'page' ? node.id : pageId;
            if (node.kind === 'page') pages.push(node);
            if (node.activity) {
                const module = readModule(node, assets, components);
                const trigger = node.activity.trigger as Trigger;
                if (!triggers[module.kind].includes(trigger))
                    refuse(`"${node.title}" cannot be completed by "${trigger}".`);
                if ((module.kind === 'text' || module.kind === 'formatted') && trigger === 'open' && !module.summary) refuse(`"${node.title}" has nothing to open.`);
                if (module.kind === 'survey' && questionIds.includes(node.id)) refuse(`"${node.title}" is a survey and cannot be graded.`);
                activities.push({
                    id: node.id, node, pageId: page, required: node.activity.required, trigger,
                    graded: questionIds.includes(node.id), module,
                });
            }
            walk(node.id, node.kind, page);
        }
    };
    walk(source.courseId, 'course', '');
    if (reached !== nodes.size) refuse('Part of the course is not attached to it.');
    if (!pages.length) refuse('The course has no pages.');

    const byId = new Map(activities.map(a => [a.id, a]));
    let questions: Activity[] = [];
    if (source.assessment) {
        const { passPercent, maxSubmissions } = source.assessment;
        questions = questionIds.map(id => byId.get(id) ?? refuse('The assessment names a missing question.'));
        if (!questions.length || new Set(questionIds).size !== questionIds.length
            || questions.some(q => q.module.kind !== 'question'))
            refuse('The assessment needs distinct questions.');
        if (passPercent < 0 || passPercent > 100 || maxSubmissions < 1 || maxSubmissions > 5)
            refuse('The pass mark or attempt limit is out of range.');
        const banked = (source.assessment.draws ?? []).flatMap(d => d.questions);
        if (new Set(banked).size !== banked.length || banked.some(id => !questionIds.includes(id))
            || (source.assessment.draws ?? []).some(d => d.count < 1 || d.count > d.questions.length))
            refuse('A question bank cannot fill its draw.');
    }
    const required = activities.filter(a => a.required || a.graded);

    const within = (id: string, activity: Activity) => {
        for (let node: CourseNode | undefined = activity.node; node; node = nodes.get(node.parentId))
            if (node.id === id) return true;
        return false;
    };
    const below = new Map<string, Activity[]>();
    const satisfied = (id: string, done: ReadonlySet<string>) => {
        let inside = below.get(id);
        if (!inside) below.set(id, inside = required.filter(a => within(id, a)));
        return inside.every(a => done.has(a.id));
    };
    const unlocked = (id: string, done: ReadonlySet<string>) => {
        for (let node = nodes.get(id); node; node = nodes.get(node.parentId))
            if (!node.prerequisites.every(p => satisfied(p, done))) return false;
        return true;
    };

    // Complete everything that can be reached, in any order. What is left can never be unlocked.
    const done = new Set<string>();
    for (let before = -1; before < done.size;) {
        before = done.size;
        for (const activity of required) if (unlocked(activity.id, done)) done.add(activity.id);
    }
    if (done.size < required.length) refuse('A required activity can never be unlocked.');
    // The assessment is submitted whole, so no graded question may wait for another one.
    const beforeSubmit = new Set(required.filter(a => !a.graded).map(a => a.id));
    if (questions.some(q => !unlocked(q.id, beforeSubmit))) refuse('A graded question waits for the assessment itself.');

    return {
        source, pages, activities, required, questions, children, unlocked, satisfied,
        node: id => nodes.get(id), activity: id => byId.get(id),
    };
}
