// The FIDS SDK's language handling, run against a fake SignalR connection. ScreenSdkTests runs this with `node --test`.
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const sdk = fs.readFileSync(path.join(__dirname, '../../../src/Fids/Aero.Fids.Web/wwwroot/sdk/v1/fids-client.js'), 'utf8');

const wording = (time, rightToLeft = false) => ({ rightToLeft, texts: { COL_TIME: time, BANK_SCREEN: time + ' {position}/{total}' } });
const all = () => ({ languages: { en: wording('Time'), tr: wording('Saat'), ar: wording('الوقت', true) } });
const displayInfo = language => ({ name: 'B', type: 'DepartureFlightList', language, rightToLeft: language === 'ar' });
const items = [{ flightId: 1, designators: [], scheduledTime: '2026-12-13T10:00:00Z' }];

// A screen on a fake hub. `send` is what the server pushes; `drawn` is every displayInfo the page was given.
function screen(options = {}) {
    const screen = { reloads: 0, drawn: [], slots: [], updates: [], errors: [], invoked: [], answer: null };
    const connection = {
        handlers: {}, events: {},
        on(name, handler) { this.handlers[name] = handler; },
        onreconnecting(f) { this.events.reconnecting = f; },
        onreconnected(f) { this.events.reconnected = f; },
        onclose(f) { this.events.close = f; },
        start() { return Promise.resolve(); },
        stop() { return Promise.resolve(); },
        invoke(method) {
            screen.invoked.push(method);
            return new Promise(resolve => { screen.answer = resolve; });
        },
    };
    const builder = {
        withUrl(url) { screen.url = url; return this; },
        withAutomaticReconnect() { return this; },
        configureLogging() { return this; },
        build() { return connection; },
    };
    const context = {
        window: { location: { pathname: '/board.html', search: options.search || '', replace() {}, reload() { screen.reloads++; } } },
        signalR: { HubConnectionBuilder: function () { return builder; }, LogLevel: {} },
        console: { log() {}, error() {} },
        URLSearchParams, Intl,
        setTimeout: () => 1, clearTimeout() {},
        document: {},
    };
    vm.createContext(context);
    vm.runInContext(sdk, context);
    context.window.FidsClient.connect({
        tenant: 'ZMA', name: 'B', debug: false, lang: options.lang,
        onDisplayInfo: info => screen.drawn.push(info),
        onBankSlot: slot => screen.slots.push(slot),
        onUpdate: list => screen.updates.push(list),
        onError: error => screen.errors.push(error),
    });
    screen.send = (name, payload) => connection.handlers[name](payload);
    screen.connection = connection;
    screen.shown = () => screen.drawn[screen.drawn.length - 1];
    // What the server sends a screen that connects.
    screen.connect = (language = 'en', texts = all()) => {
        screen.send('languageTexts', texts);
        screen.send('displayInfo', displayInfo(language));
        screen.send('bankSlot', { position: 1, slot: 1, live: 2 });
        screen.send('boardSnapshot', items);
    };
    return screen;
}

const tick = () => new Promise(resolve => setImmediate(resolve));

test('on connect displayInfo is filled from the texts sent ahead of it', () => {
    const s = screen();

    s.connect('ar');

    assert.strictEqual(s.drawn.length, 1);
    assert.strictEqual(s.shown().texts.COL_TIME, 'الوقت');
    assert.strictEqual(s.shown().rightToLeft, true);
    assert.deepStrictEqual(s.invoked, []);
});

test('a switch names only the language and redraws with its texts and the same data', () => {
    const s = screen();
    s.connect('en');

    s.send('languageChanged', { language: 'ar' });

    assert.strictEqual(s.drawn.length, 2);
    assert.strictEqual(s.shown().language, 'ar');
    assert.strictEqual(s.shown().rightToLeft, true);
    assert.strictEqual(s.shown().texts.COL_TIME, 'الوقت');
    assert.strictEqual(s.shown().name, 'B');
    assert.strictEqual(s.slots.length, 2);
    assert.strictEqual(s.updates.length, 2);
    assert.strictEqual(s.updates[1].length, 1);
    assert.deepStrictEqual(s.invoked, []);
});

test('new wording redraws only a screen that shows it, and is used at the next switch', () => {
    const s = screen();
    s.connect('en');
    const changed = all();
    changed.languages.tr = wording('Zaman');

    s.send('languageTexts', changed);
    assert.strictEqual(s.drawn.length, 1, 'another language changed');

    s.send('languageChanged', { language: 'tr' });
    assert.strictEqual(s.shown().texts.COL_TIME, 'Zaman');

    changed.languages.tr = wording('Vakit');
    s.send('languageTexts', JSON.parse(JSON.stringify(changed)));
    assert.strictEqual(s.shown().texts.COL_TIME, 'Vakit');
    s.send('languageTexts', JSON.parse(JSON.stringify(changed)));
    assert.strictEqual(s.drawn.length, 3, 'nothing changed');
});

test('a screen that asked for its language gets wording updates', () => {
    const s = screen({ lang: 'tr' });
    assert.match(s.url, /[?&]lang=tr/);
    s.connect('tr');
    const changed = all();
    changed.languages.tr = wording('Zaman');

    s.send('languageTexts', changed);

    assert.strictEqual(s.shown().texts.COL_TIME, 'Zaman');
    assert.strictEqual(s.shown().language, 'tr');
});

test('when the language on screen is removed it shows English', () => {
    const s = screen();
    s.connect('tr');
    const without = all();
    delete without.languages.tr;

    s.send('languageTexts', without);

    assert.strictEqual(s.shown().language, 'en');
    assert.strictEqual(s.shown().texts.COL_TIME, 'Time');
});

test('after a reconnect the screen draws what the new connection sends, once', () => {
    const s = screen();
    s.connect('en');
    s.connection.events.reconnecting();
    const changed = all();
    changed.languages.tr = wording('Zaman');
    const before = s.drawn.length;

    s.connection.events.reconnected('2');
    s.connect('tr', changed);

    assert.strictEqual(s.drawn.length, before + 1);
    assert.strictEqual(s.shown().texts.COL_TIME, 'Zaman');
});

test('a code that is not cached keeps the screen, asks once and shows it when it arrives', async () => {
    const s = screen();
    s.connect('tr');

    s.send('languageChanged', { language: 'de' });
    s.send('languageChanged', { language: 'de' });

    assert.strictEqual(s.drawn.length, 1);
    assert.strictEqual(s.shown().texts.COL_TIME, 'Saat');
    assert.deepStrictEqual(s.invoked, ['GetLanguageTexts']);

    const withGerman = all();
    withGerman.languages.de = wording('Zeit');
    s.answer(withGerman);
    await tick();

    assert.strictEqual(s.shown().language, 'de');
    assert.strictEqual(s.shown().texts.COL_TIME, 'Zeit');
});

test('a code the server has no texts for either leaves the screen as it is until texts bring it', async () => {
    const s = screen();
    s.connect('tr');

    s.send('languageChanged', { language: 'xx' });
    s.answer(all());
    await tick();
    assert.strictEqual(s.drawn.length, 1);
    assert.strictEqual(s.shown().language, 'tr');

    const later = all();
    later.languages.xx = wording('X');
    s.send('languageTexts', later);
    assert.strictEqual(s.shown().language, 'xx');
});

test('a restart from the admin page reloads the page', () => {
    const s = screen();
    s.connect('en');

    s.send('reloadScreen');

    assert.strictEqual(s.reloads, 1);
});
