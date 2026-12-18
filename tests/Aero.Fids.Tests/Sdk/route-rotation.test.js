// The rotation of route airports: the SDK helpers, and the standard screen design run on a small fake page.
// ScreenSdkTests runs this with `node --test`.
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const web = path.join(__dirname, '../../../src/Fids/Aero.Fids.Web');
const sdk = fs.readFileSync(path.join(web, 'wwwroot/sdk/v1/fids-client.js'), 'utf8');
const design = fs.readFileSync(path.join(web, 'BaseScreenDesigns/standard/fids-screen.js'), 'utf8');

const airport = (code, name, countryName) => ({ code, name, countryName });
const direct = { flightId: 1, flightType: 'Departure', routeAirportCode: 'ZMB', routeAirportName: 'Zeta North', routeCountryName: 'Zetaland' };
const viaFlight = {
    flightId: 2, flightType: 'Departure', routeAirportCode: 'BCN', routeAirportName: 'Barcelona', routeCountryName: 'Spain',
    routeAirports: [airport('LYS', 'Lyon', 'France'), airport('BCN', 'Barcelona', 'Spain')],
};

// The page is the context itself, with timers that only run when the test says so.
function load(search = '') {
    const timers = [];
    const context = {
        location: { pathname: '/screen/', search, replace() {} },
        signalR: {}, console: { log() {}, error() {} }, URLSearchParams, Intl,
        setTimeout: () => 1, clearTimeout() {}, document: {},
        setInterval(fn, ms) { const timer = { fn, ms, stopped: false }; timers.push(timer); return timer; },
        clearInterval(timer) { timer.stopped = true; },
    };
    context.window = context;
    vm.createContext(context);
    vm.runInContext(sdk, context);
    context.timers = timers;
    // The clock of the screen design ticks every second; the rotation is every other timer.
    context.live = () => timers.filter(t => !t.stopped && t.ms !== 1000);
    return context;
}

test('a flight with one route airport gives that airport at every step', () => {
    const { FidsClient } = load();

    assert.strictEqual(JSON.stringify(FidsClient.routeAirports(direct)), JSON.stringify([airport('ZMB', 'Zeta North', 'Zetaland')]));
    assert.strictEqual(FidsClient.routeAirportAt(direct, 0).code, 'ZMB');
    assert.strictEqual(FidsClient.routeAirportAt(direct, 7).code, 'ZMB');
});

test('a flight with several route airports goes through them in order and wraps around', () => {
    const { FidsClient } = load();

    const codes = [0, 1, 2, 3, 4].map(step => FidsClient.routeAirportAt(viaFlight, step).code);

    assert.deepStrictEqual(codes, ['LYS', 'BCN', 'LYS', 'BCN', 'LYS']);
});

test('data from before the rotation still works, so does one with an empty list', () => {
    const { FidsClient } = load();

    assert.strictEqual(FidsClient.routeAirportAt({ routeAirportCode: 'AMS' }, 3).code, 'AMS');
    assert.strictEqual(FidsClient.routeAirportAt({ routeAirportCode: 'AMS', routeAirports: [] }, 3).code, 'AMS');
    assert.strictEqual(FidsClient.routeAirportAt(viaFlight, -1).code, 'BCN');
});

test('the rotation runs every 3 seconds by default and never faster than 2', () => {
    const page = load();
    const steps = [];

    page.FidsClient.routeRotation({}, step => steps.push(step));
    assert.strictEqual(page.live()[0].ms, 3000);
    page.live()[0].fn();
    page.live()[0].fn();
    assert.deepStrictEqual(steps, [1, 2]);

    page.FidsClient.routeRotation({ routeRotationSeconds: 10 }, () => {});
    assert.strictEqual(page.live()[1].ms, 10000);
    page.FidsClient.routeRotation({ routeRotationSeconds: 1 }, () => {});
    assert.strictEqual(page.live()[2].ms, 2000);
});

test('the function routeRotation returns stops it', () => {
    const page = load();

    const stop = page.FidsClient.routeRotation({}, () => {});
    stop();

    assert.strictEqual(page.live().length, 0);
});

