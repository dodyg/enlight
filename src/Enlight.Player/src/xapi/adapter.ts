// xAPI 1.0.3 with the launch convention of tincan.xml: the launch URL names the store and gives a temporary
// authorization for it.
import { deliver } from '../delivery/lrs.js';

deliver(async () => {
    const asked = new URLSearchParams(location.search);
    const [endpoint, authorization, actor, registration] = ['endpoint', 'auth', 'actor', 'registration']
        .map(name => asked.get(name));
    if (!endpoint || !/^https?:\/\//i.test(endpoint) || !authorization || !actor || !registration)
        throw new Error('No launch.');
    const course = await (await fetch('course.json')).json() as { courseId: string };
    return {
        endpoint, authorization, registration, actor: JSON.parse(actor),
        activityId: asked.get('activity_id') || `urn:uuid:${course.courseId}`,
    };
});
