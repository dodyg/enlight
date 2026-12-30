// Editor only, never part of a delivery package: widths, reset and local suspend and resume around the
// published player. The editor calls window.enlightPreview; the player is heard only from its own frame.
import { contractVersion, parse, type LearnerCourse, type PlayerMessage, type SessionState } from '../contract.js';

/** `modules` changes when other modules' code beside the player does, which the course itself may not show. */
type Show = { course: LearnerCourse; pageId: string; player: string; modules?: string };

const element = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const stage = element('stage');
const width = element<HTMLSelectElement>('width');
const suspend = element<HTMLButtonElement>('suspend');
const status = element('status');

let shown: Show | null = null;
let state: SessionState | null = null;
let frame: HTMLIFrameElement | null = null;
let suspended = false;
let theme = '';
let testing = true;

// Suspend stays available while suspended, so authoring can never strand a suspended player.
function toolbar() {
    suspend.hidden = !testing && !suspended;
    element('reset').hidden = !testing;
    element('heading').textContent = testing ? 'Testing as learner' : 'Live preview';
}

// The chosen width is kept as it is: a narrower pane scrolls and says so, and nothing is scaled.
function measure() {
    element('clipped').textContent = frame && frame.offsetWidth > stage.clientWidth
        ? 'Wider than the pane. Scroll sideways, or use Preview for full size.' : '';
}
addEventListener('resize', measure);

const preview = {
    /** True once the player of the current course has reported where it is. */
    ready: false,
    /** Messages that came from elsewhere or belonged to another revision. */
    rejected: 0,
    get state() { return state; },
    testing(on: boolean) {
        testing = on;
        toolbar();
    },
    /** Restyles the player in place. The frame stays, and so does everything done in it. */
    theme(next: object) {
        const asked = `#${encodeURIComponent(JSON.stringify(next))}`;
        if (asked === theme) return;
        theme = asked;
        if (frame && shown) frame.src = address();
    },
    /** The course cannot be shown, and why. */
    fail(why: string) {
        shown = null;
        preview.ready = false;
        frame?.remove();
        frame = null;
        status.textContent = why;
    },
    show(next: Show) {
        const before = shown;
        shown = next;
        const same = before !== null && before.course.courseId === next.course.courseId
            && before.modules === next.modules && JSON.stringify(before.course) === JSON.stringify(next.course);
        if (same && state?.bookmark?.pageId === next.pageId) return;
        // The attempt belongs to its course, also when another course failed to show in between.
        if (state && state.courseId !== next.course.courseId) state = null;
        // The author looks at this page; the answers so far stay.
        if (!same || before!.pageId !== next.pageId) load();
    },
};
(window as unknown as { enlightPreview: typeof preview }).enlightPreview = preview;

function load() {
    suspended = false;
    suspend.textContent = 'Suspend';
    preview.ready = false;
    status.textContent = '';
    frame?.remove();
    frame = document.createElement('iframe');
    frame.title = 'Course preview';
    // Its own origin, apart from this page's.
    frame.setAttribute('sandbox', 'allow-scripts allow-same-origin');
    frame.style.width = width.value;
    frame.src = address();
    stage.append(frame);
    toolbar();
    measure();
}

function address() {
    const { course, player } = shown!;
    const query = new URLSearchParams(
        { course: course.courseId, revision: String(course.revision), host: location.origin, menu: 'compact' });
    return `${player}/player.html?${query}${theme}`;
}

const send = (message: object) => frame!.contentWindow!.postMessage(JSON.stringify({
    schemaVersion: contractVersion, courseId: shown!.course.courseId, revision: shown!.course.revision, ...message,
}), shown!.player);

function start() {
    const { course, pageId } = shown!;
    const at: SessionState = state ?? {
        schemaVersion: contractVersion, courseId: course.courseId, revision: course.revision,
        attemptId: crypto.randomUUID(), sequence: 0, bookmark: null, completion: 'incomplete', success: 'unknown',
        completedActivities: [], responses: [], submissions: 0, bestPercent: null, moduleStates: [],
    };
    // A later revision of the same course keeps the preview attempt.
    send({ type: 'start', course, state: { ...at, revision: course.revision, bookmark: { pageId, nodeId: null } } });
}

addEventListener('message', event => {
    if (!shown || !frame || event.source !== frame.contentWindow || event.origin !== shown.player
        || typeof event.data !== 'string') {
        preview.rejected++;
        return;
    }
    let message: PlayerMessage;
    try {
        message = parse('message', event.data);
    } catch {
        preview.rejected++;
        return;
    }
    if (message.courseId !== shown.course.courseId || message.revision !== shown.course.revision) {
        preview.rejected++;
        return;
    }
    if (message.type === 'ready') start();
    else if (message.type === 'state') {
        state = message.state;
        preview.ready = true;
        const progress = state.completion === 'completed' ? 'Completed' : 'In progress';
        status.textContent = suspended ? 'Preview suspended.' :
            state.success === 'unknown' ? progress : `${progress} · ${state.success}`;
    }
});

width.addEventListener('change', () => { if (frame) frame.style.width = width.value; });
suspend.addEventListener('click', () => {
    if (!shown || !frame) return;
    if (!suspended) {
        send({ type: 'suspend' });
        suspended = true;
        suspend.textContent = 'Resume';
        status.textContent = 'Preview suspended.';
    } else {
        // As a learner does: the player is launched again with what it saved.
        shown.pageId = state?.bookmark?.pageId ?? shown.pageId;
        load();
    }
});
element('reset').addEventListener('click', () => {
    if (!shown) return;
    state = null;
    load();
});
