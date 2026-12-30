// The SCORM 1.2 face of the simulator.
import { simulate } from './lms.js';

const statuses = ['passed', 'completed', 'failed', 'incomplete', 'browsed'];
const decimal = (v: string) => v === '' || /^\d{1,3}(\.\d+)?$/.test(v) && Number(v) <= 100;

simulate({
    api: 'API',
    calls: {
        initialize: 'LMSInitialize', finish: 'LMSFinish', commit: 'LMSCommit', get: 'LMSGetValue', set: 'LMSSetValue',
        lastError: 'LMSGetLastError', errorString: 'LMSGetErrorString', diagnostic: 'LMSGetDiagnostic',
    },
    errors: {
        '0': 'No error', '101': 'General exception', '201': 'Invalid argument', '301': 'Not initialized',
        '401': 'Not implemented', '403': 'Element is read only', '404': 'Element is write only',
        '405': 'Incorrect data type',
    },
    codes: {
        again: '101', refused: '101', finishEarly: '301', commitEarly: '301', commitFailed: '101', getEarly: '301',
        setEarly: '301', unknown: '401', unset: '401', writeOnly: '404', readOnly: '403', badValue: '405',
        readFailed: '101',
    },
    writable: {
        'cmi.core.lesson_location': v => v.length <= 255,
        'cmi.core.lesson_status': v => statuses.includes(v),
        'cmi.core.score.raw': decimal, 'cmi.core.score.min': decimal, 'cmi.core.score.max': decimal,
        'cmi.core.session_time': v => /^\d{2,4}:[0-5]\d:[0-5]\d(\.\d{1,2})?$/.test(v),
        'cmi.core.exit': v => ['', 'time-out', 'suspend', 'logout'].includes(v),
        'cmi.interactions.n.id': v => v.length > 0 && !/\s/.test(v),
        'cmi.interactions.n.type': v => ['choice', 'fill-in', 'numeric', 'matching', 'sequencing'].includes(v),
        'cmi.interactions.n.student_response': v => v.length <= 4000,
        'cmi.interactions.n.result': v => ['correct', 'wrong'].includes(v),
        'cmi.suspend_data': v => v.length <= 4096,
    },
    writeOnly: ['cmi.core.session_time', 'cmi.core.exit'],
    fresh: () => ({
        'cmi.core.lesson_status': 'not attempted', 'cmi.core.entry': 'ab-initio', 'cmi.core.lesson_mode': 'normal',
        'cmi.core.lesson_location': '', 'cmi.suspend_data': '', 'cmi.core.score.raw': '',
    }),
    entry: 'cmi.core.entry',
    exit: 'cmi.core.exit',
    mode: 'cmi.core.lesson_mode',
});
