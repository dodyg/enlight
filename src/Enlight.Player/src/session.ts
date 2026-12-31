// The learner's course attempt: completion, grading, retries and resume. No DOM. Every change goes through
// `change`, which emits the contract events and then one state snapshot.
import { contractVersion, type Data, type LearnerEvent, type SessionState } from './contract.js';
import type { Activity, Course } from './course.js';

export type SessionSink = { event?: (event: LearnerEvent) => void; state?: (state: SessionState) => void };

// What the player keeps in a module's own state.
type ModuleData = { submitted?: boolean; open?: boolean | number[]; seen?: number[]; component?: Data };

type Body = LearnerEvent extends infer E ? E extends LearnerEvent
    ? Omit<E, 'schemaVersion' | 'courseId' | 'revision' | 'attemptId' | 'sequence'> : never : never;

export class Session {
    #state: SessionState;
    #done = new Set<string>();
    #answers = new Map<string, number[]>();
    #modules = new Map<string, ModuleData>();
    #stopped = false;
    // Seconds of a timed submission not yet saved.
    #uncounted = 0;
    // The bank questions this attempt is asked, and the ones it is not.
    #drawn = new Set<string>();
    #left = new Set<string>();
    #listeners = new Set<() => void>();

    /** True while progress saved by another revision waits for the learner. Nothing is emitted until then. */
    pending = false;

    constructor(readonly course: Course, saved: SessionState | null, private readonly sink: SessionSink = {},
        private readonly newId: () => string = randomId) {
        const restore = saved !== null && saved.courseId === course.source.courseId;
        this.#state = this.#empty();
        if (!restore) return;
        this.#restore(saved);
        this.pending = saved.revision !== course.source.revision;
    }

