// FIDS SDK v1. Screen designs load it from /sdk/v1/fids-client.js; v1 keeps its API, so a tenant's design does
// not break when the server is updated.
window.FidsClient = (function () {
    // Screen designs are served from here. A page under it was opened by the server for its display client, so it
    // follows the client to another design or version when an admin changes it.
    var DESIGN_PATH_PREFIX = '/screen-designs/';
    var DEFAULT_DISCONNECT_ALERT_MS = 2 * 60 * 1000;
    var RECONNECT_RETRY_DELAYS_MS = [2000, 5000, 10000, 30000];
    var overlayEl = null;
    // The newest displayInfo.texts, so what the SDK itself writes is in the screen's language. English until then.
    var screenTexts = null;

    // One of the server's screen texts with its {placeholders} filled in, or the English given here without one.
    function textOf(texts, key, english, values) {
        var text = (texts && texts[key]) || english;
        Object.keys(values || {}).forEach(function (name) { text = text.split('{' + name + '}').join(String(values[name])); });
        return text;
    }

    function showOverlay() {
        var overlay = ensureOverlay();
        overlay.firstChild.textContent = textOf(screenTexts, 'CONNECTION_LOST', 'CONNECTION LOST');
        overlay.style.display = 'block';
    }

    function ensureOverlay() {
        if (overlayEl) return overlayEl;
        var style = document.createElement('style');
        style.textContent =
            '@keyframes fids-disconnect-flash { 0%, 100% { opacity: 1; } 50% { opacity: 0.15; } }' +
            '#fids-disconnect-overlay { position: fixed; inset: 0; border: 14px solid #ff1414; box-sizing: border-box; ' +
            'z-index: 999999; pointer-events: none; animation: fids-disconnect-flash 1s step-start infinite; }' +
            '#fids-disconnect-overlay span { position: absolute; top: 20px; left: 50%; transform: translateX(-50%); ' +
            'background: #ff1414; color: #fff; font: 700 16px system-ui, sans-serif; padding: 6px 18px; ' +
            'border-radius: 4px; white-space: nowrap; }';
        document.head.appendChild(style);
        overlayEl = document.createElement('div');
        overlayEl.id = 'fids-disconnect-overlay';
        overlayEl.innerHTML = '<span dir="auto"></span>';
        overlayEl.style.display = 'none';
        document.body.appendChild(overlayEl);
        return overlayEl;
    }

    var RESOURCE_EVENTS = ['gateUpdated', 'beltUpdated', 'counterUpdated', 'spotUpdated'];

    function connect(options) {
        var baseUrl = (options.baseUrl || '').replace(/\/$/, '');
        var tenant = options.tenant;
        var name = options.name;
        var screen = options.screen;
        var debug = options.debug !== false;
        var logMessages = options.logMessages === true;
        var disconnectAlertMs = options.disconnectAlertMs || DEFAULT_DISCONNECT_ALERT_MS;
        var onUpdate = options.onUpdate || function () {};
        var onError = options.onError || function () {};
        var onStateChange = options.onStateChange || function () {};
        var onDisplayInfo = options.onDisplayInfo || function () {};
        var onBankSlot = options.onBankSlot || function () {};
        // Set followDesign: false to stay on this page whatever design the server assigns. An admin preview
        // (&preview=1) shows a version that is not live, so it stays too.
        var followDesigns = options.followDesign !== false && !/[?&]preview=1(&|$)/.test(window.location.search);
        // The language the screen asks for: the option, else its address. A screen that asks keeps it through rotation.
        var lang = options.lang || new URLSearchParams(window.location.search).get('lang');

        // Opens the design the server assigned, keeping this page's query (tenant, name, screen and the rest).
        // Only pages the server serves as a design follow: a page hosted elsewhere stays where it is.
        function followDesign(designUrl) {
            if (!followDesigns || window.location.pathname.indexOf(DESIGN_PATH_PREFIX) !== 0) return;
            if (designUrl === window.location.pathname) return;
            log('screen design changed — opening ' + designUrl);
            window.location.replace(designUrl + window.location.search);
        }

        // Sample mode (options.sample or ?sample=<url of a JSON file>): no hub; the page gets the file's displayInfo,
        // bankSlot and items once, as if the server had sent them. For developing a design away from the server.
        var sampleUrl = options.sample || new URLSearchParams(window.location.search).get('sample');
        if (sampleUrl) return runSample(sampleUrl);

        function runSample(url) {
            log('sample mode — reading ' + url);
            var ready = fetch(url, { credentials: 'omit' })
                .then(function (res) {
                    if (!res.ok) throw new Error('Sample data "' + url + '" could not be read (HTTP ' + res.status + ').');
                    return res.json();
                })
                .then(function (sample) {
                    return sampleTexts(url, sample.displayInfo || {}).then(function (info) { return [sample, info]; });
                })
                .then(function (loaded) {
                    var sample = loaded[0];
                    var info = loaded[1];
                    delete info.designUrl;
                    screenTexts = info.texts || null;
                    onDisplayInfo(info);
                    if (sample.bankSlot) onBankSlot(sample.bankSlot);
                    onStateChange('connected');
                    onUpdate((sample.items || []).slice().sort(function (a, b) {
                        return new Date(a.scheduledTime) - new Date(b.scheduledTime);
                    }));
                })
                .catch(function (err) {
                    logError('sample mode failed', err);
                    onError(err);
                });
            return {
                ready: ready,
                stop: function () { return Promise.resolve(); },
                getState: function () { return 'Sample'; },
                isDisconnectAlertVisible: function () { return false; },
                triggerDisconnectAlertNow: function () {}
            };
        }

        // A sample without texts, or one opened with &lang=, takes them from texts-<lang>.json beside it (the design kit
        // has them). Without that file the sample is shown as it is.
        function sampleTexts(sampleFile, info) {
            if (info.texts && !lang) return Promise.resolve(info);
            var file = sampleFile.replace(/[^\/]*$/, '') + 'texts-' + encodeURIComponent(lang || 'en') + '.json';
            return fetch(file, { credentials: 'omit' })
                .then(function (res) { return res.ok ? res.json() : null; })
                .then(function (texts) { return texts ? Object.assign({}, info, texts) : info; })
                .catch(function () { return info; });
        }

        var disconnectTimer = null;

        function startDisconnectTimerIfNeeded() {
            if (disconnectTimer) return;
            disconnectTimer = setTimeout(function () {
                disconnectTimer = null;
                showOverlay();
                log('disconnect alert shown — no connection for ' + disconnectAlertMs + 'ms');
            }, disconnectAlertMs);
        }

        function clearDisconnectState() {
            if (disconnectTimer) {
                clearTimeout(disconnectTimer);
                disconnectTimer = null;
            }
            if (overlayEl) overlayEl.style.display = 'none';
        }

        function handleStateChange(state) {
            if (state === 'connected') clearDisconnectState();
            else startDisconnectTimerIfNeeded();
            onStateChange(state);
        }

        function log() {
            if (!debug) return;
            var args = Array.prototype.slice.call(arguments);
            args.unshift('[FidsClient ' + new Date().toISOString() + ']');
            console.log.apply(console, args);
        }

        function logReceived(target, payload) {
            var size = Array.isArray(payload) ? ' (' + payload.length + ' item(s))' : '';
            console.log('%c[FIDS ← ' + target + '] ' + new Date().toLocaleTimeString() + size, 'color:#1d6fe0;font-weight:600', payload);
        }

        function logError(message, err) {
            console.error('[FidsClient ' + new Date().toISOString() + '] ' + message, err || '');
        }

        if (!tenant || !name) {
            var configError = new Error('FidsClient.connect requires both "tenant" and "name" — the server resolves what this screen shows from its registered display client.');
            logError('bad configuration', configError);
            throw configError;
        }

        log('connect() called', { baseUrl: baseUrl, tenant: tenant, name: name });

        var itemsById = new Map();
        // The wording of every language, as the server last sent it: { <code>: { rightToLeft, texts } }. The server then
        // only says which one to show.
        var textCache = null;
        // The language the server last said this screen shows; it may not be in the cache yet.
        var wantedLanguage = null;
        var textsRequested = false;
        // What the screen shows, to hand to the page again in another language or wording.
        var lastInfo = null;
        var lastBankSlot = null;
        var hasSnapshot = false;

        function notify(reason) {
            var items = Array.from(itemsById.values()).sort(function (a, b) {
                return new Date(a.scheduledTime) - new Date(b.scheduledTime);
            });
            log('notify (' + reason + ') — ' + items.length + ' item(s) on board');
            onUpdate(items);
        }

        // Flight-list items are one row per flight (flightId alone is unique). Single-instance
        // resource-board items (Gate/Counter/*Belt/Spot) are one row per (flight, resource code) — a
        // flight can have more than one gate, so the resource code (whichever of gateCode/counterCode/
        // beltCode/spotCode/the bare "code" a removal notice carries is present) is folded into the
        // key too. Overview items (ResourceOverviewItem — one row per code, already grouped
        // server-side) have a "code" but no flightId at all, so the code alone is their key.
        function resourceCodeOf(item) {
            return item.gateCode || item.counterCode || item.beltCode || item.spotCode || item.code;
        }

        function keyFor(item) {
            var resourceCode = resourceCodeOf(item);
            if (!resourceCode) return String(item.flightId);
            return item.flightId === undefined ? String(resourceCode) : (item.flightId + ':' + resourceCode);
        }

        function cached(code) {
            return textCache && Object.prototype.hasOwnProperty.call(textCache, code) ? textCache[code] : null;
        }

        // A displayInfo with the direction and texts of one cached language.
        function inLanguage(info, code) {
            var entry = cached(code);
            return Object.assign({}, info, { language: code, rightToLeft: entry.rightToLeft, texts: entry.texts });
        }

        function sameTexts(a, b) {
            var keys = Object.keys(a || {});
            return keys.length === Object.keys(b || {}).length && keys.every(function (key) { return b[key] === a[key]; });
        }

        // Redraws when what the screen should show differs from what it shows: the language the server said; while
        // there are no texts for it, the one on screen; if that one was removed, English. Never nothing. The page gets
        // the calls it got when it connected (displayInfo, bankSlot, the data), so it redraws without reconnecting.
        function showLanguage() {
            if (!lastInfo) return;
            var code = cached(wantedLanguage) ? wantedLanguage : cached(lastInfo.language) ? lastInfo.language : 'en';
            var entry = cached(code);
            if (!entry || (code === lastInfo.language && entry.rightToLeft === !!lastInfo.rightToLeft &&
                sameTexts(entry.texts, lastInfo.texts))) return;
            log('showing language ' + code);
            lastInfo = inLanguage(lastInfo, code);
            screenTexts = lastInfo.texts;
            if (overlayEl && overlayEl.style.display !== 'none') showOverlay();
            onDisplayInfo(lastInfo);
            if (lastBankSlot) onBankSlot(lastBankSlot);
            if (hasSnapshot) notify('language');
        }

        function applyTexts(message) {
            if (!message || !message.languages) return;
            textCache = message.languages;
            showLanguage();
        }

        // Asks for the texts again when told to show a language the cache does not have. The screen stays as it is
        // until they arrive, and if they still lack it, until the server next sends texts.
        function requestTexts(connection) {
            if (textsRequested) return;
            textsRequested = true;
            connection.invoke('GetLanguageTexts').then(function (message) {
                textsRequested = false;
                if (logMessages) logReceived('GetLanguageTexts', message);
                applyTexts(message);
            }).catch(function (err) {
                textsRequested = false;
                logError('could not get the screen texts', err);
            });
        }

        function applySnapshot(items) {
            hasSnapshot = true;
            itemsById.clear();
            items.forEach(function (item) { itemsById.set(keyFor(item), item); });
            log('snapshot applied — ' + items.length + ' item(s)', items);
            notify('snapshot');
        }

        // A resource board (Gate/Counter/*Belt/Spot) delta can be a real dataset item, or a removal
        // notice ({ flightId, code }, no "designators") sent when a flight no longer carries that
        // resource at all (e.g. its gate was reassigned) — the row is dropped instead of upserted.
        function applyDelta(item) {
            if (!item) return;
            var key = keyFor(item);
            if (item.designators === undefined) {
                log('resource unassigned — removing', item);
                itemsById.delete(key);
                notify('removed:' + key);
                return;
            }
            log('delta received', item);
            itemsById.set(key, item);
            notify('delta:' + key);
        }

        var hubUrl = baseUrl + '/hubs/board?tenant=' + encodeURIComponent(tenant) + '&name=' + encodeURIComponent(name) +
            (screen ? '&screen=' + encodeURIComponent(screen) : '') +
            (lang ? '&lang=' + encodeURIComponent(lang) : '');

        var stopped = false;
        var currentConnection = null;
        var reconnectTimer = null;
        var reconnectAttempt = 0;

        function scheduleReconnect() {
            if (stopped || reconnectTimer) return;

            var delay = RECONNECT_RETRY_DELAYS_MS[Math.min(reconnectAttempt, RECONNECT_RETRY_DELAYS_MS.length - 1)];
            reconnectAttempt++;
            log('will retry connect() in ' + delay + 'ms (attempt ' + reconnectAttempt + ')');
            reconnectTimer = setTimeout(function () {
                reconnectTimer = null;
                attemptConnect();
            }, delay);
        }

        function attemptConnect() {
            if (stopped) return Promise.resolve();
            // A new connection starts over with displayInfo; the cached texts stay until the server sends new ones.
            lastInfo = null;
            textsRequested = false;

            log('building hub connection', hubUrl);
            var connection = new signalR.HubConnectionBuilder()
                // No cookies: a screen design runs sandboxed in an origin of its own, and screens never sign in.
                .withUrl(hubUrl, { withCredentials: false })
                .withAutomaticReconnect()
                .configureLogging(debug ? signalR.LogLevel.Information : signalR.LogLevel.Warning)
                .build();
            currentConnection = connection;

            // Every message the server sends, logged as it arrives (logMessages) before it is applied.
            function on(target, handler) {
                connection.on(target, function (payload, extra) {
                    if (logMessages) logReceived(target, payload);
                    handler(payload, extra);
                });
            }

            on('displayInfo', function (info) {
                log('display info', info);
                // The design may have changed while this screen was offline.
                if (info && info.designUrl) followDesign(info.designUrl);
                wantedLanguage = info && info.language;
                // The texts are not in displayInfo: they come from the cache, which the server filled just before.
                if (info) {
                    var code = cached(info.language) ? info.language : 'en';
                    if (cached(code)) info = inLanguage(info, code);
                    if (code !== wantedLanguage || !cached(code)) requestTexts(connection);
                }
                lastInfo = info;
                lastBankSlot = null;
                hasSnapshot = false;
                screenTexts = (info && info.texts) || screenTexts;
                onDisplayInfo(info);
            });
            on('languageTexts', applyTexts);
            on('languageChanged', function (change) {
                if (!change) return;
                wantedLanguage = change.language;
                if (!cached(wantedLanguage)) requestTexts(connection);
                showLanguage();
            });
            on('bankSlot', function (slot) {
                log('bank slot', slot);
                lastBankSlot = slot;
                onBankSlot(slot);
            });
            on('boardSnapshot', applySnapshot);
            on('flightUpdated', applyDelta);
            RESOURCE_EVENTS.forEach(function (evt) { on(evt, applyDelta); });
            // An admin published a design, changed a default or moved a display client to another design.
            on('designChanged', function () {
                fetch(baseUrl + '/api/screens/resolve?tenant=' + encodeURIComponent(tenant) + '&name=' + encodeURIComponent(name),
                    { credentials: 'omit' })
                    .then(function (res) { return res.ok ? res.json() : null; })
                    .then(function (design) { if (design && design.url) followDesign(design.url); })
                    .catch(function (err) { logError('could not look up the screen design', err); });
            });
            // An admin restarted this screen: the page is loaded again (the device is not restarted).
            on('reloadScreen', function () { window.location.reload(); });
            // The server words the message, and the title to put over it, in the screen's language.
            on('boardError', function (message, title) {
                logError('server rejected this board connection', message);
                var error = new Error(message);
                if (title) error.title = title;
                onError(error);
            });
            connection.onreconnecting(function (err) {
                logError('SignalR reconnecting (connection dropped)', err);
                lastInfo = null;
                textsRequested = false;
                handleStateChange('reconnecting');
            });
            connection.onreconnected(function (connectionId) {
                log('SignalR reconnected', connectionId);
                reconnectAttempt = 0;
                handleStateChange('connected');
            });
            connection.onclose(function (err) {
                // Fires both on a clean stop() and once SignalR's own automatic-reconnect gives up
                // for good — only the latter should trigger our own outer retry loop.
                if (stopped) return;
                if (err) logError('SignalR connection closed unexpectedly', err);
                else log('SignalR connection closed');
                handleStateChange('closed');
                scheduleReconnect();
            });

            log('starting SignalR connection...');
            return connection.start()
                .then(function () {
                    log('SignalR connected', { connectionId: connection.connectionId });
                    reconnectAttempt = 0;
                    handleStateChange('connected');
                })
                .catch(function (err) {
                    logError('connect() failed — is Aero.Fids.Service running and reachable at "' + (baseUrl || '(same origin)') + '"? Check the tenant id and the display client name you passed.', err);
                    handleStateChange('failed');
                    onError(err);
                    scheduleReconnect();
                });
        }

        startDisconnectTimerIfNeeded();
        var ready = attemptConnect();

        return {
            ready: ready,
            stop: function () {
                log('stop() called');
                stopped = true;
                if (reconnectTimer) {
                    clearTimeout(reconnectTimer);
                    reconnectTimer = null;
                }
                clearDisconnectState();
                return currentConnection ? currentConnection.stop() : Promise.resolve();
            },
            getState: function () {
                return currentConnection ? currentConnection.state : 'Disconnected';
            },
            isDisconnectAlertVisible: function () {
                return !!overlayEl && overlayEl.style.display !== 'none';
            },
            triggerDisconnectAlertNow: function () {
                clearTimeout(disconnectTimer);
                disconnectTimer = null;
                showOverlay();
            }
        };
    }

    // What the screen URL says: /screen/?tenant=..&name=..&screen=..&lang=..&rows=..&debug=1&log=0&sample=..
    function params() {
        var query = new URLSearchParams(window.location.search);
        var rows = Number(query.get('rows'));
        return {
            tenant: query.get('tenant'),
            name: query.get('name'),
            screen: query.get('screen'),
            lang: query.get('lang'),
            rows: rows > 0 ? rows : null,
            debug: query.get('debug') === '1',
            logMessages: query.get('log') !== '0',
            sample: query.get('sample'),
            preview: query.get('preview') === '1'
        };
    }

    // The airport's wall clock, from the displayInfo the server sends. A screen PC may be set to any time zone, so a
    // design never uses its own. Returns time(date) "HH:mm:ss", date(date) "Friday 5 December 2026" and
    // format(date, options) for any other Intl.DateTimeFormat options; date defaults to now.
    function clock(info, locale) {
        locale = locale || 'en-GB';
        var zone = info && info.timeZone;
        var shift = 0;
        try {
            if (!zone) throw new RangeError('no time zone');
            new Intl.DateTimeFormat(locale, { timeZone: zone });
        } catch (err) {
            // A browser that does not know the zone: shift by the offset the server worked out and show it as UTC.
            shift = ((info && info.utcOffsetMinutes) || 0) * 60000;
            zone = 'UTC';
        }

        function format(date, formatOptions) {
            var opts = Object.assign({ timeZone: zone }, formatOptions);
            return new Intl.DateTimeFormat(locale, opts).format(new Date((date || new Date()).getTime() + shift));
        }

        return {
            timeZone: zone,
            format: format,
            time: function (date) { return format(date, { hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' }); },
            date: function (date) { return format(date, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }); }
        };
    }

    // The locale to format dates in for the screen's language: the language itself with the Gregorian calendar and
    // the digits the flight times use; British English for English and for a language the browser does not know.
    function locale(info) {
        var language = info && info.language;
        if (!language || language === 'en') return 'en-GB';
        try {
            var wanted = language + '-u-ca-gregory-nu-latn';
            return Intl.DateTimeFormat.supportedLocalesOf(wanted).length ? wanted : 'en-GB';
        } catch (err) {
            return 'en-GB';
        }
    }

    // The part of a list one screen shows. A single screen shows the first rowsPerScreen items. In a bank
    // (info.bankName set) the screens show one continuous list, screen 2 starting where screen 1 ends; the server's
    // bankSlot says which part this screen shows among the screens that are connected, so the first flights stay
    // visible when a screen is off. Returns { items, slot, position, size, label }.
    function bankSlice(items, info, bankSlot, rowsPerScreen) {
        var list = items || [];
        var inBank = !!(info && info.bankName);
        var position = inBank ? Math.max(1, info.bankPosition || 1) : 1;
        var size = inBank ? info.bankSize : 1;
        var slot = inBank && bankSlot ? bankSlot.slot : position;
        var start = (slot - 1) * rowsPerScreen;
        var texts = info && info.texts;
        var label = inBank ? textOf(texts, 'BANK_SCREEN', 'Screen {position} of {total}', { position: position, total: size }) : '';
        if (inBank && slot !== position) {
            label += ' · ' + textOf(texts, 'BANK_PART', 'showing part {part} ({online} online)',
                { part: slot, online: bankSlot ? bankSlot.live : 1 });
        }
        return { items: list.slice(start, start + rowsPerScreen), slot: slot, position: position, size: size, label: label };
    }

    // The airports of a flight's route in the order the flight passes them (an arrival: origin, then the airport before it;
    // a departure: the airport after it, then the final destination), as [{ code, name, countryName }]. A flight with a
    // single route airport, or an item without routeAirports (older data), gives one airport made from routeAirportCode,
    // routeAirportName and routeCountryName, so a design can use this for every flight.
    function routeAirports(item) {
        if (item && item.routeAirports && item.routeAirports.length > 1) return item.routeAirports;
        return [{ code: item && item.routeAirportCode || '', name: item && item.routeAirportName, countryName: item && item.routeCountryName }];
    }

    // The airport to show at a rotation step (0, 1, 2 ...): step 0 is the first airport, and it wraps around.
    // Every flight of a screen uses the same step, so they change together.
    function routeAirportAt(item, step) {
        var list = routeAirports(item);
        var n = Math.floor(step) || 0;
        return list[((n % list.length) + list.length) % list.length];
    }

    // The seconds each route airport stays: info.routeRotationSeconds from the server, 3 when the data has none, never
    // under 2 so that the text can be read.
    function routeRotationMs(info) {
        var seconds = Number(info && info.routeRotationSeconds);
        return Math.max(2, seconds > 0 ? seconds : 3) * 1000;
    }

    // Calls onStep(step) with 1, 2, 3 ... every routeRotationSeconds (step 0 is what the screen starts on). Call it again
    // after a new displayInfo; stop it by calling what it returns. The timer is on the screen, nothing is sent by the server.
    function routeRotation(info, onStep) {
        var step = 0;
        var timer = setInterval(function () { step += 1; onStep(step); }, routeRotationMs(info));
        return function () { clearInterval(timer); };
    }

    // The designators a flight is shown under, the operating one first and then its code shares, as
    // [{ airlineCode, flightNumber, airlineName }]. Always at least one, so a design can use this for every item.
    function designators(item) {
        var list = item && item.designators && item.designators.length > 0 ? item.designators : [{ airlineCode: '', flightNumber: '' }];
        return list.map(function (d, i) {
            return {
                airlineCode: d.airlineCode, flightNumber: d.flightNumber,
                airlineName: d.airlineName || (i === 0 && item ? item.airlineName : undefined)
            };
        });
    }

    // The designator to show at a rotation step (the step of routeRotation): step 0 is the operating one, and it wraps around.
    function designatorAt(item, step) {
        var list = designators(item);
        var n = Math.floor(step) || 0;
        return list[((n % list.length) + list.length) % list.length];
    }

    return {
        version: '1', connect: connect, params: params, clock: clock, locale: locale, bankSlice: bankSlice,
        routeAirports: routeAirports, routeAirportAt: routeAirportAt, routeRotation: routeRotation,
        designators: designators, designatorAt: designatorAt
    };
})();
