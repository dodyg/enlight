// A learner's attempt as the short text an LMS keeps in cmi.suspend_data. Activities and pages are named by the
// first eight digits of their stable IDs, which the publisher checks are unique, so a later revision still finds
// them. SavedProgress.Bound in Enlight.Plugin.Abstractions counts the longest text this can give. Keep in step.
import { contractVersion, parse, type LearnerCourse, type SessionState } from '../contract.js';

type Kept = { submitted?: boolean; open?: boolean | number[]; seen?: number[]; component?: object };

const hex = (id: string) => id.replaceAll('-', '').toLowerCase();
const short = (id: string) => hex(id).slice(0, 8);
const uuid = (h: string) => `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
const mask = (positions: readonly number[]) => positions.reduce((bits, at) => bits + 2 ** at, 0);
const positions = (bits: number) => Array.from({ length: 30 }, (_, at) => at).filter(at => Math.floor(bits / 2 ** at) % 2 === 1);

// Choice positions in order fit a mask. Typed text is kept as text, and anything else as the numbers.
function packed(selected: readonly number[]): number | string | readonly number[] {
    if (selected.every((at, i) => at >= 0 && at < 30 && at > (selected[i - 1] ?? -1))) return mask(selected);
    return selected.every(at => at >= 0) && selected.some(at => at >= 32) ? String.fromCodePoint(...selected) : selected;
}

function unpacked(kept: unknown): number[] {
    if (typeof kept === 'string') return [...kept].map(c => c.codePointAt(0)!);
    return Array.isArray(kept) ? kept as number[] : positions(kept as number);
}

export function encode(state: SessionState): string {
    const done = new Set(state.completedActivities);
    const answers = new Map(state.responses.map(r => [r.activityId, r.selected]));
    const kept = new Map(state.moduleStates.map(m => [m.activityId, m.data as Kept]));
    const entries = [...new Set([...done, ...answers.keys(), ...kept.keys()])].map(id => {
        const data = kept.get(id) ?? {};
        const entry: (string | number | object)[] = [
            short(id), done.has(id) ? 1 : 0, packed(answers.get(id) ?? []), data.submitted ? 1 : 0,
            data.open === true ? 1 : Array.isArray(data.open) ? mask(data.open) : 0, mask(data.seen ?? []),
            data.component ?? 0,
        ];
        while (entry.length > 1 && entry[entry.length - 1] === 0) entry.pop();
        return entry;
    });
    return JSON.stringify([
        1, hex(state.courseId), state.revision, hex(state.attemptId), state.sequence,
        state.bookmark ? short(state.bookmark.pageId) : '', state.bookmark?.nodeId ? short(state.bookmark.nodeId) : '',
        state.submissions, state.bestPercent, entries,
        // Only a course with question banks has a draw to keep.
        // A timed attempt keeps what it has used, and so also the draw's place.
        ...state.elapsed !== undefined ? [state.drawn?.map(short).join('') ?? 0, state.elapsed, state.extended ? 1 : 0]
            : state.drawn ? [state.drawn.map(short).join('')] : [],
    ]);
}

/** Throws when the text is not an attempt of this course. What no longer resolves is left out. */
export function decode(text: string, course: LearnerCourse): SessionState {
    const value: unknown = JSON.parse(text);
    if (!Array.isArray(value) || ![10, 11, 13].includes(value.length) || value[0] !== 1 || value[1] !== hex(course.courseId)
        || !Array.isArray(value[9])) throw new Error('Not an attempt of this course.');
    const [, , revision, attempt, sequence, page, node, submissions, best, entries, drawn, elapsed, extended] = value;
    const nodes = new Map(course.nodes.map(n => [short(n.id), n]));
    const state: SessionState = {
        schemaVersion: contractVersion, courseId: course.courseId, revision, attemptId: uuid(String(attempt)), sequence,
        bookmark: null, completion: 'incomplete', success: 'unknown', completedActivities: [], responses: [],
        submissions, bestPercent: best, moduleStates: [],
    };
    if (typeof drawn === 'string')
        state.drawn = (drawn.match(/.{8}/g) ?? []).map(name => nodes.get(name)?.id).filter(id => id !== undefined);
    if (value.length === 13) {
        state.elapsed = elapsed;
        state.extended = extended === 1;
    }
    const at = nodes.get(page);
    if (at) state.bookmark = { pageId: at.id, nodeId: nodes.get(node)?.id ?? null };
    for (const [name, done = 0, selected = 0, submitted = 0, open = 0, seen = 0, component = 0] of
        entries as [string, number?, unknown?, number?, number?, number?, unknown?][]) {
        const found = nodes.get(name);
        if (!found?.activity) continue;
        const { moduleId, schemaVersion } = found.activity;
        if (done) state.completedActivities.push(found.id);
        if (selected) state.responses.push({ activityId: found.id, selected: unpacked(selected) });
        // Another module's own state, which only its code reads.
        if (component && typeof component === 'object') {
            state.moduleStates.push({ activityId: found.id, schemaVersion, data: { component } });
            continue;
        }
        const data: Kept = moduleId === 'org.enlight.accordion' || moduleId === 'org.enlight.hotspots' || moduleId === 'org.enlight.tabs' || moduleId === 'org.enlight.process' || moduleId === 'org.enlight.carousel' ? { open: positions(open), seen: positions(seen) }
            : moduleId === 'org.enlight.text' ? { open: open === 1 } : submitted ? { submitted: true } : {};
        if (open || seen || submitted) state.moduleStates.push({ activityId: found.id, schemaVersion, data });
    }
    // The contract's own reader has the last word, so a damaged number cannot reach the player.
    return parse('state', JSON.stringify(state));
}
