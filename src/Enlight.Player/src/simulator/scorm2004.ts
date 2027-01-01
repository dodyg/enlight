// The SCORM 2004 4th Edition face of the simulator.
import { simulate } from './lms.js';

const real = (low: number, high: number) => (v: string) =>
    /^-?\d+(\.\d{1,7})?$/.test(v) && Number(v) >= low && Number(v) <= high;
const any = real(-Number.MAX_VALUE, Number.MAX_VALUE);

simulate({
    api: 'API_1484_11',
    calls: {
        initialize: 'Initialize', finish: 'Terminate', commit: 'Commit', get: 'GetValue', set: 'SetValue',
        lastError: 'GetLastError', errorString: 'GetErrorString', diagnostic: 'GetDiagnostic',
    },
    errors: {
        '0': 'No error', '102': 'General initialization failure', '103': 'Already initialized',
        '112': 'Termination before initialization', '122': 'Retrieve data before initialization',
        '132': 'Store data before initialization',
        '301': 'General get failure', '142': 'Commit before initialization',
        '391': 'General commit failure', '401': 'Undefined data model element',
        '403': 'Data model element value not initialized', '404': 'Data model element is read only',
        '405': 'Data model element is write only', '406': 'Data model element type mismatch',
    },
    codes: {
        again: '103', refused: '102', finishEarly: '112', commitEarly: '142', commitFailed: '391', getEarly: '122',
        setEarly: '132', unknown: '401', unset: '403', writeOnly: '405', readOnly: '404', badValue: '406',
        readFailed: '301',
    },
    writable: {
        'cmi.location': v => v.length <= 1000,
        'cmi.completion_status': v => ['completed', 'incomplete', 'not attempted', 'unknown'].includes(v),
        'cmi.success_status': v => ['passed', 'failed', 'unknown'].includes(v),
        'cmi.score.raw': any, 'cmi.score.min': any, 'cmi.score.max': any, 'cmi.score.scaled': real(-1, 1),
        'cmi.session_time': v => /^PT(\d+H)?(\d+M)?(\d+(\.\d{1,2})?S)?$/.test(v),
        'cmi.exit': v => ['', 'time-out', 'suspend', 'logout', 'normal'].includes(v),
        'cmi.interactions.n.id': v => v.length > 0 && !/\s/.test(v),
        'cmi.interactions.n.type': v => ['choice', 'fill-in', 'numeric', 'matching', 'sequencing'].includes(v),
        'cmi.interactions.n.learner_response': v => v.length <= 4000,
        'cmi.interactions.n.result': v => ['correct', 'incorrect'].includes(v),
        'cmi.suspend_data': v => v.length <= 64_000,
    },
    writeOnly: ['cmi.session_time', 'cmi.exit'],
    fresh: () => ({
        'cmi.completion_status': 'unknown', 'cmi.success_status': 'unknown', 'cmi.entry': 'ab-initio',
        'cmi.mode': 'normal',
    }),
    entry: 'cmi.entry',
    exit: 'cmi.exit',
    mode: 'cmi.mode',
});