// The standard design on a fake page: elements keep their innerHTML, and the marked places can be found and rewritten.
function screen(type, items, extra = {}) {
    const page = load('?tenant=T&name=N');
    const nodes = {};
    const element = id => nodes[id] || (nodes[id] = { id, innerHTML: '', textContent: '', hidden: false, style: {} });
    // The fake body is only searched for the elements the rotation marks, and changes the text it holds when one is written.
    const body = element('body');
    body.clientHeight = 1000;
    body.querySelector = () => ({ getBoundingClientRect: () => ({ height: 40 }) });
    page.document = {
        getElementById: element,
        documentElement: { style: { setProperty() {} } },
        title: '',
        querySelectorAll(selector) {
            const attribute = selector.slice(1, -1);
            const found = [];
            const re = new RegExp('<(\\w+)([^>]*' + attribute + '="(\\w+)"[^>]*data-flight="(\\d+)"[^>]*)>', 'g');
            for (let m; (m = re.exec(body.innerHTML));) {
                const tag = m[1], kind = m[3], flight = m[4], index = found.length;
                found.push({
                    getAttribute: name => ({ [attribute]: kind, 'data-flight': flight })[name],
                    set innerHTML(value) { write(attribute, index, tag, value); },
                    set textContent(value) { write(attribute, index, tag, value.replace(/&/g, '&amp;').replace(/</g, '&lt;')); },
                });
            }
            return found;
        },
        addEventListener() {},
    };
    page.addEventListener = () => {};
    page.getComputedStyle = () => ({});
    // Replaces what is inside the nth marked element, up to its own closing tag (a marked element may hold others).
    function write(attribute, index, tag, inner) {
        const re = new RegExp('<' + tag + '[^>]*' + attribute + '="[^>]*>', 'g');
        const all = [...body.innerHTML.matchAll(new RegExp('<\\w+[^>]*' + attribute + '="[^>]*>', 'g'))];
        const from = all[index].index + all[index][0].length;
        const tags = new RegExp('<(/?)' + tag + '\\b[^>]*>', 'g');
        tags.lastIndex = from;
        let depth = 0, m;
        while ((m = tags.exec(body.innerHTML))) {
            if (!m[1]) depth += 1;
            else if (depth === 0) break;
            else depth -= 1;
        }
        body.innerHTML = body.innerHTML.slice(0, from) + inner + body.innerHTML.slice(m.index);
    }
    let hooks;
    page.FidsClient.connect = options => { hooks = options; };
    vm.runInContext(design, page);
    const info = Object.assign({
        name: 'N', type, timeZone: 'UTC', utcOffsetMinutes: 0, language: 'en',
        texts: { COUNTER_NEXT_FLIGHT: 'Next {flight} to {place} at {time}', COL_TIME: 'Time' },
    }, extra);
    hooks.onDisplayInfo(info);
    hooks.onUpdate(items);
    return { page, body, hooks, step: n => { for (let i = 0; i < n; i++) page.live().at(-1).fn(); } };
}

const rowOf = (code, name, flightId, extra = {}) => Object.assign({
    flightId, flightType: 'Departure', designators: [{ airlineCode: 'KL', flightNumber: String(flightId) }], status: 'SCHEDULED',
    scheduledTime: '2026-12-05T07:10:00+00:00', scheduledTimeLocal: '08:10', routeAirportCode: code, routeAirportName: name, resources: [],
}, extra);

test('a flight list changes the place of a multi-airport flight where it stands, and leaves the other rows alone', () => {
    const rows = [rowOf('ZMB', 'Zeta North', 1), rowOf('BCN', 'Barcelona', 2, { routeAirports: viaFlight.routeAirports })];
    const s = screen('DepartureFlightList', rows);

    assert.match(s.body.innerHTML, /<bdi>Lyon<\/bdi>/);
    assert.match(s.body.innerHTML, /<bdi>Zeta North<\/bdi>/);
    const drawn = s.body.innerHTML;

    s.step(1);
    assert.match(s.body.innerHTML, /<bdi>Barcelona<\/bdi>/);
    assert.doesNotMatch(s.body.innerHTML, /Lyon/);
    assert.match(s.body.innerHTML, /<bdi>Zeta North<\/bdi>/);
    assert.strictEqual(s.body.innerHTML.length - drawn.length, 'Barcelona'.length - 'Lyon'.length, 'only the name changed');

    s.step(1);
    assert.match(s.body.innerHTML, /<bdi>Lyon<\/bdi>/);
});

test('a flight with one airport has no marks and nothing to rotate', () => {
    const s = screen('DepartureFlightList', [rowOf('ZMB', 'Zeta North', 1)]);

    assert.doesNotMatch(s.body.innerHTML, /data-route/);
    const before = s.body.innerHTML;
    s.step(3);
    assert.strictEqual(s.body.innerHTML, before);
});

