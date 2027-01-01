// The questions that are not ticked choices, and the survey. Each draws its controls once and returns what
// refreshes them, as the rest of the player does.
import type { Activity, CourseAsset } from './course.js';
import { codes, typed, type Session } from './session.js';
import { say, type Phrase } from './words.js';

type Host = { domId(id: string): string; url(asset: CourseAsset): string };

function make<K extends keyof HTMLElementTagNameMap>(tag: K, attributes: Record<string, string> = {},
    ...children: (Node | string)[]): HTMLElementTagNameMap[K] {
    const made = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) made.setAttribute(name, value);
    made.append(...children);
    return made;
}

function action(label: string, className: string, click: () => void) {
    const made = make('button', { type: 'button', class: className }, label);
    made.addEventListener('click', click);
    return made;
}

export function drawExercise(activity: Activity, box: HTMLElement, session: Session, host: Host): () => void {
    const { module, id, graded } = activity;
    if (module.kind !== 'question' && module.kind !== 'survey') return () => { };
    const name = host.domId(`q-${id}`);
    const fieldset = make('fieldset', {}, make('legend', { dir: 'auto' }, module.question));
    const feedback = make('p', { class: 'enl-feedback', role: 'status', tabindex: '-1' });
    const set: ((selected: readonly number[], locked: boolean) => void)[] = [];
    const hint = (phrase: Phrase) => fieldset.append(make('p', { class: 'enl-hint' },
        module.kind === 'survey' ? say(phrase) : `${say(phrase)} ${say(graded ? 'Graded.' : 'Practice, not graded.')}`));
    // A box keeps the learner's spelling while it has the focus.
    const field = (label: string, most: number, change: () => void) => {
        const input = make('input', { type: 'text', maxlength: String(most), 'aria-label': label, dir: 'auto', autocomplete: 'off' });
        input.addEventListener('input', change);
        return input;
    };
    const show = (input: HTMLInputElement, value: string, locked: boolean) => {
        if (document.activeElement !== input) input.value = value;
        input.disabled = locked;
    };
    // A row of answers to choose from for each thing asked about.
    const table = (things: string[], options: string[]) => {
        const lists = things.map(thing => {
            const list = make('select', {}, make('option', { value: '-1' }, say('Choose…')),
                ...options.map((option, i) => make('option', { value: String(i) }, option)));
            list.addEventListener('change', () => session.select(id, lists.map(l => Number(l.value))));
            fieldset.append(make('label', { class: 'enl-row' }, make('span', { dir: 'auto' }, thing), list));
            return list;
        });
        set.push((selected, locked) => lists.forEach((list, row) => {
            list.value = String(selected[row] ?? -1);
            list.disabled = locked;
        }));
    };

    if (module.kind === 'survey') {
        hint('Answer each statement. There are no wrong answers.');
        table(module.choices, module.options);
    } else if (module.form === 'text' || module.form === 'number') {
        hint(module.form === 'number' ? 'Type a number.' : 'Type your answer.');
        const input = field(say('Your answer'), 60, () => session.select(id, codes(input.value)));
        if (module.form === 'number') input.setAttribute('inputmode', 'decimal');
        fieldset.append(input);
        set.push((selected, locked) => show(input, typed(selected), locked));
    } else if (module.form === 'blanks') {
        hint('Fill in every gap.');
        const gaps: HTMLInputElement[] = module.accepted.map((_, i) => field(say('Gap {0}', i + 1), 30,
            () => session.select(id, codes(gaps.map(g => g.value.replaceAll('\n', ' ')).join('\n')))));
        fieldset.append(make('p', { class: 'enl-passage', dir: 'auto' },
            ...module.parts.flatMap((part, i) => i < gaps.length ? [part, gaps[i]!] : [part])));
        set.push((selected, locked) => {
            const given = typed(selected).split('\n');
            gaps.forEach((gap, i) => show(gap, given[i] ?? '', locked));
        });
    } else if (module.form === 'assign') {
        hint('Choose an answer for each.');
        table(module.choices, module.options);
    } else if (module.form === 'order') {
        hint('Move the steps into order.');
        const list = make('ol', { class: 'enl-order' });
        const moved = make('p', { class: 'enl-sr', role: 'status' });
        const start = module.choices.map((_, i) => i);
        let current: readonly number[] = start;
        const rows = module.choices.map((choice, item) => {
            const move = (by: number) => {
                const order = [...current], at = order.indexOf(item), to = at + by;
                if (to < 0 || to >= order.length) return;
                [order[at], order[to]] = [order[to]!, order[at]!];
                session.select(id, order);
                moved.textContent = say('{0}: now step {1} of {2}.', choice, to + 1, order.length);
                (by < 0 ? up : down).focus();
            };
            const up = action('↑', 'enl-up', () => move(-1)), down = action('↓', 'enl-down', () => move(1));
            up.setAttribute('aria-label', say('Move up: {0}', choice));
            down.setAttribute('aria-label', say('Move down: {0}', choice));
            return { line: make('li', {}, make('span', { dir: 'auto' }, choice), up, down), up, down };
        });
        fieldset.append(list, moved);
        set.push((selected, locked) => {
            current = selected.length ? selected : start;
            const lines = current.map(item => rows[item]!.line);
            if (lines.some((line, i) => list.children[i] !== line)) list.replaceChildren(...lines);
            current.forEach((item, at) => {
                const { up, down } = rows[item]!;
                up.setAttribute('aria-disabled', String(locked || at === 0));
                down.setAttribute('aria-disabled', String(locked || at === current.length - 1));
            });
        });
    } else {
        hint('Choose the place in the picture, or from the list.');
        const places = module.places;
        const marks = places.map((place, i) => {
            const mark = action(String(i + 1), 'enl-spot', () => session.select(id, [i]));
            mark.style.left = `${place.x}%`;
            mark.style.top = `${place.y}%`;
            mark.setAttribute('aria-label', say('Place {0}: {1}', i + 1, place.title));
            return mark;
        });
        const radios = places.map((place, i) => {
            const radio = make('input', { type: 'radio', name, value: String(i) });
            radio.addEventListener('change', () => session.select(id, [i]));
            return radio;
        });
        fieldset.append(
            make('div', { class: 'enl-map' }, make('img', { src: host.url(module.asset!), alt: module.alt }), ...marks),
            ...places.map((place, i) => make('label', {}, radios[i]!, make('span', { dir: 'auto' }, `${i + 1}. ${place.title}`))));
        set.push((selected, locked) => places.forEach((_, i) => {
            radios[i]!.checked = selected[0] === i;
            radios[i]!.disabled = locked;
            marks[i]!.setAttribute('aria-pressed', String(selected[0] === i));
            marks[i]!.disabled = locked;
        }));
    }
    box.classList.add('enl-question');
    box.append(fieldset);
    if (module.kind === 'question' && module.hint)
        box.append(make('details', { class: 'enl-question-hint' }, make('summary', {}, say('Show a hint')), make('p', { dir: 'auto' }, module.hint)));
    box.append(feedback);

    const first = () => box.querySelector<HTMLElement>('input, select, button')?.focus();
    let check: HTMLButtonElement | undefined, again: HTMLButtonElement | undefined;
    if (module.kind === 'survey') {
        check = action(say('Send answers'), 'enl-check', () => { session.respond(id); feedback.focus(); });
        box.append(check);
    } else if (!graded) {
        check = action(say('Check answer'), 'enl-check', () => { session.check(id); feedback.focus(); });
        again = action(say('Try again'), 'enl-again', () => { session.tryAgain(id); first(); });
        box.append(check, again);
    }
    return () => {
        const selected = session.selected(id), submitted = session.isSubmitted(id);
        set.forEach(apply => apply(selected, submitted || graded && session.awaitsStart));
        if (module.kind === 'survey') feedback.textContent = submitted ? say('Thank you. Your answers are recorded.') : '';
        else {
            const right = submitted && session.isCorrect(id);
            const extra = right ? module.feedbackCorrect : module.feedbackIncorrect;
            feedback.textContent = submitted ? `${say(right ? 'Correct.' : 'Not correct.')}${extra && ` ${extra}`}` : '';
        }
        if (check) {
            check.hidden = submitted;
            check.disabled = !session.isAnswered(id);
            if (again) again.hidden = !submitted;
        }
    };
}
