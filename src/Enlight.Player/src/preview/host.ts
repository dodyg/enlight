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
// The editor's engine delivers no input into frames, so there the player is made in this page.
const inline = new URLSearchParams(location.search).has('inline');
let box: HTMLElement | null = null;
let player: import('../player.js').Player | null = null;
let launch = 0;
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
    const shownIn = frame ?? box;
    element('clipped').textContent = shownIn && shownIn.offsetWidth > stage.clientWidth
        ? 'Wider than the pane. Scroll sideways, or use Preview for full size.' : '';
}
addEventListener('resize', measure);

let language: string | undefined;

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
        // The player takes its words when it is made, so another language makes it again with the same attempt.
        const spoken = language;
        language = (next as { language?: string }).language;
        if (shown && spoken !== language) {
            shown.pageId = state?.bookmark?.pageId ?? shown.pageId;
            load();
            return;
        }
        if (frame && shown) frame.src = address();
        if (player) void look().then(next => { if (next) player?.setTheme(next); });
    },
    /** The course cannot be shown, and why. */
    fail(why: string) {
        shown = null;
        preview.ready = false;
        remove();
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
    // The same page again keeps its place.
    const top = box?.scrollTop ?? 0;
    remove();
    if (inline) {
        void mount(top);
        return;
    }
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

function remove() {
    launch++;
    frame?.remove();
    box?.remove();
    frame = box = player = null;
}

async function look() {
    const { themeFrom } = await import('../theme.js');
    return theme ? themeFrom(decodeURIComponent(theme.slice(1))) : null;
}

async function mount(top: number) {
    const mine = launch;
    const [{ createPlayer }, { loadComponents }] = await Promise.all(
        [import('../player.js'), import('../components.js')]);
    const [components, chosen] = await Promise.all([loadComponents(), look()]);
    if (mine !== launch || !shown) return;
    box = document.createElement('div');
    box.className = 'enl-compact';
    box.style.width = width.value;
    // It scrolls by itself, as the frame does.
    box.style.flex = 'none';
    box.style.height = '100%';
    box.style.overflow = 'hidden auto';
    box.style.borderRadius = '10px';
    box.style.background = 'white';
    stage.append(box);
    toolbar();
    try {
        player = createPlayer(box, {
            course: shown.course, state: attempt(), theme: chosen ?? undefined, components, onState: took,
        });
        if (!player.session.pending) took(player.session.snapshot());
    } catch (error) {
        box.textContent = `This course cannot be shown. ${error instanceof Error ? error.message : ''}`;
    }
    box.scrollTop = top;
    measure();
}

function took(next: SessionState) {
    state = next;
    preview.ready = true;
    const progress = state.completion === 'completed' ? 'Completed' : 'In progress';
    status.textContent = suspended ? 'Preview suspended.' :
        state.success === 'unknown' ? progress : `${progress} · ${state.success}`;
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

function attempt(): SessionState {
    const { course, pageId } = shown!;
    const at: SessionState = state ?? {
        schemaVersion: contractVersion, courseId: course.courseId, revision: course.revision,
        attemptId: crypto.randomUUID(), sequence: 0, bookmark: null, completion: 'incomplete', success: 'unknown',
        completedActivities: [], responses: [], submissions: 0, bestPercent: null, moduleStates: [],
    };
    // A later revision of the same course keeps the preview attempt.
    return { ...at, revision: course.revision, bookmark: { pageId, nodeId: null } };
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
    if (message.type === 'ready') send({ type: 'start', course: shown.course, state: attempt() });
    else if (message.type === 'state') took(message.state);
});

width.addEventListener('change', () => {
    const shownIn = frame ?? box;
    if (shownIn) shownIn.style.width = width.value;
});
if (inline) {
    const styles = document.createElement('link');
    styles.rel = 'stylesheet';
    styles.href = 'player.css';
    document.head.append(styles);
}
suspend.addEventListener('click', () => {
    if (!shown || !frame && !player) return;
    if (!suspended) {
        if (player) player.suspend();
        else send({ type: 'suspend' });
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
