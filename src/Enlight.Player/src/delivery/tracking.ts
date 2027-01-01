// Delivery to an LMS: the player in the launched page, and the attempt written through the edition's API object.
// Each edition names its calls and data elements. Nothing is shown as saved until the LMS has accepted the commit.
import { loadComponents, type Components } from '../components.js';
import { parse, type LearnerCourse, type LearnerEvent, type SessionState } from '../contract.js';
import { createPlayer, type Player } from '../player.js';
import { themeFrom } from '../theme.js';
import { say } from '../words.js';
import { decode, encode } from './codec.js';

export type Edition = {
    /** The name of the API object, and of its calls. */
    api: string;
    initialize: string; finish: string; commit: string; get: string; set: string; lastError: string; errorString: string;
    /** The elements that hold the launch mode and the saved attempt. */
    mode: string; kept: string;
    /** Error codes with which an empty read is an answer and not a failure. */
    empty: string[];
    /** The characters the edition keeps of a saved attempt. */
    limit: number;
    /** What says where an attempt stands, without the saved attempt itself. */
    values(state: SessionState): [string, string][];
    /** What is written as a session ends. `final` when the attempt is not to be resumed. */
    ending(final: boolean, milliseconds: number): [string, string][];
    /** One graded answer as this edition writes it, at this place in its list of interactions. */
    interaction(at: number, answer: Interaction): [string, string][];
};

export type Interaction = {
    id: string; type: 'choice' | 'fill-in' | 'numeric' | 'matching' | 'sequencing'; correct: boolean;
    /** The answer: letters for choices, pairs for a match, or what was typed. */
    parts: string[]; pairs: [string, string][];
};

const letter = (at: number) => at < 0 ? '0' : String.fromCharCode(97 + Math.min(25, at));

const builtIn = new Set(['text', 'formatted', 'quiz', 'multiple-response', 'accordion', 'tabs', 'flashcards', 'image', 'audio', 'video', 'hotspots', 'interactive-video']
    .map(name => `org.enlight.${name}`));

type Api = { [call: string]: (...values: string[]) => string };

