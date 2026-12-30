// The player contract in docs/player-contract.md, version 1. Keep in step with src/Enlight.Contracts/Learner.cs.
export const contractVersion = 1;

export class ContractError extends Error {
    override name = 'ContractError';
}

// Throws unless the value fits. T only records what fitting means, so that the types follow the checks.
type Check<T> = ((value: unknown, at: string) => void) & { readonly fits?: T };
type Shape = Record<string, Check<unknown>>;
type Infer<C> = C extends Check<infer T> ? T : never;
type Obj<S extends Shape> = { [K in keyof S as S[K] extends { maybe: true } ? never : K]: Infer<S[K]> }
    & { [K in keyof S as S[K] extends { maybe: true } ? K : never]?: Infer<S[K]> };
export type Data = { [name: string]: unknown };

function fail(at: string): never {
    throw new ContractError(`Invalid player contract document at ${at}.`);
}
function check<T>(test: (value: unknown) => boolean): Check<T> {
    return (value, at) => { if (!test(value)) fail(at); };
}
const isObject = (value: unknown): value is Data =>
    typeof value === 'object' && value !== null && !Array.isArray(value);

const text = check<string>(v => typeof v === 'string');
const flag = check<boolean>(v => typeof v === 'boolean');
const id = check<string>(v => typeof v === 'string' && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(v));
const integer = check<number>(v => Number.isSafeInteger(v));
const int32 = check<number>(v => Number.isInteger(v) && (v as number) >= -2147483648 && (v as number) <= 2147483647);
const number = check<number>(v => Number.isFinite(v));
const data = check<Data>(isObject);
const version = check<1>(v => v === contractVersion);
function oneOf<const T extends string>(...values: T[]): Check<T> {
    return check(v => values.includes(v as T));
}
function list<T>(item: Check<T>): Check<T[]> {
    return (value, at) => {
        if (!Array.isArray(value)) fail(at);
        value.forEach((entry, i) => item(entry, `${at}[${i}]`));
    };
}
function nullable<T>(inner: Check<T>): Check<T | null> {
    return (value, at) => { if (value !== null) inner(value, at); };
}
// Written only when it says something, so it may be absent.
function optional<T>(inner: Check<T>): Check<T> & { readonly maybe: true } {
    return Object.assign((value: unknown, at: string) => inner(value, at), { maybe: true as const });
}
// Every property is required unless optional, null where it may be empty, and no other property is allowed.
function object<S extends Shape>(shape: S): Check<Obj<S>> {
    return (value, at) => {
        if (!isObject(value)) fail(at);
        for (const name of Object.keys(value)) if (!Object.hasOwn(shape, name)) fail(`${at}.${name}`);
        for (const [name, property] of Object.entries(shape)) {
            if (!Object.hasOwn(value, name)) {
                if ('maybe' in property) continue;
                fail(`${at}.${name}`);
            }
            (property as Check<unknown>)(value[name], `${at}.${name}`);
        }
    };
}
function union<V extends Record<string, Shape>, C extends Shape>(common: C, variants: V) {
    type Union = { [K in keyof V]: { type: K } & Obj<C> & Obj<V[K]> }[keyof V];
    const checks = new Map<unknown, Check<unknown>>(Object.entries(variants)
        .map(([type, shape]) => [type, object({ type: text, ...common, ...shape })]));
    return ((value, at) => {
        if (!isObject(value)) fail(at);
        const variant: Check<unknown> = checks.get(value['type']) ?? fail(`${at}.type`);
        variant(value, at);
    }) as Check<Union>;
}

const ids = list(id);
const completion = oneOf('incomplete', 'completed');
const success = oneOf('unknown', 'passed', 'failed');

const activity = object({ moduleId: text, schemaVersion: int32, required: flag, trigger: text, data });
const node = object({
    id, parentId: id, kind: oneOf('group', 'page', 'article', 'block', 'component'), title: text,
    readingOrder: int32, prerequisites: ids, links: ids, assetIds: ids, activity: nullable(activity),
    paired: optional(flag),
});
const asset = object({ id, path: text, sha256: text, mediaType: text });
const draw = object({ count: int32, questions: ids });
const weight = object({ question: id, points: int32 });
const rules = object({ partial: flag, shuffle: flag, minutes: int32, extraTime: flag, weights: list(weight) });
const assessment = object({ questions: ids, passPercent: int32, maxSubmissions: int32, draws: optional(list(draw)), rules: optional(rules) });
const course = object({
    schemaVersion: version, courseId: id, revision: integer, title: text,
    nodes: list(node), assets: list(asset), assessment: nullable(assessment),
});

const bookmark = object({ pageId: id, nodeId: nullable(id) });
const response = object({ activityId: id, selected: list(int32) });
const graded = object({ activityId: id, selected: list(int32), correct: flag });
const moduleState = object({ activityId: id, schemaVersion: int32, data });
const state = object({
    schemaVersion: version, courseId: id, revision: integer, attemptId: id, sequence: integer,
    bookmark: nullable(bookmark), completion, success, completedActivities: ids, responses: list(response),
    submissions: int32, bestPercent: nullable(number), moduleStates: list(moduleState), drawn: optional(ids), elapsed: optional(int32), extended: optional(flag),
});

const event = union(
    { schemaVersion: version, courseId: id, revision: integer, attemptId: id, sequence: integer },
    {
        locationChanged: { bookmark },
        activityCompleted: { activityId: id },
        answersSubmitted: { submission: int32, answers: list(graded) },
        scoreChanged: { percent: number, bestPercent: number },
        completionChanged: { completion },
        successChanged: { success },
        suspended: {},
        resumed: {},
        exited: {},
    });

const envelope = union(
    { schemaVersion: version, courseId: id, revision: integer },
    {
        start: { course, state: nullable(state) },
        suspend: {},
        ready: {},
        event: { event },
        state: { state },
    });

export type LearnerCourse = Infer<typeof course>;
export type LearnerEvent = Infer<typeof event>;
export type SessionState = Infer<typeof state>;
export type Bookmark = Infer<typeof bookmark>;
export type PlayerMessage = Infer<typeof envelope>;

// A message repeats the course and revision of what it carries, so a stale one can be refused unopened.
const message: Check<PlayerMessage> = (input, at) => {
    envelope(input, at);
    const value = input as PlayerMessage;
    const same = (other: { courseId: string; revision: number }) =>
        other.courseId === value.courseId && other.revision === value.revision;
    if (value.type === 'start' && !(same(value.course) && (value.state === null || value.state.courseId === value.courseId))) fail(at);
    if (value.type === 'event' && !same(value.event)) fail(at);
    if (value.type === 'state' && !same(value.state)) fail(at);
};

const documents = { course, event, state, message };
type Documents = { course: LearnerCourse; event: LearnerEvent; state: SessionState; message: PlayerMessage };

/** Reads one contract document. Anything outside version 1 throws ContractError. */
export function parse<K extends keyof Documents>(document: K, json: string): Documents[K] {
    let value: unknown;
    try { value = JSON.parse(json); } catch { fail(document); }
    const validate: Check<unknown> = documents[document];
    validate(value, document);
    return value as Documents[K];
}
