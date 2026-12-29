// The player in its own frame. The page around it, an editor preview or a delivery adapter, sends the course
// and takes back events and state as contract messages.
import { contractVersion, parse, type PlayerMessage } from './contract.js';
import { createPlayer, type Player, type Theme } from './player.js';
import { themeFrom } from './theme.js';

const query = new URLSearchParams(location.search);
const courseId = query.get('course') ?? '';
const revision = Number(query.get('revision') ?? '0');
const host = query.get('host') ?? location.origin;
const root = document.getElementById('root')!;
if (query.get('menu') === 'compact') root.classList.add('enl-compact');
let player: Player | null = null;

const post = (message: object) =>
    parent.postMessage(JSON.stringify({ schemaVersion: contractVersion, courseId, revision, ...message }), host);

async function components(): Promise<string[]> {
    try {
        const response = await fetch('modules/index.json', { cache: 'no-store' });
        const list: unknown = response.ok ? await response.json() : [];
        return Array.isArray(list) ? list.filter((id): id is string => typeof id === 'string') : [];
    } catch {
        return [];
    }
}

const available = components();

// The page that holds the frame sets the theme after the #, so changing it reloads nothing and the attempt goes on.
function theme(): Theme | null {
    try {
        return themeFrom(decodeURIComponent(location.hash.slice(1)));
    } catch {
        return null;
    }
}
addEventListener('hashchange', () => { const next = theme(); if (next) player?.setTheme(next); });

addEventListener('message', async event => {
    // Only the page that holds this frame, from where it was said to be.
    if (event.source !== parent || event.origin !== host || typeof event.data !== 'string') return;
    let message: PlayerMessage;
    try {
        message = parse('message', event.data);
    } catch {
        return;
    }
    if (message.courseId !== courseId || message.revision !== revision) return;
    if (message.type === 'suspend') player?.suspend();
    if (message.type !== 'start' || player) return;
    try {
        player = createPlayer(root, {
            course: message.course,
            state: message.state,
            theme: theme() ?? undefined,
            components: new Set(await available),
            onEvent: e => post({ type: 'event', event: e }),
            onState: state => post({ type: 'state', state }),
        });
        // Where the attempt stands now, even if showing the page changed nothing.
        if (!player.session.pending) post({ type: 'state', state: player.session.snapshot() });
    } catch (error) {
        const note = document.createElement('p');
        note.setAttribute('role', 'alert');
        note.textContent = `This course cannot be shown. ${error instanceof Error ? error.message : ''}`;
        root.replaceChildren(note);
    }
});

post({ type: 'ready' });
