import type { Activity, CourseAsset } from './course.js';
import type { MarkdownNode } from './markdown.js';
import type { Session } from './session.js';
import { say } from './words.js';

type Host = { domId(id: string): string; formatted(nodes: MarkdownNode[], index: number): Node[]; url(asset: CourseAsset): string };

function tag<K extends keyof HTMLElementTagNameMap>(name: K, text = '', css = '') {
    const node = document.createElement(name);
    node.textContent = text;
    if (css) node.className = css;
    return node;
}

function button(label: string, action: () => void) {
    const control = tag('button', label);
    control.type = 'button';
    control.addEventListener('click', action);
    return control;
}

export function drawInteraction(activity: Activity, box: HTMLElement, session: Session, host: Host): () => void {
    const { id, module } = activity;
    if (module.kind !== 'interaction') throw new Error('Expected an interaction.');
    const { form, sections } = module;
    const state = () => session.interaction(id);
    const act = (i: number, target?: number) => session.interact(id, i, target);
    const status = tag('p', '', 'enl-progress-note');
    status.setAttribute('role', 'status');
    box.classList.add('enl-' + form);
    const image = (i: number) => {
        const node = tag('img');
        node.src = host.url(sections[i].asset!);
        node.alt = sections[i].alt;
        return node;
    };

    if (form === 'comparison') {
        const stack = tag('div', '', 'enl-compare-stack');
        const after = image(1), before = image(0), divider = tag('span');
        stack.append(after, before, divider);
        before.draggable = after.draggable = false;
        const slide = (event: PointerEvent) => {
            const rect = stack.getBoundingClientRect();
            act(Math.max(0, Math.min(100, Math.round((event.clientX - rect.left) * 100 / rect.width))));
        };
        stack.onpointerdown = event => {
            if (!event.isPrimary || event.button !== 0) return;
            stack.setPointerCapture(event.pointerId);
            slide(event);
        };
        stack.onpointermove = event => { if (stack.hasPointerCapture(event.pointerId)) slide(event); };
        const slider = tag('input');
        slider.type = 'range';
        slider.min = '0';
        slider.max = '100';
        slider.dir = 'ltr';
        slider.setAttribute('aria-label', say('Compare images'));
        slider.oninput = () => act(slider.valueAsNumber);
        const labels = tag('div', '', 'enl-compare-labels');
        for (const [i, s] of sections.entries()) {
            const label = tag('div');
            label.append(tag('strong', s.title), ...host.formatted(s.body, i));
            labels.append(label);
        }
        box.append(stack, slider, labels);
        return () => {
            const { at } = state();
            slider.value = String(at);
            slider.setAttribute('aria-valuetext', at + '% ' + sections[0].title + ', ' + (100 - at) + '% ' + sections[1].title);
            before.style.clipPath = 'inset(0 ' + (100 - at) + '% 0 0)';
            divider.style.left = at + '%';
        };
    }

    if (form === 'resources') {
        const list = tag('ul');
        sections.forEach((s, i) => {
            const li = tag('li');
            const link = tag('a', s.title + ' (' + s.asset!.path.split('.').pop()!.toUpperCase() + ')');
            link.href = host.url(s.asset!);
            link.download = s.title.replace(/[^\p{L}\p{N} _-]/gu, '_').slice(0, 100) + '.' + s.asset!.path.split('.').pop();
            link.onclick = () => act(i);
            li.append(link, ...host.formatted(s.body, i));
            list.append(li);
        });
        box.append(list, status);
        return () => { status.textContent = say('{0} of {1} downloads requested', state().seen.length, sections.length); };
    }

    if (form === 'checklist' || form === 'reveal') {
        const grid = tag('div', '', 'enl-card-grid');
        const controls = sections.map((s, i) => {
            const card = tag('div', '', 'enl-card-part');
            const body = tag('div');
            body.id = host.domId(id + '-item-' + i);
            body.append(...host.formatted(s.body, i));
            grid.append(card);
            if (form === 'checklist') {
                const check = tag('input');
                check.type = 'checkbox';
                check.onchange = () => act(i);
                const label = tag('label');
                label.append(check, ' ' + s.title);
                card.append(label, body);
                return (open: boolean) => { check.checked = open; };
            }
            const prompt = button(s.title, () => act(i));
            prompt.setAttribute('aria-controls', body.id);
            card.append(prompt, body);
            return (open: boolean) => {
                prompt.setAttribute('aria-expanded', String(open));
                body.hidden = !open;
            };
        });
        box.append(grid, status);
        return () => {
            const { values, seen } = state();
            controls.forEach((update, i) => update(values[i] === 0));
            const count = form === 'checklist' ? values.filter(v => v === 0).length : seen.length;
            status.textContent = say(form === 'checklist' ? '{0} of {1} tasks checked' : '{0} of {1} cards revealed', count, sections.length);
        };
    }

    if (form === 'zones') {
        const zones = sections.map(s => s.zone);
        const choices = [...new Set(zones)].sort();
        const targets = tag('div', '', 'enl-card-grid');
        const rows = tag('div', '', 'enl-card-grid');
        let dragging: number | undefined;
        const places = choices.map(name => {
            const zone = tag('div', '', 'enl-dropzone');
            const members = tag('ul');
            zone.append(tag('strong', name), members);
            targets.append(zone);
            zone.ondragover = e => {
                if (dragging === undefined) return;
                e.preventDefault();
                zone.classList.add('enl-target');
            };
            zone.ondragleave = () => zone.classList.remove('enl-target');
            zone.ondrop = e => {
                e.preventDefault();
                zone.classList.remove('enl-target');
                if (dragging !== undefined) act(dragging, zones.indexOf(name));
                dragging = undefined;
            };
            return members;
        });
        const selectors = sections.map((s, i) => {
            const item = tag('div', '', 'enl-card-part');
            const handle = tag('span', s.title, 'enl-drag-item');
            handle.draggable = true;
            handle.ondragstart = e => {
                dragging = i;
                e.dataTransfer?.setData('text/plain', s.title);
            };
            handle.ondragend = () => {
                dragging = undefined;
                targets.querySelectorAll('.enl-target').forEach(n => n.classList.remove('enl-target'));
            };
            const select = tag('select');
            select.setAttribute('aria-label', say('Destination for {0}', s.title));
            select.add(new Option(say('Choose a zone'), '-1'));
            select.options[0].disabled = true;
            for (const name of choices) select.add(new Option(name, String(zones.indexOf(name))));
            select.onchange = () => act(i, Number(select.value));
            item.append(handle, ...host.formatted(s.body, i), select);
            rows.append(item);
            return select;
        });
        box.append(tag('p', say('Drag each item to its zone or choose a destination.')), rows, targets, status);
        return () => {
            const { values } = state();
            const placed = values.filter(v => zones[v] !== undefined).length;
            const correct = values.filter((v, i) => zones[v] === zones[i]).length;
            places.forEach(list => list.replaceChildren());
            selectors.forEach((select, i) => {
                const zone = zones[values[i]];
                select.value = String(zones.indexOf(zone));
                if (zone) places[choices.indexOf(zone)].append(tag('li', sections[i].title));
            });
            status.textContent = placed < sections.length ? say('{0} of {1} placed', placed, sections.length)
                : correct === sections.length ? say('All items are in the correct zones.') : say('{0} correct. Try moving another item.', correct);
        };
    }

    if (form === 'sequence') {
        const list = tag('ol', '', 'enl-steps');
        const cards = sections.map((s, i) => {
            const row = tag('li');
            const move = (delta: number) => {
                const from = state().values.indexOf(i);
                const to = from + delta;
                if (!sections[to]) return;
                act(from, to);
                const same = delta < 0 ? up : down;
                (same.disabled ? delta < 0 ? down : up : same).focus();
            };
            const up = button(say('Move up'), () => move(-1)), down = button(say('Move down'), () => move(1));
            up.setAttribute('aria-label', say('Move {0} up', s.title));
            down.setAttribute('aria-label', say('Move {0} down', s.title));
            const text = tag('div');
            text.append(tag('strong', s.title), ...host.formatted(s.body, i), up, down);
            row.append(image(i), text);
            return { row, up, down };
        });
        box.append(tag('p', say('Move the pictures into the correct order.')), list, status);
        let previous = '';
        return () => {
            const { values } = state();
            if (previous === values.join()) return;
            previous = values.join();
            values.forEach((v, position) => {
                const card = cards[v];
                card.up.disabled = position === 0;
                card.down.disabled = position === values.length - 1;
                list.append(card.row);
            });
            status.textContent = values.every((v, i) => v === i) ? say('Correct order.')
                : say('Current order: {0}. Keep arranging.', values.map(v => sections[v].title).join(', '));
        };
    }

    // A diagram and a chart both expose a set of items and one active explanation.
    const navigation = tag('div', '', form === 'diagram' ? 'enl-node-map' : 'enl-bars');
    const explanation = tag('div', '', 'enl-explanation');
    explanation.id = host.domId(id + '-explanation');
    explanation.setAttribute('aria-live', 'polite');
    const magnitude = Math.max(...sections.map(s => Math.abs(s.value))) || 1;
    const signed = sections.some(s => s.value < 0);
    const controls = sections.map((s, i) => {
        const control = button(s.title, () => act(i));
        control.setAttribute('aria-controls', explanation.id);
        if (form === 'diagram') {
            const node = tag('div', '', 'enl-card-part');
            node.append(control);
            for (const to of s.targets) {
                const visit = button('→ ' + sections[to].title, () => {
                    act(to);
                    controls[to].focus();
                });
                visit.setAttribute('aria-label', say('From {0} to {1}', s.title, sections[to].title));
                visit.className = 'enl-connection';
                node.append(visit);
            }
            navigation.append(node);
        } else {
            const track = tag('span', '', 'enl-track');
            const bar = tag('span');
            const width = Math.abs(s.value) / magnitude * (signed ? 50 : 100);
            bar.style.width = width + '%';
            bar.style.left = ((signed ? 50 : 0) - (s.value < 0 ? width : 0)) + '%';
            track.append(bar);
            control.append(track, tag('strong', String(s.value)));
            control.setAttribute('aria-label', s.title + ': ' + s.value);
            navigation.append(control);
        }
        return control;
    });
    // Numbered points stay legible even when labels are long. The buttons below expose every edge in text.
    const points: SVGElement[] = [];
    if (form === 'diagram') {
        const svg = (name: string, attributes: Record<string, string | number>) => {
            const node = document.createElementNS('http://www.w3.org/2000/svg', name);
            for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, String(value));
            return node;
        };
        const graph = svg('svg', { viewBox: '0 0 400 400', class: 'enl-graph', 'aria-hidden': 'true' });
        const arrow = svg('marker', { id: host.domId(id + '-arrow'), orient: 'auto', refX: 9, refY: 5,
            viewBox: '0 0 10 10', markerWidth: 5, markerHeight: 5 });
        arrow.append(svg('path', { d: 'M0 0 L10 5 L0 10 Z', fill: 'currentColor' }));
        graph.append(arrow);
        const radius = Math.min(28, 460 / sections.length);
        const positions = sections.map((_, i) => {
            const angle = 2 * Math.PI * i / sections.length - Math.PI / 2;
            return { x: 200 + 164 * Math.cos(angle), y: 200 + 164 * Math.sin(angle) };
        });
        for (const [i, s] of sections.entries()) {
            const from = positions[i];
            for (const to of s.targets) {
                const end = positions[to];
                const angle = Math.atan2(end.y - from.y, end.x - from.x);
                graph.append(svg('line', { x1: from.x, y1: from.y, x2: end.x - (radius + 3) * Math.cos(angle),
                    y2: end.y - (radius + 3) * Math.sin(angle), stroke: 'currentColor', 'stroke-width': 2,
                    'marker-end': 'url(#' + arrow.id + ')' }));
            }
        }
        positions.forEach(({ x, y }, i) => {
            const point = svg('g', { transform: 'translate(' + x + ' ' + y + ')' });
            const label = svg('text', { 'text-anchor': 'middle', y: 6, 'font-size': 17 });
            label.textContent = String(i + 1);
            const title = svg('title', {});
            title.textContent = sections[i].title;
            point.append(title, svg('circle', { r: radius }), label);
            point.addEventListener('click', () => act(i));
            points.push(point);
            graph.append(point);
            const number = tag('span', (i + 1) + '. ');
            number.setAttribute('aria-hidden', 'true');
            controls[i].prepend(number);
        });
        box.append(graph);
    }
    box.append(navigation, explanation, status);
    if (form === 'chart') {
        const details = tag('details'), table = tag('table');
        const header = table.createTHead().insertRow();
        for (const heading of ['Label', 'Value', 'Annotation'] as const) {
            const cell = tag('th', say(heading));
            cell.scope = 'col';
            header.append(cell);
        }
        const body = table.createTBody();
        sections.forEach((s, i) => {
            const row = body.insertRow();
            row.insertCell().append(button(s.title, () => act(i)));
            row.insertCell().textContent = String(s.value);
            row.insertCell().append(...host.formatted(s.body, i));
        });
        details.append(tag('summary', say('Data table')), table);
        box.append(details);
    }
    let current = -1;
    return () => {
        const { at, seen } = state();
        const selected = seen.length ? at : -1;
        controls.forEach((c, i) => {
            c.setAttribute('aria-pressed', String(i === selected));
            c.classList.toggle('enl-read', seen.includes(i));
            points[i]?.classList.toggle('enl-current', i === selected);
        });
        if (current !== selected) {
            current = selected;
            const s = sections[selected];
            explanation.replaceChildren(...s ? [tag('strong', s.title), ...host.formatted(s.body, sections.length + selected)] : []);
        }
        status.textContent = say(form === 'chart' ? '{0} of {1} points explored' : '{0} of {1} nodes explored', seen.length, sections.length);
    };

}
