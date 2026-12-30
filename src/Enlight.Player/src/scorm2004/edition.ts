// SCORM 2004: completion and success are separate, and the LMS object is `API_1484_11`.
import type { Edition } from '../delivery/tracking.js';

// An ISO 8601 duration to hundredths of a second.
function duration(milliseconds: number): string {
    const hundredths = Math.max(0, Math.floor(milliseconds / 10));
    return `PT${Math.floor(hundredths / 360_000)}H${Math.floor(hundredths / 6000) % 60}M${(hundredths % 6000) / 100}S`;
}

export const scorm2004: Edition = {
    api: 'API_1484_11',
    initialize: 'Initialize', finish: 'Terminate', commit: 'Commit', get: 'GetValue', set: 'SetValue',
    lastError: 'GetLastError', errorString: 'GetErrorString',
    // 403 says the element has no value yet, which is how a new attempt answers.
    mode: 'cmi.mode', kept: 'cmi.suspend_data', empty: ['0', '403'], limit: 64_000,
    values(s) {
        const values: [string, string][] = [
            ['cmi.location', s.bookmark?.pageId ?? ''], ['cmi.completion_status', s.completion],
            // S03: unknown until all required work is done, even when the quiz is already passed.
            ['cmi.success_status', s.completion === 'completed' ? s.success : 'unknown'],
        ];
        if (s.bestPercent !== null) {
            // Cut, not rounded, so that a failed score never reads as the pass mark.
            const hundredths = Math.floor(s.bestPercent * 100);
            values.push(['cmi.score.min', '0'], ['cmi.score.max', '100'], ['cmi.score.raw', String(hundredths / 100)],
                ['cmi.score.scaled', String(hundredths / 10_000)]);
        }
        return values;
    },
    interaction: (at, answer) => [
        [`cmi.interactions.${at}.id`, answer.id], [`cmi.interactions.${at}.type`, answer.type],
        [`cmi.interactions.${at}.learner_response`, answer.pairs.length
            ? answer.pairs.map(([from, to]) => `${from}[.]${to}`).join('[,]') : answer.parts.join('[,]')],
        [`cmi.interactions.${at}.result`, answer.correct ? 'correct' : 'incorrect'],
    ],
    ending: (final, milliseconds) => [
        ['cmi.session_time', duration(milliseconds)], ['cmi.exit', final ? 'normal' : 'suspend'],
    ],
};
