// Which other modules have code beside the player, at modules/<id>.js, and the state each may save for an
// activity. The publisher and the editor's preview write the list.
export type Components = ReadonlyMap<string, number>;

export async function loadComponents(): Promise<Components> {
    try {
        const response = await fetch('modules/index.json', { cache: 'no-store' });
        const list: unknown = response.ok ? await response.json() : [];
        return new Map((Array.isArray(list) ? list : [])
            .filter(m => typeof m?.id === 'string' && Number.isInteger(m.maxState))
            .map(m => [m.id as string, Math.min(4096, Math.max(0, m.maxState as number))]));
    } catch {
        return new Map();
    }
}
