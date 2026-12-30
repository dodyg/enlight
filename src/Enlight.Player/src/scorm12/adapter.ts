// SCORM 1.2: completion and success are one lesson_status, and the LMS object is `API`.
import type { SessionState } from '../contract.js';
import { deliver } from '../delivery/tracking.js';

// S03: incomplete until all required work is done, whatever the score so far.
const lessonStatus = (s: SessionState) => s.completion !== 'completed' ? 'incomplete'
    : s.success === 'unknown' ? 'completed' : s.success;

// CMITimespan, HHHH:MM:SS.SS.
function duration(milliseconds: number): string {
    const seconds = Math.max(0, milliseconds / 1000);
    const two = (n: number) => String(n).padStart(2, '0');
    return `${String(Math.floor(seconds / 3600)).padStart(4, '0')}:${two(Math.floor(seconds / 60) % 60)}:`
        + `${two(Math.floor(seconds % 60))}.${two(Math.floor(seconds * 100) % 100)}`;
}

deliver({
    api: 'API',
    initialize: 'LMSInitialize', finish: 'LMSFinish', commit: 'LMSCommit', get: 'LMSGetValue', set: 'LMSSetValue',
    lastError: 'LMSGetLastError', errorString: 'LMSGetErrorString',
    mode: 'cmi.core.lesson_mode', kept: 'cmi.suspend_data', empty: ['0'], limit: 4096,
    values(s) {
        const values: [string, string][] = [
            ['cmi.core.lesson_location', s.bookmark?.pageId ?? ''], ['cmi.core.lesson_status', lessonStatus(s)],
        ];
        // Cut, not rounded, so that a failed score never reads as the pass mark.
        if (s.bestPercent !== null) values.push(['cmi.core.score.min', '0'], ['cmi.core.score.max', '100'],
            ['cmi.core.score.raw', String(Math.floor(s.bestPercent * 100) / 100)]);
        return values;
    },
    interaction: (at, answer) => [
        [`cmi.interactions.${at}.id`, answer.id], [`cmi.interactions.${at}.type`, answer.type],
        [`cmi.interactions.${at}.student_response`, answer.pairs.length
            ? answer.pairs.map(([from, to]) => `${from}.${to}`).join(',') : answer.parts.join(',')],
        [`cmi.interactions.${at}.result`, answer.correct ? 'correct' : 'wrong'],
    ],
    ending: (final, milliseconds) => [
        ['cmi.core.session_time', duration(milliseconds)], ['cmi.core.exit', final ? '' : 'suspend'],
    ],
});
