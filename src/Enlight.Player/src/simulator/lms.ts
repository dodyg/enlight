// A stand-in LMS, for authors and checks. It is never part of a package. It keeps one learner's record, holds the
// adapter to the data model's types and limits, and can be told to fail. Each edition describes its own API.
type Attempt = { [name: string]: string };

export type Simulated = {
    api: string;
    calls: Record<'initialize' | 'finish' | 'commit' | 'get' | 'set' | 'lastError' | 'errorString' | 'diagnostic', string>;
    errors: Record<string, string>;
    codes: Record<'again' | 'refused' | 'finishEarly' | 'commitEarly' | 'commitFailed' | 'getEarly' | 'setEarly'
        | 'unknown' | 'unset' | 'writeOnly' | 'readOnly' | 'badValue', string>;
    writable: Record<string, (value: string) => boolean>;
    writeOnly: string[];
    /** The record of a learner who has not started. */
    fresh(): Attempt;
    entry: string;
    exit: string;
};

export function simulate(edition: Simulated) {
    const element = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
    const stage = element('stage');
    const list = element('log');
    const sco = new URLSearchParams(location.search).get('sco') ?? '';

    const lms = {
        /** What has been committed, as a real LMS keeps it. */
        record: edition.fresh(),
        /** Every call in order, with its result. Suspend data is logged by its length alone. */
        calls: [] as string[],
        /** Set to make the next commits or the next start fail. */
        failCommit: false, failInitialize: false,
        /** Ends the launch and opens the SCO again with what was committed. */
        relaunch() { launch(); },
        /** Forgets the attempt. */
        reset() { close(); lms.record = edition.fresh(); lms.calls.length = 0; list.replaceChildren(); launch(); },
    };
    (window as unknown as { enlightLms: typeof lms }).enlightLms = lms;

    let pending: Attempt = {};
    let running = false;
    let error = '0';

    function note(call: string, result: string) {
        lms.calls.push(`${call} -> ${result}${error === '0' ? '' : ` (${error})`}`);
        const line = document.createElement('li');
        line.textContent = lms.calls[lms.calls.length - 1]!;
        list.append(line);
    }
    const answer = (call: string, code: string, result = code === '0' ? 'true' : 'false') => {
        error = code;
        note(call, result);
        return result;
    };
    const commit = () => {
        lms.record = { ...lms.record, ...pending };
        pending = {};
    };
    const logged = (name: string, value: string) => name === 'cmi.suspend_data' ? `${value.length} characters` : value;
    const { calls, codes } = edition;

    const api = {
        [calls.initialize]: (_: string) =>
            answer(calls.initialize, running ? codes.again : lms.failInitialize ? codes.refused : (running = true, '0')),
        [calls.finish]: (_: string) => {
            if (!running) return answer(calls.finish, codes.finishEarly);
            running = false;
            commit();
            return answer(calls.finish, '0');
        },
        [calls.commit]: (_: string) => {
            if (!running) return answer(calls.commit, codes.commitEarly);
            if (lms.failCommit) return answer(calls.commit, codes.commitFailed);
            commit();
            return answer(calls.commit, '0');
        },
        [calls.get]: (name: string) => {
            const value = pending[name] ?? lms.record[name];
            const code = !running ? codes.getEarly : edition.writeOnly.includes(name) ? codes.writeOnly
                : value !== undefined ? '0' : edition.writable[name] ? codes.unset : codes.unknown;
            error = code;
            note(`${calls.get} ${name}`, code === '0' ? logged(name, value!) : '');
            return code === '0' ? value! : '';
        },
        [calls.set]: (name: string, value: string) => {
            const call = `${calls.set} ${name}=${logged(name, value)}`;
            if (!running) return answer(call, codes.setEarly);
            const rule = edition.writable[name];
            if (!rule) return answer(call, name in lms.record ? codes.readOnly : codes.unknown);
            if (!rule(value)) return answer(call, codes.badValue);
            pending[name] = value;
            return answer(call, '0');
        },
        [calls.lastError]: () => error,
        [calls.errorString]: (code: string) => edition.errors[code] ?? '',
        [calls.diagnostic]: (code: string) => edition.errors[code] ?? '',
    };
    (window as unknown as Record<string, typeof api>)[edition.api] = api;

    let frame: HTMLIFrameElement | null = null;
    // The SCO may commit and finish as it closes.
    function close() {
        frame?.contentWindow?.dispatchEvent(new PageTransitionEvent('pagehide'));
        frame?.remove();
        frame = null;
    }

    function launch() {
        close();
        running = false;
        pending = {};
        error = '0';
        const exit = lms.record[edition.exit];
        if (exit !== undefined) lms.record[edition.entry] = exit === 'suspend' ? 'resume' : '';
        frame = document.createElement('iframe');
        frame.title = 'Launched course';
        frame.src = sco;
        stage.append(frame);
    }

    element('relaunch').addEventListener('click', () => lms.relaunch());
    element('reset').addEventListener('click', () => lms.reset());
    element<HTMLInputElement>('fail').addEventListener('change', e => { lms.failCommit = (e.target as HTMLInputElement).checked; });
    launch();
}
