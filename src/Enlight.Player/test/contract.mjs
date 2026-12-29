// Reads the fixtures that tests/Enlight.Tests/L01 reads. Build first.
import { readFileSync } from 'node:fs';
import { isDeepStrictEqual } from 'node:util';
import { parse } from '../dist/index.js';

const fixture = name => JSON.parse(readFileSync(new URL(`../../../tests/fixtures/player/${name}.json`, import.meta.url), 'utf8'));
const valid = [
    ['course', fixture('course')],
    ...fixture('events').map(json => ['event', json]),
    ...fixture('state').map(json => ['state', json]),
    ...fixture('messages').map(json => ['message', json]),
];
const invalid = fixture('invalid');
const problems = [];

for (const [document, json] of valid) {
    try {
        if (!isDeepStrictEqual(parse(document, JSON.stringify(json)), json)) problems.push(`${document} changed`);
    } catch (error) {
        problems.push(`${document} refused: ${error.message}`);
    }
}
for (const { document, why, json } of invalid) {
    try {
        parse(document, JSON.stringify(json));
        problems.push(`${document} accepted: ${why}`);
    } catch (error) {
        if (error.name !== 'ContractError') problems.push(`${document} crashed: ${why}: ${error.message}`);
    }
}
if (!valid.length || !invalid.length) problems.push('No fixtures were read.');
if (problems.length) {
    console.error(problems.join('\n'));
    process.exit(1);
}
console.log(`Player contract: ${valid.length} valid and ${invalid.length} invalid fixtures.`);
