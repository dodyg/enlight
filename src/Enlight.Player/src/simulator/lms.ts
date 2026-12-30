// A stand-in LMS, for authors and checks. It is never part of a package. It keeps one learner's record, holds the
// adapter to the data model's types and limits, and can be told to fail. Each edition describes its own API.
type Attempt = { [name: string]: string };

export type Simulated = {
    api: string;
    calls: Record<'initialize' | 'finish' | 'commit' | 'get' | 'set' | 'lastError' | 'errorString' | 'diagnostic', string>;
    errors: Record<string, string>;
    codes: Record<'again' | 'refused' | 'finishEarly' | 'commitEarly' | 'commitFailed' | 'getEarly' | 'setEarly'
        | 'unknown' | 'unset' | 'writeOnly' | 'readOnly' | 'badValue' | 'readFailed', string>;
    writable: Record<string, (value: string) => boolean>;
    writeOnly: string[];
    /** The record of a learner who has not started. */
    fresh(): Attempt;
    entry: string;
    exit: string;
    mode: string;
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
        /** Makes reading the saved attempt answer empty with an error, and the next launch find no API. */
        failRead: false, noApi: false,
        /** Ends the launch and opens the SCO again with what was committed. */
        relaunch() { launch(); },
        /** Forgets the attempt. */
        reset() { close(); lms.record = edition.fresh(); lms.calls.length = 0; list.replaceChildren(); launch(); },
        /** Launches the SCO again on saved progress that is not readable. */
        damage() { close(); lms.record['cmi.suspend_data'] = 'damaged'; launch(); },
        review(on: boolean) { close(); lms.record[edition.mode] = on ? 'review' : 'normal'; launch(); },
        /** The browser dies: nothing more reaches the LMS, and what was not committed is lost. */
        interrupt() { running = false; pending = {}; frame?.remove(); frame = null; },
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
    // The log can be shown to others, so it never holds what says something of a learner.
    const logged = (name: string, value: string) => name === 'cmi.suspend_data' ? `${value.length} characters`
        : /location|score\.(raw|scaled)|session_time/.test(name) ? '(redacted)' : value;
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
            const value = pending[name] ?? lms.record[name] ?? (name === 'cmi.interactions._count' ? '0' : undefined);
            const code = !running ? codes.getEarly : lms.failRead && name === 'cmi.suspend_data' ? codes.readFailed : edition.writeOnly.includes(name) ? codes.writeOnly
                : value !== undefined ? '0' : edition.writable[name] ? codes.unset : codes.unknown;
            error = code;
            note(`${calls.get} ${name}`, code === '0' ? logged(name, value!) : '');
            return code === '0' ? value! : '';
        },
        [calls.set]: (name: string, value: string) => {
            const call = `${calls.set} ${name}=${logged(name, value)}`;
            if (!running) return answer(call, codes.setEarly);
            // A list element is checked by its pattern, and counted.
            const listed = /^cmi\.interactions\.(\d+)\./.exec(name);
            const rule = edition.writable[name.replace(/\.\d+\./, '.n.')];
            if (listed && rule !== undefined) pending['cmi.interactions._count'] = String(Math.max(
                Number(pending['cmi.interactions._count'] ?? lms.record['cmi.interactions._count'] ?? 0), Number(listed[1]) + 1));
            if (!rule) return answer(call, name in lms.record ? codes.readOnly : codes.unknown);
            if (!rule(value)) return answer(call, codes.badValue);
            pending[name] = value;
            return answer(call, '0');
        },
        [calls.lastError]: () => error,
        [calls.errorString]: (code: string) => edition.errors[code] ?? '',
        [calls.diagnostic]: (code: string) => edition.errors[code] ?? '',
    };
    const host = window as unknown as Record<string, typeof api | undefined>;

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
        host[edition.api] = lms.noApi ? undefined : api;
        const exit = lms.record[edition.exit];
        if (exit !== undefined) lms.record[edition.entry] = exit === 'suspend' ? 'resume' : '';
        frame = document.createElement('iframe');
        frame.title = 'Launched course';
        frame.src = sco;
        stage.append(frame);
    }

    element('relaunch').addEventListener('click', () => lms.relaunch());
    element('reset').addEventListener('click', () => lms.reset());
    const checked = (id: string, apply: (on: boolean) => void) =>
        element<HTMLInputElement>(id).addEventListener('change', e => apply((e.target as HTMLInputElement).checked));
    checked('fail', on => { lms.failCommit = on; });
    checked('fail-read', on => { lms.failRead = on; });
    checked('no-api', on => { lms.noApi = on; lms.relaunch(); });
    checked('review', on => lms.review(on));
    element('damage').addEventListener('click', () => lms.damage());
    element('interrupt').addEventListener('click', () => lms.interrupt());
    element('save-log').addEventListener('click', () => {
        const link = document.createElement('a');
        link.href = URL.createObjectURL(new Blob([lms.calls.join('\n')], { type: 'text/plain' }));
        link.download = 'simulator-log.txt';
        link.click();
        URL.revokeObjectURL(link.href);
    });
    launch();
}