    /** Announces a restored attempt. A new one has nothing to announce. */
    start() {
        if (!this.pending && this.#state.sequence > 0) this.#change(() => this.#emit({ type: 'resumed' }));
    }

    accept() {
        if (!this.pending) return;
        this.pending = false;
        this.start();
        this.#notify();
    }

    restart() {
        this.pending = false;
        this.#stopped = false;
        this.#state = this.#empty();
        this.#done.clear();
        this.#answers.clear();
        this.#modules.clear();
        this.#uncounted = 0;
        this.#draw([]);
        this.sink.state?.(this.snapshot());
        this.#notify();
    }

    subscribe(listener: () => void) {
        this.#listeners.add(listener);
        return () => this.#listeners.delete(listener);
    }

    snapshot(): SessionState {
        return structuredClone({
            ...this.#state,
            ...this.course.source.assessment?.draws && { drawn: [...this.#drawn] },
            completedActivities: [...this.#done],
            responses: [...this.#answers].map(([activityId, selected]) => ({ activityId, selected })),
            moduleStates: [...this.#modules].map(([activityId, data]) => ({
                activityId, schemaVersion: this.course.activity(activityId)!.node.activity!.schemaVersion, data: data as Data,
            })),
        });
    }

    get bookmark() { return this.#state.bookmark; }
    get stopped() { return this.#stopped; }
    get submissions() { return this.#state.submissions; }
    get bestPercent() { return this.#state.bestPercent; }
    get completion() { return this.#state.completion; }
    get success() { return this.#state.success; }

    isDone(activityId: string) { return this.#done.has(activityId); }
    /** Whether this attempt is asked it: false only for a bank question it did not draw. */
    isAsked(activityId: string) { return !this.#left.has(activityId); }
    /** The graded questions of this attempt, in assessment order. */
    get questions() { return this.course.questions.filter(q => this.isAsked(q.id)); }
    unlocked(nodeId: string) { return this.course.unlocked(nodeId, this.#counted()); }
    satisfied(nodeId: string) { return this.course.satisfied(nodeId, this.#counted()); }
    progress() {
        const required = this.#required();
        return { done: required.filter(a => this.#done.has(a.id)).length, total: required.length };
    }
    selected(activityId: string): readonly number[] { return this.#answers.get(activityId) ?? []; }
    data(activityId: string): Readonly<ModuleData> { return this.#modules.get(activityId) ?? {}; }
    isSubmitted(activityId: string) { return this.#modules.get(activityId)?.submitted === true; }

    visit(pageId: string, nodeId: string | null = null) {
        if (!this.course.pages.some(p => p.id === pageId) || !this.unlocked(pageId)) return;
        this.#change(() => this.#locate(pageId, nodeId));
    }

    /** A component is on screen. Only the `view` trigger completes this way. */
    view(activityId: string) {
        const activity = this.#open(activityId);
        if (activity?.trigger === 'view' && !this.#done.has(activityId)) this.#change(() => this.#complete(activity));
    }

    acknowledge(activityId: string) {
        this.#interact(activityId, a => { if (a.trigger === 'acknowledge') this.#complete(a); });
    }

    mediaEnded(activityId: string) {
        this.#interact(activityId, a => { if (a.trigger === 'ended') this.#complete(a); });
    }

    /** Another module's code reports its activity done. Only the `completed` trigger completes this way. */
    completed(activityId: string) {
        this.#interact(activityId, a => { if (a.trigger === 'completed') this.#complete(a); });
    }

    /** What another module's code keeps for its activity. */
    keep(activityId: string, state: Data) {
        this.#interact(activityId, a => {
            if (a.module.kind === 'component') this.#modules.set(activityId, { component: state });
        });
    }

    /** Where a video was left and which of its stops are passed, from what was kept. */
    video(activityId: string): { at: number; done: number[] } {
        const kept = this.#modules.get(activityId)?.component as { at?: unknown; done?: unknown } | undefined;
        return {
            at: typeof kept?.at === 'number' && kept.at >= 0 ? kept.at : 0,
            done: Array.isArray(kept?.done) ? kept.done.filter((i): i is number => Number.isInteger(i)) : [],
        };
    }

    /** A video has played to a moment. Kept in whole seconds, so that resume comes back there. */
    watched(activityId: string, seconds: number) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'interactive') return;
            const at = Math.min(86400, Math.max(0, Math.floor(seconds)));
            this.#modules.set(activityId, { component: { at, done: this.video(activityId).done } });
        });
    }

    /** A stop has been answered or read. It never stops the video again, and nothing is scored. */
    passed(activityId: string, cue: number) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'interactive' || !a.module.cues[cue]) return;
            const { at, done } = this.video(activityId);
            const next = [...new Set([...done, cue])].sort((x, y) => x - y);
            this.#modules.set(activityId, { component: { at, done: next } });
            const questions = a.module.cues.flatMap((c, i) => c.kind === 'question' ? [i] : []);
            if (a.trigger === 'completed' && questions.every(i => next.includes(i))) this.#complete(a);
        });
    }

    /** Recover only positions that still refer to the current interaction. */
    interaction(id: string) {
        const module = this.course.activity(id)?.module;
        if (module?.kind !== 'interaction') throw new Error('Unknown interaction.');
        const count = module.sections.length;
        const saved = this.#modules.get(id)?.component ?? {};
        const max = module.form === 'comparison' ? 100 : count - 1;
        const at = typeof saved.at === 'number' && Number.isInteger(saved.at) && saved.at >= 0 && saved.at <= max
            ? saved.at : module.form === 'comparison' ? 50 : 0;
        const indices = module.sections.map((_, i) => i);
        const seen = indices.filter(i => Array.isArray(saved.seen) && saved.seen.includes(i));
        const values = module.form === 'sequence' ? indices.reverse() : indices.map(() => -1);
        if (Array.isArray(saved.values) && saved.values.length === count &&
            saved.values.every(v => Number.isInteger(v) && v >= (module.form === 'sequence' ? 0 : -1) && v < count)
            && (module.form !== 'sequence' || new Set(saved.values).size === count)) {
            return { at, seen, values: [...saved.values] as number[] };
        }
        return { at, seen, values };
    }

    interact(id: string, index: number, target?: number) {
        this.#interact(id, a => {
            const m = a.module;
            if (m.kind !== 'interaction' || !Number.isInteger(index)) return;
            const state = this.interaction(id);
            const { values, seen } = state;
            let complete = false;
            if (m.form === 'comparison') {
                if (index < 0 || index > 100) return;
                state.at = index;
                complete = true;
            } else if (!m.sections[index]) return;
            else if (m.form === 'sequence' || m.form === 'zones') {
                if (target === undefined || !Number.isInteger(target) || !m.sections[target]) return;
                if (m.form === 'sequence') values.splice(target, 0, ...values.splice(index, 1));
                else values[index] = target;
                complete = values.every((v, i) => m.form === 'sequence' ? i === v :
                    m.sections[v]?.zone === m.sections[i].zone);
            } else {
                state.at = index;
                if (!seen.includes(index)) seen.push(index);
                if (m.form === 'checklist' || m.form === 'reveal') values[index] = values[index] === 0 ? -1 : 0;
                complete = m.form === 'checklist' ? values.every(v => v === 0) : seen.length === m.sections.length;
            }
            this.#modules.set(id, { component: state });
            if (complete && a.trigger === 'completed') this.#complete(a);
        });
    }

    /** Shows or hides a disclosure. A text activity has the one section 0. */
    toggle(activityId: string, section: number) {
        this.#interact(activityId, a => {
            const data = this.#modules.get(activityId) ?? {};
            if ((a.module.kind === 'text' || a.module.kind === 'formatted') && a.module.summary && section === 0) {
                const open = data.open !== true;
                this.#modules.set(activityId, { open });
                if (open && a.trigger === 'open') this.#complete(a);
            } else if ((a.module.kind === 'accordion' || a.module.kind === 'hotspots') && section >= 0 && section < a.module.sections.length) {
                const open = Array.isArray(data.open) ? data.open : [];
                const next = open.includes(section) ? open.filter(i => i !== section) : [...open, section];
                const seen = [...new Set([...data.seen ?? [], ...next])];
                this.#modules.set(activityId, { open: next, seen });
                if (a.trigger === 'open' && seen.length === a.module.sections.length) this.#complete(a);
            }
        });
    }

    /** The card shown, the cards turned over and the cards the learner says they know. */
    cards(activityId: string): { at: number; seen: number[]; known: number[] } {
        const kept = this.#modules.get(activityId)?.component as { at?: unknown; seen?: unknown; known?: unknown } | undefined;
        const positions = (list: unknown) => Array.isArray(list) ? list.filter((i): i is number => Number.isInteger(i)) : [];
        return {
            at: typeof kept?.at === 'number' && kept.at >= 0 ? kept.at : 0,
            seen: positions(kept?.seen), known: positions(kept?.known),
        };
    }

    /** Changes what is kept of a set of cards. Turning every card completes it, whatever is known. */
    card(activityId: string, index: number, change: { turned?: boolean; known?: boolean } = {}) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'flashcards' || index < 0 || index >= a.module.sections.length) return;
            const now = this.cards(activityId);
            const sorted = (list: number[]) => [...new Set(list)].sort((x, y) => x - y);
            const seen = change.turned ? sorted([...now.seen, index]) : now.seen;
            const known = change.known === undefined ? now.known
                : change.known ? sorted([...now.known, index]) : now.known.filter(i => i !== index);
            this.#modules.set(activityId, { component: { at: index, seen, known } });
            if (a.trigger === 'completed' && seen.length === a.module.sections.length) this.#complete(a);
        });
    }

    /** The step a scenario is at. */
    step(activityId: string): number {
        const kept = this.#modules.get(activityId)?.component as { at?: unknown } | undefined;
        return typeof kept?.at === 'number' && kept.at >= 0 ? kept.at : 0;
    }

    /** Moves a scenario to a step a choice leads to, or back to its start. Reaching an ending completes it. */
    choose(activityId: string, to: number) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'scenario') return;
            const now = a.module.steps[this.step(activityId)];
            const step = a.module.steps[to];
            if (!step || to !== 0 && !now?.choices.some(c => c.to === to)) return;
            this.#modules.set(activityId, { component: { at: to } });
            if (a.trigger === 'completed' && !step.choices.length) this.#complete(a);
        });
    }

    /** Shows one tab. The one that was showing counts as visited too. */
    tab(activityId: string, index: number) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'tabs' && a.module.kind !== 'process' && a.module.kind !== 'carousel' || index < 0 || index >= a.module.sections.length) return;
            const data = this.#modules.get(activityId) ?? {};
            const shown = Array.isArray(data.open) ? data.open[0] ?? 0 : 0;
            const seen = [...new Set([...data.seen ?? [], shown, index])];
            this.#modules.set(activityId, { open: [index], seen });
            if (a.trigger === 'open' && seen.length === a.module.sections.length) this.#complete(a);
        });
    }

    /** Whether everything it asks has an answer. */
    isAnswered(activityId: string) {
        const activity = this.course.activity(activityId);
        return !!activity && answered(activity, this.selected(activityId));
    }

    /** Sends a survey. Nothing is right or wrong. */
    respond(activityId: string) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'survey' || !answered(a, this.selected(activityId))) return;
            this.#modules.set(activityId, { submitted: true });
            this.#complete(a);
        });
    }

    select(activityId: string, selected: readonly number[]) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'question' && a.module.kind !== 'survey' || this.isSubmitted(activityId)) return;
            if (a.graded && this.awaitsStart) return;
            const clean = valid(a, selected);
            if (clean.length) this.#answers.set(activityId, clean); else this.#answers.delete(activityId);
        });
    }

    /** Practice: checking one question never touches the score. */
    check(activityId: string) {
        this.#interact(activityId, a => {
            if (a.module.kind !== 'question' || a.graded || !this.isAnswered(activityId)) return;
            this.#modules.set(activityId, { submitted: true });
            this.#complete(a);
        });
    }

    tryAgain(activityId: string) {
        this.#interact(activityId, a => {
            if (a.graded || !this.isSubmitted(activityId)) return;
            this.#answers.delete(activityId);
            this.#modules.delete(activityId);
        });
    }

    /** Exact-response grading: a question counts only when the selection is the answer key, no more, no less. */
    isCorrect(activityId: string) {
        const module = this.course.activity(activityId)?.module;
        if (module?.kind !== 'question') return false;
        return isRight(module, this.selected(activityId));
    }

    get rules() { return this.course.source.assessment?.rules; }
    /** A timed assessment that has not been started. Its questions cannot be answered yet. */
    get awaitsStart() { return !!this.rules?.minutes && this.#state.elapsed === undefined; }
    get timeAllowed() { return (this.rules?.minutes ?? 0) * (this.#state.extended ? 90 : 60); }
    get timeLeft() { return Math.max(0, this.timeAllowed - (this.#state.elapsed ?? 0) - this.#uncounted); }

    startTimer(extended = false) {
        if (!this.awaitsStart || !this.assessment?.remaining) return;
        this.#change(() => {
            this.#state.elapsed = 0;
            this.#state.extended = extended && this.rules!.extraTime;
        });
    }

    /** A second of a timed submission has passed. Saved every few seconds, and submitted when none are left. */
    passTime(seconds = 1) {
        if (this.pending || this.#stopped || this.#state.elapsed === undefined || !this.rules?.minutes) return;
        if (this.assessment!.submitted || !this.assessment!.remaining) return;
        this.#uncounted += seconds;
        const out = this.timeLeft === 0;
        if (!out && this.#uncounted < 15) return this.#notify();
        const used = Math.floor(this.#uncounted);
        this.#uncounted -= used;
        this.#change(() => { this.#state.elapsed! += used; });
        if (out) this.submit(true);
    }

    /** The order choices are shown in: the author's, or one that this attempt keeps. */
    order(activityId: string, count: number): number[] {
        const places = Array.from({ length: count }, (_, i) => i);
        if (!this.rules?.shuffle) return places;
        const rank = (i: number) => {
            let hash = 2166136261;
            for (const c of `${this.#state.attemptId}:${activityId}:${i}`)
                hash = Math.imul(hash ^ c.charCodeAt(0), 16777619) >>> 0;
            return hash;
        };
        return places.sort((a, b) => rank(a) - rank(b));
    }

    get assessment() {
        const { questions, course: { source } } = this;
        if (!source.assessment) return null;
        const submitted = questions.every(q => this.isSubmitted(q.id));
        const done = questions.filter(q => this.isAnswered(q.id)).length;
        const correct = submitted ? questions.filter(q => this.isCorrect(q.id)).length : 0;
        const remaining = Math.max(0, source.assessment.maxSubmissions - this.#state.submissions);
        return {
            total: questions.length, answered: done, submitted, correct,
            percent: submitted ? this.#score(questions) : null,
            passPercent: source.assessment.passPercent, remaining,
            canSubmit: !submitted && remaining > 0 && done === questions.length && !this.awaitsStart
                && questions.every(q => this.unlocked(q.id)),
            canRetry: submitted && remaining > 0,
        };
    }

    /** @param expired Time is up: what is not answered counts as wrong. */
    submit(expired = false) {
        const assessment = this.assessment;
        if (!assessment || !(assessment.canSubmit || expired && !assessment.submitted && assessment.remaining > 0)) return;
        this.#change(() => {
            const { questions } = this;
            for (const question of questions) this.#modules.set(question.id, { submitted: true });
            const answers = questions.map(q =>
                ({ activityId: q.id, selected: [...this.selected(q.id)], correct: this.isCorrect(q.id) }));
            const percent = this.#score(questions);
            this.#state.submissions++;
            const best = Math.max(percent, this.#state.bestPercent ?? 0);
            this.#state.bestPercent = best;
            this.#emit({ type: 'answersSubmitted', submission: this.#state.submissions, answers });
            this.#emit({ type: 'scoreChanged', percent, bestPercent: best });
            for (const question of questions) this.#complete(question);
        });
    }

    #score(questions: Activity[]): number {
        const rules = this.rules;
        let earned = 0, possible = 0;
        for (const question of questions) {
            const points = rules?.weights.find(w => w.question === question.id)?.points ?? 1;
            possible += points;
            earned += points * (rules?.partial ? this.#credit(question.id) : this.isCorrect(question.id) ? 1 : 0);
        }
        return earned * 100 / possible;
    }

    // How much of a question is right, from 0 to 1. Only what has parts can be partly right.
    #credit(activityId: string): number {
        const module = this.course.activity(activityId)?.module;
        if (module?.kind !== 'question') return 0;
        const selected = this.selected(activityId);
        if (module.form === 'choice' && module.multiple) {
            const hits = selected.filter(i => module.correct.includes(i)).length;
            return Math.max(0, hits - (selected.length - hits)) / module.correct.length;
        }
        if (module.form === 'assign')
            return module.correct.filter((at, i) => selected[i] === at).length / module.correct.length;
        return this.isCorrect(activityId) ? 1 : 0;
    }

    /** Clears the graded answers for another submission. The best score and completed activities stay. */
    retry() {
        if (!this.assessment?.canRetry) return;
        this.#uncounted = 0;
        this.#change(() => {
            delete this.#state.elapsed;
            delete this.#state.extended;
            for (const question of this.questions) {
                this.#answers.delete(question.id);
                this.#modules.delete(question.id);
            }
        });
    }

    suspend() {
        if (this.pending || this.#stopped) return;
        this.#change(() => this.#emit({ type: 'suspended' }));
        this.#stopped = true;
        this.#notify();
    }

    resume() {
        if (this.pending || !this.#stopped) return;
        this.#stopped = false;
        this.#change(() => this.#emit({ type: 'resumed' }));
    }

    exit() {
        if (this.pending || this.#stopped) return;
        this.#change(() => this.#emit({ type: 'exited' }));
        this.#stopped = true;
        this.#notify();
    }

    // A locked part does not wait for what this attempt is not asked.
    #counted(): ReadonlySet<string> {
        return this.#left.size ? new Set([...this.#done, ...this.#left]) : this.#done;
    }

    #required() { return this.course.required.filter(a => this.isAsked(a.id)); }

    // Fills each bank's draw: first with what was preferred, such as what was drawn before, then by chance.
    #draw(preferred: readonly string[]) {
        this.#drawn.clear();
        this.#left.clear();
        for (const bank of this.course.source.assessment?.draws ?? []) {
            const first = preferred.filter(id => bank.questions.includes(id));
            const rest = shuffled(bank.questions.filter(id => !first.includes(id)));
            const taken = new Set([...first, ...rest].slice(0, bank.count));
            for (const id of bank.questions) (taken.has(id) ? this.#drawn : this.#left).add(id);
        }
    }

    #empty(): SessionState {
        this.#draw([]);
        return {
            schemaVersion: contractVersion, courseId: this.course.source.courseId, revision: this.course.source.revision,
            attemptId: this.newId(), sequence: 0, bookmark: null, completion: 'incomplete', success: 'unknown',
            completedActivities: [], responses: [], submissions: 0, bestPercent: null, moduleStates: [],
        };
    }

    // Keeps only what still resolves in this revision, then works out the outcome again from what is left.
    #restore(saved: SessionState) {
        const { course } = this;
        // An attempt keeps its questions. One saved before the banks keeps what it had answered.
        this.#draw([...saved.drawn ?? [], ...saved.responses.map(r => r.activityId)]);
        for (const id of saved.completedActivities) if (course.activity(id)) this.#done.add(id);
        for (const { activityId, selected } of saved.responses) {
            const activity = course.activity(activityId);
            if (activity?.module.kind !== 'question' && activity?.module.kind !== 'survey') continue;
            const clean = valid(activity, selected);
            // A selection that lost a choice is no longer the answer the learner gave.
            if (clean.length === selected.length && clean.length) this.#answers.set(activityId, clean);
        }
        for (const { activityId, schemaVersion, data } of saved.moduleStates) {
            const activity = course.activity(activityId);
            if (!activity || activity.node.activity!.schemaVersion !== schemaVersion) continue;
            const kept = data as ModuleData;
            if (activity.module.kind === 'question' || activity.module.kind === 'survey') {
                if (kept.submitted === true && this.#answers.has(activityId)) this.#modules.set(activityId, { submitted: true });
            } else if (activity.module.kind === 'component' || activity.module.kind === 'interaction' || activity.module.kind === 'interactive'
                || activity.module.kind === 'flashcards' || activity.module.kind === 'scenario') {
                if (kept.component) this.#modules.set(activityId, { component: kept.component });
            } else if (activity.module.kind === 'text' || activity.module.kind === 'formatted') {
                this.#modules.set(activityId, { open: kept.open === true });
            } else if (activity.module.kind === 'accordion' || activity.module.kind === 'hotspots' || activity.module.kind === 'tabs' || activity.module.kind === 'process' || activity.module.kind === 'carousel') {
                const count = activity.module.sections.length;
                const sections = (list: unknown) => Array.isArray(list)
                    ? list.filter((i): i is number => Number.isInteger(i) && i >= 0 && i < count) : [];
                this.#modules.set(activityId, { open: sections(kept.open), seen: sections(kept.seen) });
            }
        }
        // A changed assessment cannot be shown half submitted.
        if (!this.questions.every(q => this.#modules.get(q.id)?.submitted))
            for (const question of course.questions) this.#modules.delete(question.id);

        const bookmark = saved.bookmark && course.pages.some(p => p.id === saved.bookmark!.pageId)
            && this.unlocked(saved.bookmark.pageId) ? saved.bookmark : null;
        const node = bookmark?.nodeId ? course.activity(bookmark.nodeId) : undefined;
        this.#state = {
            ...this.#state,
            attemptId: saved.attemptId,
            sequence: Math.max(0, saved.sequence),
            bookmark: bookmark && { pageId: bookmark.pageId, nodeId: node?.pageId === bookmark.pageId ? node.id : null },
            submissions: Math.max(0, saved.submissions),
            bestPercent: saved.bestPercent,
            ...saved.elapsed !== undefined && { elapsed: Math.max(0, saved.elapsed), extended: saved.extended === true },
        };
        this.#state.completion = this.#completionNow();
        this.#state.success = this.#successNow();
    }

    #completionNow(): SessionState['completion'] {
        const required = this.#required(), { questions } = this.course;
        return required.length && required.every(a => this.#done.has(a.id))
            && (!questions.length || this.#state.submissions > 0) ? 'completed' : 'incomplete';
    }

    #successNow(): SessionState['success'] {
        const pass = this.course.source.assessment?.passPercent;
        const best = this.#state.bestPercent;
        return pass === undefined || best === null ? 'unknown' : best >= pass ? 'passed' : 'failed';
    }

    #open(activityId: string): Activity | undefined {
        const activity = this.course.activity(activityId);
        return activity && !this.pending && !this.#stopped && this.isAsked(activityId) && this.unlocked(activityId)
            ? activity : undefined;
    }

    // Working with a component moves the bookmark to it.
    #interact(activityId: string, work: (activity: Activity) => void) {
        const activity = this.#open(activityId);
        if (!activity) return;
        this.#change(() => {
            this.#locate(activity.pageId, activity.id);
            work(activity);
        });
    }

    #locate(pageId: string, nodeId: string | null) {
        const current = this.#state.bookmark;
        if (current?.pageId === pageId && current.nodeId === nodeId) return;
        this.#state.bookmark = { pageId, nodeId };
        this.#emit({ type: 'locationChanged', bookmark: { pageId, nodeId } });
    }

    #complete(activity: Activity) {
        if (this.#done.has(activity.id)) return;
        this.#done.add(activity.id);
        this.#emit({ type: 'activityCompleted', activityId: activity.id });
    }

    #change(work: () => void) {
        if (this.pending || this.#stopped) return;
        const before = JSON.stringify(this.snapshot());
        work();
        const success = this.#successNow(), completion = this.#completionNow();
        if (success !== this.#state.success) this.#emit({ type: 'successChanged', success: this.#state.success = success });
        if (completion !== this.#state.completion)
            this.#emit({ type: 'completionChanged', completion: this.#state.completion = completion });
        if (JSON.stringify(this.snapshot()) === before) return;
        this.sink.state?.(this.snapshot());
        this.#notify();
    }

    #emit(body: Body) {
        const { courseId, revision } = this.course.source;
        const { type, ...rest } = body;
        this.sink.event?.({
            type, schemaVersion: contractVersion, courseId, revision,
            attemptId: this.#state.attemptId, sequence: ++this.#state.sequence, ...rest,
        } as LearnerEvent);
    }

    #notify() {
        for (const listener of this.#listeners) listener();
    }
}

function shuffled<T>(items: T[]): T[] {
    const random = crypto.getRandomValues(new Uint32Array(items.length));
    for (let i = items.length - 1; i > 0; i--) {
        const j = random[i]! % (i + 1);
        [items[i], items[j]] = [items[j]!, items[i]!];
    }
    return items;
}

// Not crypto.randomUUID, which a course served over plain http does not get.
function randomId(): string {
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = bytes[6]! & 0x0f | 0x40;
    bytes[8] = bytes[8]! & 0x3f | 0x80;
    const hex = [...bytes].map(b => b.toString(16).padStart(2, '0')).join('');
    return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

// Keeps what can be an answer to the activity. An empty list is no answer.
function valid(activity: Activity, selected: readonly number[]): number[] {
    const { module } = activity;
    if (module.kind === 'survey') return rows(selected, module.choices.length, module.options.length);
    if (module.kind !== 'question') return [];
    const whole = selected.filter(i => Number.isInteger(i));
    const inside = (count: number) => [...new Set(whole)].filter(i => i >= 0 && i < count).sort((a, b) => a - b);
    switch (module.form) {
        case 'choice': return module.multiple ? inside(module.choices.length) : inside(module.choices.length).slice(0, 1);
        case 'pin': return inside(module.places.length).slice(0, 1);
        case 'text': case 'number': return trimmed(whole, 60);
        case 'blanks': return trimmed(whole, module.accepted.length * 31);
        case 'assign': return rows(whole, module.choices.length, module.options.length);
        case 'order':
            return whole.length === module.choices.length && inside(module.choices.length).length === whole.length
                ? [...whole] : [];
    }
}

// One answer or -1 for each row, or nothing when no row is answered.
function rows(selected: readonly number[], count: number, options: number): number[] {
    if (selected.length !== count || !selected.every(i => Number.isInteger(i) && i >= -1 && i < options)) return [];
    return selected.some(i => i >= 0) ? [...selected] : [];
}

function trimmed(codes: number[], most: number): number[] {
    const kept = codes.filter(c => c === 10 || c >= 32 && c <= 0x10ffff).slice(0, most);
    return kept.some(c => c > 32) ? kept : [];
}

export const typed = (selected: readonly number[]) => String.fromCodePoint(...selected);
export const codes = (text: string) => [...text].map(c => c.codePointAt(0)!);

function answered(activity: Activity, selected: readonly number[]): boolean {
    const { module } = activity;
    if (!selected.length) return false;
    if (module.kind === 'survey' || module.kind === 'question' && module.form === 'assign')
        return selected.every(i => i >= 0);
    if (module.kind === 'question' && module.form === 'blanks') {
        const gaps = typed(selected).split('\n');
        return gaps.length === module.accepted.length && gaps.every(g => g.trim() !== '');
    }
    return true;
}

// Exact-response grading. Typed answers ignore stray spaces, and capitals unless the author minds them.
function isRight(module: Extract<Activity['module'], { kind: 'question' }>, selected: readonly number[]): boolean {
    const same = (given: string, accepted: string[]) => {
        const plain = (text: string) => {
            const tidy = text.normalize('NFC').trim().replace(/\s+/g, ' ');
            return module.exactCase ? tidy : tidy.toLowerCase();
        };
        return accepted.some(a => plain(a) === plain(given));
    };
    switch (module.form) {
        case 'choice':
            return selected.length === module.correct.length && module.correct.every(i => selected.includes(i));
        case 'pin': case 'assign': case 'order':
            return selected.length === module.correct.length && module.correct.every((at, i) => selected[i] === at);
        case 'text': return same(typed(selected), module.accepted[0]!);
        case 'blanks': {
            const gaps = typed(selected).split('\n');
            return gaps.length === module.accepted.length && module.accepted.every((a, i) => same(gaps[i]!, a));
        }
        case 'number': {
            const text = typed(selected).trim().replace(',', '.');
            const value = Number(text);
            // Half a millionth of the value allows for how a decimal is held.
            return text !== '' && Number.isFinite(value)
                && Math.abs(value - module.value) <= module.tolerance + Math.abs(module.value) * 5e-7;
        }
    }
}
