// Delivery to a learning record store: what xAPI 1.0.3 and cmi5 share. The launch names the store, who the learner
// is and the registration. The attempt is kept as a state document, and each statement has one ID however often it
// is sent, so that a retry never records it twice.
import { loadComponents, type Components } from '../components.js';
import { parse, type LearnerCourse, type LearnerEvent, type SessionState } from '../contract.js';
import { createPlayer, type Player } from '../player.js';
import { themeFrom } from '../theme.js';
import { say } from '../words.js';
import { decode, encode } from './codec.js';

export type Launch = {
    endpoint: string; authorization: string; actor: unknown; registration: string; activityId: string;
    /** Present for cmi5: what the learning system decided about this launch. */
    cmi5?: { context: Context; mode: string; mastery?: number; returnURL?: string };
};
type Context = { registration?: string; extensions?: Record<string, unknown>;
    contextActivities?: Record<string, unknown[]>; [name: string]: unknown };
type Statement = Record<string, unknown> & { id: string };
/** What this registration has already been told, so that a resumed attempt does not tell it again. */
type Told = { initialized: boolean; completed: boolean; passed: boolean; failed: number };

const verbs = 'http://adlnet.gov/expapi/verbs/';
const cmi5Category = 'https://w3id.org/xapi/cmi5/context/categories/';
const builtIn = new Set(['text', 'formatted', 'quiz', 'multiple-response', 'accordion', 'tabs', 'flashcards', 'image', 'audio', 'video', 'hotspots', 'interactive-video']
    .map(name => `org.enlight.${name}`));

