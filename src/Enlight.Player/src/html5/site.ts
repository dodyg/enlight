// The course as a static site. Nothing is reported to anyone: the attempt is kept in this browser where it
// allows that, and the course works the same where it does not.
import { loadComponents, type Components } from '../components.js';
import { parse, type LearnerCourse, type SessionState } from '../contract.js';
import { createPlayer } from '../player.js';
import { themeFrom } from '../theme.js';
import { say } from '../words.js';

const root = document.getElementById('root')!;
const footer = document.getElementById('progress')!;
const status = document.getElementById('saved')!;
const problem = document.getElementById('problem')!;
document.getElementById('restart')!.textContent = say('Start again');

const builtIn = new Set(['text', 'formatted', 'quiz', 'multiple-response', 'accordion', 'tabs', 'flashcards', 'image', 'audio', 'video', 'hotspots', 'interactive-video']
    .map(name => `org.enlight.${name}`));

async function file(name: string): Promise<string> {
    const response = await fetch(name);
    if (!response.ok) throw new Error(`${name} is missing.`);
    return response.text();
}

function fail(message: string) {
    problem.textContent = message;
    problem.hidden = false;
}

async function start() {
    let course: LearnerCourse;
    let theme: string;
    let components: Components = new Map();
    try {
        course = parse('course', await file('course.json'));
        theme = await file('theme.json');
        if (course.nodes.some(n => n.activity && !builtIn.has(n.activity.moduleId))) components = await loadComponents();
    } catch {
        fail(location.protocol === 'file:'
            ? say('A browser cannot open this course from a folder. Put the files on a web server.')
            : say('This course cannot be opened. Its files are incomplete.'));
        return;
    }
    // One attempt for each revision: a changed course starts afresh.
    const key = `enlight:${course.courseId}:${course.revision}`;
    let saved: SessionState | null = null;
    let kept = true;
    try {
        const text = localStorage.getItem(key);
        if (text !== null) saved = parse('state', text);
    } catch {
        kept = false;
    }
    const keep = (state: SessionState) => {
        try {
            localStorage.setItem(key, JSON.stringify(state));
            status.textContent = say('Your progress is kept in this browser.');
        } catch {
            status.textContent = say('This browser keeps no progress. It is lost when you close the page.');
        }
    };
    document.title = course.title;
    const show = (state: SessionState | null) => createPlayer(root, {
        course, state, theme: themeFrom(theme) ?? undefined, components, onEvent: () => { }, onState: keep,
    });
    let player;
    try {
        player = show(saved);
    } catch {
        // Saved by something else under this name.
        player = show(null);
    }
    footer.hidden = false;
    if (!player.session.pending) keep(player.session.snapshot());
    if (!kept) status.textContent = say('This browser keeps no progress. It is lost when you close the page.');
    document.getElementById('restart')!.addEventListener('click', () => {
        try { localStorage.removeItem(key); } catch { /* Nothing was kept. */ }
        location.reload();
    });
}

void start();
