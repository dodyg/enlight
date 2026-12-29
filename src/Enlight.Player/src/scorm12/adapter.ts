// SCORM 1.2 delivery: the player in the launched page, and the attempt written through the LMS's `API` object.
// Nothing is shown as saved until the LMS has accepted the commit.
import { parse, type LearnerCourse, type LearnerEvent, type SessionState } from '../contract.js';
import { createPlayer, type Player } from '../player.js';
import { themeFrom } from '../theme.js';
import { decode, encode } from './codec.js';

type Api = {
    LMSInitialize(x: string): string; LMSFinish(x: string): string; LMSCommit(x: string): string;
    LMSGetValue(name: string): string; LMSSetValue(name: string, value: string): string;
    LMSGetLastError(): string; LMSGetErrorString(code: string): string;
};

const limit = 4096;

// Up the frames that hold this page, then those of the window that opened it. A frame of another origin throws.
function findApi(): Api | null {
    function above(from: Window | null): Api | null {
        for (let depth = 0; from && depth < 10; depth++) {
            try {
                const api = (from as unknown as { API?: Api }).API;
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

let api: Api | null = null;
let player: Player | null = null;
let course: LearnerCourse;
let state: SessionState | null = null;
let open = false;
let readOnly = false;
let dirty = false;
let failed = false;
const began = Date.now();

// Operation, code and the LMS's explanation. Never a value, so no answer or learner detail is kept (S06).
function record(operation: string) {
    const code = api?.LMSGetLastError() ?? '';
    const line = document.createElement('li');
    line.textContent = `${operation}: error ${code} ${api?.LMSGetErrorString(code) ?? ''}`.trim();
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
    const value = api!.LMSGetValue(name);
    if (value !== '' || api!.LMSGetLastError() === '0') return value;
    record(`LMSGetValue ${name}`);
    return null;
}

const write = (name: string, value: string) => call(`LMSSetValue ${name}`, () => api!.LMSSetValue(name, value));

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

// S03: incomplete until all required work is done, whatever the score so far.
const lessonStatus = (s: SessionState) => s.completion !== 'completed' ? 'incomplete'
    : s.success === 'unknown' ? 'completed' : s.success;

function values(s: SessionState): boolean {
    let ok = true;
    const set = (name: string, value: string) => { ok = write(name, value) && ok; };
    const text = encode(s);
    // Never a cut-off attempt. The publisher refuses a course that could reach this.
    if (text.length > limit) return false;
    set('cmi.suspend_data', text);
    set('cmi.core.lesson_location', s.bookmark?.pageId ?? '');
    set('cmi.core.lesson_status', lessonStatus(s));
    if (s.bestPercent !== null) {
        set('cmi.core.score.min', '0');
        set('cmi.core.score.max', '100');
        // Cut, not rounded, so that a failed score never reads as the pass mark.
        set('cmi.core.score.raw', String(Math.floor(s.bestPercent * 100) / 100));
    }
    return ok;
}

function save(): boolean {
    if (!open || readOnly || !state) return true;
    const ok = values(state) && call('LMSCommit', () => api!.LMSCommit(''));
    dirty = !ok;
    failed = !ok;
    status.textContent = ok ? 'Progress saved.' : 'Progress may not be saved.';
    if (ok) problem.hidden = true;
    else alertWith('The learning system did not accept your progress. It is kept here; try again before you leave.',
        ['Retry', () => { save(); }]);
    return ok;
}

function duration(): string {
    const seconds = Math.max(0, (Date.now() - began) / 1000);
    const two = (n: number) => String(n).padStart(2, '0');
    return `${String(Math.floor(seconds / 3600)).padStart(4, '0')}:${two(Math.floor(seconds / 60) % 60)}:`
        + `${two(Math.floor(seconds % 60))}.${two(Math.floor(seconds * 100) % 100)}`;
}

// Ends the session once. A commit the learner asked for has to succeed first; a closing window cannot wait.
function finish(closing: boolean): boolean {
    if (!open) return true;
    if (!readOnly) {
        write('cmi.core.session_time', duration());
        // Without a state of this session, what the LMS already holds has to stay.
        write('cmi.core.exit', state && final(state) ? '' : 'suspend');
    }
    if (!save() && !closing) return false;
    if (!call('LMSFinish', () => api!.LMSFinish(''))) return false;
    open = false;
    return true;
}

function changed(next: SessionState) {
    state = next;
    dirty = true;
    if (!failed) status.textContent = readOnly ? 'Review: nothing is recorded.' : 'Not saved yet.';
}

// S04: at once after a page change, a submission or a change of outcome; the rest at the next checkpoint.
function happened(event: LearnerEvent) {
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

function show(saved: SessionState | null, theme: string) {
    player = createPlayer(root, {
        course, state: saved, theme: themeFrom(theme) ?? undefined, onEvent: happened, onState: changed,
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
    } catch {
        alertWith('This course cannot be opened. Its files are incomplete.', ['Retry', () => { void start(); }]);
        return;
    }
    api ??= findApi();
    if (!open && (!api || !call('LMSInitialize', () => api!.LMSInitialize('')))) {
        alertWith(api ? 'The learning system refused to start tracking. Your progress would not be recorded.'
            : 'No learning system was found. Your progress would not be recorded.',
            ['Retry', () => { void start(); }], ['Exit', () => window.close()]);
        return;
    }
    api = api!;
    open = true;
    const mode = api.LMSGetValue('cmi.core.lesson_mode');
    readOnly = mode === 'review' || mode === 'browse';
    const kept = read('cmi.suspend_data');
    let saved: SessionState | null = null;
    // Starting anew now would write over progress that may be there.
    if (kept === null) {
        alertWith('Your saved progress could not be read.',
            ['Retry', () => { void start(); }], ['Exit', () => { finish(false); window.close(); }]);
        return;
    }
    if (kept) {
        try {
            saved = decode(kept, course);
        } catch {
            alertWith('Your saved progress cannot be read. Starting again replaces it.',
                ['Start again', () => { problem.hidden = true; show(null, theme); }],
                ['Exit', () => { finish(false); window.close(); }]);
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
    status.textContent = readOnly ? 'You can close this window.' : 'Saved. You can close this window.';
});
setInterval(() => { if (dirty) save(); }, 30_000);
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'hidden' && dirty) save(); });
addEventListener('pagehide', () => { finish(true); });
void start();