// A version 4 UUID. crypto.randomUUID needs a secure page, which a course on a test server is not.
export function uuid(): string {
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = bytes[6]! & 15 | 64;
    bytes[8] = bytes[8]! & 63 | 128;
    const hex = [...bytes].map(b => b.toString(16).padStart(2, '0')).join('');
    return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

/** A call of the store. The endpoint is where the launch said, and nowhere else. */
export function caller(endpoint: string, authorization: string) {
    const base = endpoint.endsWith('/') ? endpoint : `${endpoint}/`;
    return (method: string, resource: string, query: Record<string, string>, body?: string,
        type = 'application/json', closing = false) => fetch(`${base}${resource}?${new URLSearchParams(query)}`, {
        method, keepalive: closing, ...body !== undefined && { body },
        headers: { Authorization: authorization, 'X-Experience-API-Version': '1.0.3',
            ...body !== undefined && { 'Content-Type': type } },
    });
}

export function deliver(launch: () => Promise<Launch>) {
    const root = document.getElementById('root')!;
    const bar = document.getElementById('tracking')!;
    const status = document.getElementById('saved')!;
    const problem = document.getElementById('problem')!;
    const log = document.getElementById('diagnostics')!;
    const leave = document.getElementById('leave') as HTMLButtonElement;
    leave.textContent = say('Save and exit');
    document.querySelector('#tracking summary')!.textContent = say('Tracking messages');

    let session: Launch;
    let call: ReturnType<typeof caller>;
    let player: Player | null = null;
    let course: LearnerCourse;
    let state: SessionState | null = null;
    let told: Told = { initialized: false, completed: false, passed: false, failed: 0 };
    let readOnly = false;
    let dirty = false;
    let ended = false;
    let reporting = false;
    const began = Date.now();
    // Statements not yet accepted, in the order they happened.
    const waiting: Statement[] = [];
    let sending: Promise<boolean> = Promise.resolve(true);

    function record(operation: string, code: string) {
        const line = document.createElement('li');
        line.textContent = `${operation}: ${code}`;
        log.append(line);
    }

    function alertWith(message: string, ...actions: [string, () => void][]) {
        const text = document.createElement('p');
        text.textContent = message;
        problem.replaceChildren(text, ...actions.map(([label, run]) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = label;
            button.addEventListener('click', run);
            return button;
        }));
        problem.hidden = false;
    }

    const about = () => ({ activityId: session.activityId, agent: JSON.stringify(session.actor),
        registration: session.registration });
    const duration = () => `PT${((Date.now() - began) / 1000).toFixed(2)}S`;

    /** @param kind "defined" for the statements cmi5 names, and "moveon" for those that satisfy a unit. */
    function statement(verb: string, extra: Record<string, unknown> = {}, kind: '' | 'defined' | 'moveon' = '',
        object: unknown = { objectType: 'Activity', id: session.activityId }): Statement {
        const template = session.cmi5?.context ?? {};
        const categories = kind === '' ? []
            : [{ id: `${cmi5Category}cmi5` }, ...kind === 'moveon' ? [{ id: `${cmi5Category}moveon` }] : []];
        const activities = { ...template.contextActivities };
        if (categories.length) activities['category'] = [...activities['category'] ?? [], ...categories];
        const mastery = session.cmi5?.mastery;
        const result = extra['result'];
        return {
            id: uuid(), actor: session.actor, verb: { id: verbs + verb, display: { 'en-US': verb } }, object,
            timestamp: new Date().toISOString(),
            ...result !== undefined && { result },
            context: {
                ...template, registration: session.registration,
                ...Object.keys(activities).length > 0 && { contextActivities: activities },
                ...mastery !== undefined && (verb === 'passed' || verb === 'failed') && { extensions: {
                    ...template.extensions, 'https://w3id.org/xapi/cmi5/context/extensions/masteryscore': mastery } },
            },
        };
    }

    // One at a time and in order; what the store refused stays first in the queue with the same ID.
    function send(): Promise<boolean> {
        sending = sending.then(async () => {
            while (waiting.length) {
                const next = waiting[0]!;
                try {
                    const answer = await call('PUT', 'statements', { statementId: next.id }, JSON.stringify(next));
                    // 409 says that the store has a statement of this ID already.
                    if (!answer.ok && answer.status !== 409) { record('statement', String(answer.status)); return false; }
                } catch {
                    record('statement', 'not reached');
                    return false;
                }
                waiting.shift();
            }
            return true;
        });
        return sending;
    }

    async function keep(stateId: string, text: string, closing = false): Promise<boolean> {
        try {
            const answer = await call('PUT', 'activities/state', { ...about(), stateId }, text, 'application/json', closing);
            if (!answer.ok) record(stateId, String(answer.status));
            return answer.ok;
        } catch {
            record(stateId, 'not reached');
            return false;
        }
    }

    // What the attempt newly says of itself becomes statements, once.
    function outcomes(s: SessionState) {
        if (readOnly || session.cmi5 && session.cmi5.mode !== 'Normal') return;
        const scaled = s.bestPercent === null ? null : Math.floor(s.bestPercent * 100) / 10_000;
        const score = scaled === null ? {} : { score: { scaled } };
        if (s.completion === 'completed' && !told.completed) {
            told.completed = true;
            waiting.push(statement('completed', { result: { completion: true, duration: duration() } }, 'moveon'));
        }
        if (s.completion !== 'completed' || told.passed) return;
        if (s.success === 'passed') {
            told.passed = true;
            waiting.push(statement('passed', { result: { success: true, ...score, duration: duration() } }, 'moveon'));
        } else if (s.success === 'failed' && s.submissions > told.failed) {
            told.failed = s.submissions;
            waiting.push(statement('failed', { result: { success: false, ...score, duration: duration() } }, 'moveon'));
        }
    }

    async function save(closing = false): Promise<boolean> {
        if (readOnly || !state) return true;
        outcomes(state);
        dirty = false;
        let ok = await keep('enlight.attempt', JSON.stringify({ kept: encode(state) }), closing);
        ok = await send() && ok;
        ok = ok && await keep('enlight.told', JSON.stringify(told), closing);
        dirty ||= !ok;
        status.textContent = ok ? say('Progress saved.') : say('Progress may not be saved.');
        if (ok) problem.hidden = true;
        else alertWith(say('The learning system did not accept your progress. It is kept here; try again before you leave.'),
            [say('Retry'), () => { void save(); }]);
        return ok;
    }

    function answered(event: LearnerEvent) {
        if (!reporting || readOnly || event.type !== 'answersSubmitted') return;
        for (const answer of event.answers)
            waiting.push(statement('answered', { result: { success: answer.correct } }, '',
                { objectType: 'Activity', id: `${session.activityId}/question/${answer.activityId}` }));
    }

    function changed(next: SessionState) {
        state = next;
        dirty = true;
        status.textContent = readOnly ? say('Review: nothing is recorded.') : say('Not saved yet.');
    }

    function happened(event: LearnerEvent) {
        answered(event);
        const now = event.type === 'locationChanged' && event.bookmark.nodeId === null
            || ['answersSubmitted', 'completionChanged', 'successChanged'].includes(event.type);
        if (now) queueMicrotask(() => { void save(); });
    }

    async function file(name: string): Promise<string> {
        const response = await fetch(name, { cache: 'no-store' });
        if (!response.ok) throw new Error(`${name} is missing from the package.`);
        return response.text();
    }

    let components: Components = new Map();

    function show(saved: SessionState | null, theme: string) {
        document.title = course.title;
        const look = themeFrom(theme) ?? undefined;
        reporting = look?.reports === true;
        player = createPlayer(root, { course, state: saved, theme: look, onEvent: happened, onState: changed, components });
        bar.hidden = false;
        leave.disabled = false;
        if (!player.session.pending) {
            changed(player.session.snapshot());
            void save();
        }
    }

    // Null when there is none, and a throw when the store cannot say.
    async function read(stateId: string): Promise<unknown> {
        const answer = await call('GET', 'activities/state', { ...about(), stateId });
        if (answer.status === 404) return null;
        if (!answer.ok) throw new Error(String(answer.status));
        return answer.json();
    }

    async function start() {
        problem.hidden = true;
        let theme: string;
        try {
            course = parse('course', await file('course.json'));
            theme = await file('theme.json');
            if (course.nodes.some(n => n.activity && !builtIn.has(n.activity.moduleId))) components = await loadComponents();
        } catch {
            alertWith(say('This course cannot be opened. Its files are incomplete.'), [say('Retry'), () => { void start(); }]);
            return;
        }
        try {
            session ??= await launch();
        } catch {
            alertWith(say('This course was not started by a learning system that can track it. Start it again from there.'));
            return;
        }
        call = caller(session.endpoint, session.authorization);
        readOnly = !!session.cmi5 && session.cmi5.mode === 'Review';
        let kept: { kept?: string } | null;
        try {
            kept = await read('enlight.attempt') as { kept?: string } | null;
            told = { ...told, ...await read('enlight.told') as Partial<Told> | null };
        } catch {
            alertWith(say('Your saved progress could not be read.'), [say('Retry'), () => { void start(); }]);
            return;
        }
        // cmi5 starts every session with initialized; xAPI says it once for each launch too.
        waiting.push(statement('initialized', {}, session.cmi5 ? 'defined' : ''));
        if (!await send()) {
            waiting.length = 0;
            alertWith(say('The learning system refused to start tracking. Your progress would not be recorded.'),
                [say('Retry'), () => { void start(); }]);
            return;
        }
        let saved: SessionState | null = null;
        if (kept?.kept) {
            try {
                saved = decode(kept.kept, course);
            } catch {
                alertWith(say('Your saved progress cannot be read. Starting again replaces it.'),
                    [say('Start again'), () => { problem.hidden = true; show(null, theme); }]);
                return;
            }
        }
        show(saved, theme);
    }

    // Terminated is the last statement of a session.
    async function finish(closing: boolean): Promise<boolean> {
        if (ended || !session || !player) return true;
        if (!await save(closing) && !closing) return false;
        waiting.push(statement('terminated', { result: { duration: duration() } }, session.cmi5 ? 'defined' : ''));
        ended = true;
        if (closing) {
            // The page is going: what is queued is sent at once, each with its own ID.
            for (const next of waiting)
                void call('PUT', 'statements', { statementId: next.id }, JSON.stringify(next), 'application/json', true);
            return true;
        }
        return send();
    }

    leave.addEventListener('click', () => {
        player?.suspend();
        leave.disabled = true;
        void finish(false).then(done => {
            if (!done) {
                ended = false;
                leave.disabled = false;
                player?.resume();
                return;
            }
            status.textContent = readOnly ? say('You can close this window.') : say('Saved. You can close this window.');
            const back = session.cmi5?.returnURL;
            if (back && /^https?:\/\//i.test(back)) location.assign(back);
        });
    });
    setInterval(() => { if (dirty && !ended) void save(); }, 30_000);
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden' && dirty && !ended) void save();
    });
    addEventListener('pagehide', () => { void finish(true); });
    void start();
}
