// cmi5: the assignable unit is launched with a URL to fetch its token from once, then reads what the learning
// system decided before it says anything.
import { caller, deliver } from '../delivery/lrs.js';

deliver(async () => {
    const asked = new URLSearchParams(location.search);
    const [endpoint, from, actor, registration, activityId] = ['endpoint', 'fetch', 'actor', 'registration', 'activityId']
        .map(name => asked.get(name));
    if (!endpoint || !/^https?:\/\//i.test(endpoint) || !from || !/^https?:\/\//i.test(from) || !actor || !registration
        || !activityId) throw new Error('No launch.');
    // The token can be fetched once. A reload of the same window finds it again.
    const held = `enlight.cmi5.${registration}.${from}`;
    let token: string | null = null;
    try { token = sessionStorage.getItem(held); } catch { /* A browser that keeps nothing. */ }
    if (!token) {
        const answer = await fetch(from, { method: 'POST' });
        const body = await answer.json() as Record<string, unknown>;
        token = typeof body['auth-token'] === 'string' ? body['auth-token'] : null;
        if (!token) throw new Error('No token.');
        try { sessionStorage.setItem(held, token); } catch { /* As above. */ }
    }
    const authorization = `Basic ${token}`;
    const call = caller(endpoint, authorization);
    const data = await call('GET', 'activities/state', { activityId, agent: actor, registration, stateId: 'LMS.LaunchData' });
    if (!data.ok) throw new Error('No launch data.');
    const launched = await data.json() as Record<string, unknown>;
    // Required before the first statement; a learner with no preferences has none.
    await call('GET', 'agents/profile', { agent: actor, profileId: 'cmi5LearnerPreferences' });
    return {
        endpoint, authorization, registration, activityId, actor: JSON.parse(actor),
        cmi5: {
            context: (launched['contextTemplate'] ?? {}) as Record<string, unknown>,
            mode: String(launched['launchMode'] ?? 'Normal'),
            ...typeof launched['masteryScore'] === 'number' && { mastery: launched['masteryScore'] },
            ...typeof launched['returnURL'] === 'string' && { returnURL: launched['returnURL'] },
        },
    };
});