test('a gate shows the airport and the country of the same step', () => {
    const s = screen('Gate', [rowOf('BCN', 'Barcelona', 2, { flightType: 'Departure', routeAirports: viaFlight.routeAirports, gateCode: 'D5' })]);

    assert.match(s.body.innerHTML, /desk__service" data-route="place" data-flight="2"><bdi>Lyon<\/bdi>/);
    assert.match(s.body.innerHTML, /desk__country" data-route="country" data-flight="2"><bdi>France<\/bdi>/);

    s.step(1);
    assert.match(s.body.innerHTML, /<bdi>Barcelona<\/bdi>/);
    assert.match(s.body.innerHTML, /<bdi>Spain<\/bdi>/);
});

test('a counter that is closed rotates the place in its next-flight text', () => {
    const s = screen('Counter', [rowOf('BCN', 'Barcelona', 2, { routeAirports: viaFlight.routeAirports, counterStatus: 'CLOSED' })]);

    assert.match(s.body.innerHTML, /Next .*KL 2.* to .*Lyon.* at 08:10/);
    s.step(1);
    assert.match(s.body.innerHTML, /Next .*KL 2.* to .*Barcelona.* at 08:10/);
});

test('a new displayInfo starts the rotation again from the first airport with the interval it names', () => {
    const rows = [rowOf('BCN', 'Barcelona', 2, { routeAirports: viaFlight.routeAirports })];
    const s = screen('DepartureFlightList', rows, { routeRotationSeconds: 5 });
    assert.strictEqual(s.page.live().at(-1).ms, 5000);
    s.step(1);
    assert.match(s.body.innerHTML, /<bdi>Barcelona<\/bdi>/);

    s.hooks.onDisplayInfo({ name: 'N', type: 'DepartureFlightList', timeZone: 'UTC', utcOffsetMinutes: 0, routeRotationSeconds: 4, texts: {} });

    assert.strictEqual(s.page.live().length, 1, 'the old timer is stopped');
    assert.strictEqual(s.page.live()[0].ms, 4000);
    assert.match(s.body.innerHTML, /<bdi>Lyon<\/bdi>/);
});

const shared = (extra = {}) => Object.assign({
    designators: [
        { airlineCode: 'KL', flightNumber: '1001', airlineName: 'KLM' },
        { airlineCode: 'DL', flightNumber: '9431', airlineName: 'Delta Air Lines' },
    ], airlineName: 'KLM', routeAirports: viaFlight.routeAirports,
}, extra);

test('designatorAt goes through the operating flight and its code shares and wraps around', () => {
    const { FidsClient } = load();

    assert.deepStrictEqual([0, 1, 2, -1].map(step => FidsClient.designatorAt(shared(), step).flightNumber), ['1001', '9431', '1001', '9431']);
    assert.strictEqual(FidsClient.designatorAt({ designators: [{ airlineCode: 'ZA', flightNumber: '1' }], airlineName: 'Zeta' }, 5).airlineName, 'Zeta');
    assert.strictEqual(FidsClient.designatorAt({ designators: [] }, 1).flightNumber, '');
});

test('a flight list shows one flight number at a time and changes it together with the airport', () => {
    const s = screen('DepartureFlightList', [rowOf('BCN', 'Barcelona', 2, shared()), rowOf('ZMB', 'Zeta North', 1)]);

    assert.match(s.body.innerHTML, /data-share="number" data-flight="2"><bdi dir="ltr">KL 1001<\/bdi>/);
    assert.doesNotMatch(s.body.innerHTML, /DL 9431/);
    assert.match(s.body.innerHTML, /<bdi>Lyon<\/bdi>/);

    s.step(1);
    assert.match(s.body.innerHTML, /<bdi dir="ltr">DL 9431<\/bdi>/);
    assert.doesNotMatch(s.body.innerHTML, /KL 1001/);
    assert.match(s.body.innerHTML, /<bdi>Barcelona<\/bdi>/);
    assert.match(s.body.innerHTML, /<bdi dir="ltr">KL 1<\/bdi>/);

    s.step(1);
    assert.match(s.body.innerHTML, /<bdi dir="ltr">KL 1001<\/bdi>/);
});

for (const [type, extra, name] of [
    ['Counter', { counterStatus: 'OPEN' }, 'data-share="airline" data-flight="2"><bdi>Delta Air Lines</bdi>'],
    ['Gate', { gateCode: 'D5' }, 'data-share="title" data-flight="2"><bdi dir="ltr">DL 9431</bdi> <span class="desk__airline-name"><bdi>Delta Air Lines</bdi>'],
    ['ArrivalBelt', { flightType: 'Arrival', beltStatus: 'OPEN' }, 'data-share="title" data-flight="2"><bdi dir="ltr">DL 9431</bdi>'],
]) {
    test(type + ' screen changes the number, the airline name and the logo together', () => {
        const s = screen(type, [rowOf('BCN', 'Barcelona', 2, shared(extra))]);
        assert.match(s.body.innerHTML, /data-share="logo" data-flight="2"><img [^>]*\/airlines\/KL\/lg/);

        s.step(1);

        assert.ok(s.body.innerHTML.includes(name), s.body.innerHTML);
        assert.match(s.body.innerHTML, /\/airlines\/DL\/lg/);
        assert.doesNotMatch(s.body.innerHTML, /\/airlines\/KL\/lg|KL 1001/);
    });
}

test('the lists of later flights and a closed counter show code shares too', () => {
    const open = rowOf('ZMB', 'Zeta North', 1, { gateCode: 'D5' });
    const later = rowOf('BCN', 'Barcelona', 2, shared({ gateCode: 'D5', scheduledTime: '2026-12-05T09:10:00+00:00' }));
    const gate = screen('Gate', [open, later]);
    gate.step(1);
    assert.match(gate.body.innerHTML, /desk__next.*data-share="number" data-flight="2"><bdi dir="ltr">DL 9431/);

    const counter = screen('Counter', [rowOf('BCN', 'Barcelona', 2, shared({ routeAirports: undefined, counterStatus: 'CLOSED' }))]);
    counter.step(1);
    assert.match(counter.body.innerHTML, /Next .*DL 9431.* to .*Barcelona/);
});