export function deliver(edition: Edition) {
    // Up the frames that hold this page, then those of the window that opened it. A frame of another origin throws.
    function findApi(): Api | null {
        function above(from: Window | null): Api | null {
            for (let depth = 0; from && depth < 10; depth++) {
                try {
                    const api = (from as unknown as Record<string, Api | undefined>)[edition.api];
                    if (api) return api;
                    if (from.parent === from) return null;
                    from = from.parent;
                } catch {
                    return null;
                }
            }
            return null;
        }
        return above(window) ?? above(window.opener as Window | null);
    }

    const root = document.getElementById('root')!;
    const bar = document.getElementById('tracking')!;
    const status = document.getElementById('saved')!;
    const problem = document.getElementById('problem')!;
    const log = document.getElementById('diagnostics')!;
    const leave = document.getElementById('leave') as HTMLButtonElement;
    leave.textContent = say('Save and exit');
    document.querySelector('#tracking summary')!.textContent = say('Tracking messages');

    let api: Api | null = null;
    let player: Player | null = null;
    let course: LearnerCourse;
    let state: SessionState | null = null;
    let open = false;
    let readOnly = false;
    let dirty = false;
    let failed = false;
    let reporting = false;
    const began = Date.now();

    // Operation, code and the LMS's explanation. Never a value, so no answer or learner detail is kept (S06).
    function record(operation: string) {
        const code = api?.[edition.lastError]!() ?? '';
        const line = document.createElement('li');
        line.textContent = `${operation}: error ${code} ${api?.[edition.errorString]!(code) ?? ''}`.trim();
        log.append(line);
    }

    function call(operation: string, run: () => string): boolean {
        try {
            if (run() === 'true') return true;
            record(operation);
        } catch {
            record(operation);
        }
        return false;
    }

    // An empty answer can be a value or a failure; the error code tells which. Null when it failed.
    function read(name: string): string | null {
        const value = api![edition.get]!(name);
        if (value !== '' || edition.empty.includes(api![edition.lastError]!())) return value;
        record(`${edition.get} ${name}`);
        return null;
    }

    const write = (name: string, value: string) =>
        call(`${edition.set} ${name}`, () => api![edition.set]!(name, value));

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

    const final = (s: SessionState) => s.completion === 'completed'
        && (s.success !== 'failed' || player!.session.assessment!.remaining === 0);

    function values(s: SessionState): boolean {
        const text = encode(s);
        // Never a cut-off attempt. The publisher refuses a course that could reach this.
        if (text.length > edition.limit) return false;
        let ok = write(edition.kept, text);
        for (const [name, value] of edition.values(s)) ok = write(name, value) && ok;
        return ok;
    }

    function save(): boolean {
        if (!open || readOnly || !state) return true;
        const ok = values(state) && call(edition.commit, () => api![edition.commit]!(''));
        dirty = !ok;
        failed = !ok;
        status.textContent = ok ? say('Progress saved.') : say('Progress may not be saved.');
        if (ok) problem.hidden = true;
        else alertWith(say('The learning system did not accept your progress. It is kept here; try again before you leave.'),
            [say('Retry'), () => { save(); }]);
        return ok;
    }

    // Ends the session once. A commit the learner asked for has to succeed first; a closing window cannot wait.
    function finish(closing: boolean): boolean {
        if (!open) return true;
        if (!readOnly) {
            // Without a state of this session, what the LMS already holds has to stay.
            for (const [name, value] of edition.ending(state !== null && final(state), Date.now() - began)) write(name, value);
        }
        if (!save() && !closing) return false;
        if (!call(edition.finish, () => api![edition.finish]!(''))) return false;
        open = false;
        return true;
    }

    function changed(next: SessionState) {
        state = next;
        dirty = true;
        if (!failed) status.textContent = readOnly ? say('Review: nothing is recorded.') : say('Not saved yet.');
    }

    // S04: at once after a page change, a submission or a change of outcome; the rest at the next checkpoint.
    // Beside the score, which stands on its own where this is refused.
    function report(event: LearnerEvent) {
        if (!reporting || readOnly || !open || event.type !== 'answersSubmitted') return;
        let at = Number(api![edition.get]!('cmi.interactions._count')) || 0;
        for (const answer of event.answers) {
            const module = player?.session.course.activity(answer.activityId)?.module;
            if (module?.kind !== 'question') continue;
            const typed = module.form === 'text' || module.form === 'number' || module.form === 'blanks';
            const made: Interaction = {
                id: answer.activityId, correct: answer.correct,
                type: module.form === 'number' ? 'numeric' : typed ? 'fill-in'
                    : module.form === 'assign' ? 'matching' : module.form === 'order' ? 'sequencing' : 'choice',
                parts: typed ? [String.fromCodePoint(...answer.selected).replaceAll('\n', ' | ').slice(0, 250)]
                    : module.form === 'assign' ? [] : answer.selected.map(letter),
                pairs: module.form === 'assign' ? answer.selected.map((to, i) => [letter(i), letter(to)]) : [],
            };
            for (const [name, value] of edition.interaction(at, made)) write(name, value);
            at++;
        }
    }

    function happened(event: LearnerEvent) {
        report(event);
        const now = event.type === 'locationChanged' && event.bookmark.nodeId === null
            || ['answersSubmitted', 'completionChanged', 'successChanged'].includes(event.type);
        // The state that goes with the event follows it.
        if (now) queueMicrotask(save);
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
        player = createPlayer(root, {
            course, state: saved, theme: look, onEvent: happened, onState: changed, components,
        });
        bar.hidden = false;
        leave.disabled = false;
        if (!player.session.pending) {
            changed(player.session.snapshot());
            save();
        }
    }

    async function start() {
        problem.hidden = true;
        let theme: string;
        try {
            course = parse('course', await file('course.json'));
            theme = await file('theme.json');
            // Only a course with another module's activity comes with their code.
            if (course.nodes.some(n => n.activity && !builtIn.has(n.activity.moduleId))) components = await loadComponents();
        } catch {
            alertWith(say('This course cannot be opened. Its files are incomplete.'), [say('Retry'), () => { void start(); }]);
            return;
        }
        api ??= findApi();
        if (!open && (!api || !call(edition.initialize, () => api![edition.initialize]!('')))) {
            alertWith(api ? say('The learning system refused to start tracking. Your progress would not be recorded.')
                : say('No learning system was found. Your progress would not be recorded.'),
                [say('Retry'), () => { void start(); }], [say('Exit'), () => window.close()]);
            return;
        }
        api = api!;
        open = true;
        const mode = api[edition.get]!(edition.mode);
        readOnly = mode === 'review' || mode === 'browse';
        const kept = read(edition.kept);
        let saved: SessionState | null = null;
        // Starting anew now would write over progress that may be there.
        if (kept === null) {
            alertWith(say('Your saved progress could not be read.'),
                [say('Retry'), () => { void start(); }], [say('Exit'), () => { finish(false); window.close(); }]);
            return;
        }
        if (kept) {
            try {
                saved = decode(kept, course);
            } catch {
                alertWith(say('Your saved progress cannot be read. Starting again replaces it.'),
                    [say('Start again'), () => { problem.hidden = true; show(null, theme); }],
                    [say('Exit'), () => { finish(false); window.close(); }]);
                return;
            }
        }
        show(saved, theme);
    }

    leave.addEventListener('click', () => {
        player?.suspend();
        if (!finish(false)) {
            player?.resume();
            return;
        }
        leave.disabled = true;
        status.textContent = readOnly ? say('You can close this window.') : say('Saved. You can close this window.');
    });
    setInterval(() => { if (dirty) save(); }, 30_000);
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'hidden' && dirty) save(); });
    addEventListener('pagehide', () => { finish(true); });
    void start();
}
