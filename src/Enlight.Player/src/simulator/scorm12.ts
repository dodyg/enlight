// A stand-in LMS for SCORM 1.2, for authors and checks. It is never part of a package. It keeps one learner's
// record, holds the adapter to the data model's types and limits, and can be told to fail.
type Attempt = { [name: string]: string };

const element = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const stage = element('stage');
const list = element('log');
const sco = new URLSearchParams(location.search).get('sco') ?? '';

const errors: Record<string, string> = {
    '0': 'No error', '101': 'General exception', '201': 'Invalid argument', '301': 'Not initialized',
    '401': 'Not implemented', '403': 'Element is read only', '404': 'Element is write only', '405': 'Incorrect data type',
};
const statuses = ['passed', 'completed', 'failed', 'incomplete', 'browsed', 'not attempted'];
const decimal = (v: string) => v === '' || /^\d{1,3}(\.\d+)?$/.test(v) && Number(v) <= 100;
const writable: Record<string, (value: string) => boolean> = {
    'cmi.core.lesson_location': v => v.length <= 255,
    'cmi.core.lesson_status': v => statuses.slice(0, 5).includes(v),
    'cmi.core.score.raw': decimal, 'cmi.core.score.min': decimal, 'cmi.core.score.max': decimal,
    'cmi.core.session_time': v => /^\d{2,4}:[0-5]\d:[0-5]\d(\.\d{1,2})?$/.test(v),
    'cmi.core.exit': v => ['', 'time-out', 'suspend', 'logout'].includes(v),
    'cmi.suspend_data': v => v.length <= 4096,
};
const writeOnly = ['cmi.core.session_time', 'cmi.core.exit'];

const fresh = (): Attempt => ({
    'cmi.core.lesson_status': 'not attempted', 'cmi.core.entry': 'ab-initio', 'cmi.core.lesson_mode': 'normal',
    'cmi.core.lesson_location': '', 'cmi.suspend_data': '', 'cmi.core.score.raw': '',
});

const lms = {
    /** What has been committed, as a real LMS keeps it. */
    record: fresh(),
    /** Every call in order, with its result. Suspend data is logged by its length alone. */
    calls: [] as string[],
    /** Set to make the next commits or the next start fail. */
    failCommit: false, failInitialize: false,
    /** Ends the launch and opens the SCO again with what was committed. */
    relaunch() { launch(); },
    /** Forgets the attempt. */
    reset() { close(); lms.record = fresh(); lms.calls.length = 0; list.replaceChildren(); launch(); },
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

const api = {
    LMSInitialize: (_: string) => answer('LMSInitialize', running || lms.failInitialize ? '101' : (running = true, '0')),
    LMSFinish: (_: string) => {
        if (!running) return answer('LMSFinish', '301');
        running = false;
        lms.record = { ...lms.record, ...pending };
        pending = {};
        return answer('LMSFinish', '0');
    },
    LMSCommit: (_: string) => {
        if (!running) return answer('LMSCommit', '301');
        if (lms.failCommit) return answer('LMSCommit', '101');
        lms.record = { ...lms.record, ...pending };
        pending = {};
        return answer('LMSCommit', '0');
    },
    LMSGetValue: (name: string) => {
        const call = `LMSGetValue ${name}`;
        const value = pending[name] ?? lms.record[name];
        const code = !running ? '301' : writeOnly.includes(name) ? '404' : value === undefined ? '401' : '0';
        error = code;
        note(call, code === '0' ? (name === 'cmi.suspend_data' ? `${value!.length} characters` : value!) : '');
        return code === '0' ? value! : '';
    },
    LMSSetValue: (name: string, value: string) => {
        const call = `LMSSetValue ${name}=${name === 'cmi.suspend_data' ? `${value.length} characters` : value}`;
        if (!running) return answer(call, '301');
        const rule = writable[name];
        if (!rule) return answer(call, name in lms.record ? '403' : '401');
        if (!rule(value)) return answer(call, '405');
        pending[name] = value;
        return answer(call, '0');
    },
    LMSGetLastError: () => error,
    LMSGetErrorString: (code: string) => errors[code] ?? '',
    LMSGetDiagnostic: (code: string) => errors[code] ?? '',
};
(window as unknown as { API: typeof api }).API = api;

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
    const exit = lms.record['cmi.core.exit'];
    if (exit !== undefined) lms.record['cmi.core.entry'] = exit === 'suspend' ? 'resume' : '';
    frame = document.createElement('iframe');
    frame.title = 'Launched course';
    frame.src = sco;
    stage.append(frame);
}

element('relaunch').addEventListener('click', () => lms.relaunch());
element('reset').addEventListener('click', () => lms.reset());
element<HTMLInputElement>('fail').addEventListener('change', e => { lms.failCommit = (e.target as HTMLInputElement).checked; });
launch();
