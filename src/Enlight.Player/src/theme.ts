// A course theme as a package or the preview hands it over. Only the listed values are taken: a colour, a named
// typeface or spacing, and a logo among the course files.
import { themes, type Theme } from './player.js';

const fonts: Record<string, string> = {
    system: 'system-ui, sans-serif', serif: 'Georgia, "Times New Roman", serif', mono: 'ui-monospace, Consolas, monospace',
};
const spacings: Record<string, string> = { compact: '0.5rem', normal: '1rem', roomy: '1.75rem' };

export function themeFrom(json: string): Theme | null {
    let asked: Record<string, unknown>;
    try {
        asked = JSON.parse(json);
        if (!asked || typeof asked !== 'object') return null;
    } catch {
        return null;
    }
    const made: Theme = { ...(asked['preset'] === 'dark' ? themes.dark : themes.light) };
    for (const name of ['background', 'text', 'accent', 'accentText'] as const) {
        const value = asked[name];
        if (typeof value === 'string' && /^#[0-9a-f]{6}$/i.test(value)) made[name] = value;
    }
    made.font = fonts[String(asked['font'])] ?? fonts['system']!;
    made.spacing = spacings[String(asked['spacing'])] ?? spacings['normal']!;
    made.progress = asked['progress'] !== false;
    const logo = asked['logo'] as { url?: unknown; alt?: unknown } | undefined;
    if (logo && typeof logo.url === 'string' && /^assets\/[0-9a-f]{64}\.(png|jpg|webp)$/.test(logo.url))
        made.logo = { url: logo.url, alt: typeof logo.alt === 'string' ? logo.alt : '' };
    const cover = asked['cover'] as { url?: unknown; alt?: unknown } | undefined;
    if (cover && typeof cover.url === 'string' && /^assets\/[0-9a-f]{64}\.(png|jpg|webp)$/.test(cover.url))
        made.cover = { url: cover.url, alt: typeof cover.alt === 'string' ? cover.alt : '' };
    if (typeof asked['certificate'] === 'string') made.certificate = asked['certificate'].slice(0, 300);
    made.tools = asked['tools'] === true;
    made.reports = asked['reports'] === true;
    if (typeof asked['language'] === 'string' && /^[a-z]{2,3}(-[a-z0-9]{2,8})*$/i.test(asked['language'])) made.language = asked['language'];
    return made;
}
