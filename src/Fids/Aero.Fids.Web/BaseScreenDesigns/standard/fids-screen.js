// Renders one public FIDS screen. The hub sends "displayInfo" (what this screen is) and then the board;
// every RabbitMQ update the FIDS service receives arrives here as a SignalR delta and redraws the screen.
(function () {
    // Every flight list screen has the same fixed number of lines; the line height follows the screen height.
    var DEFAULT_ROWS = 26;
    var ICONS = {
        departure: '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M2.5 19h19v2h-19zM22.07 9.64c-.21-.8-1.04-1.28-1.84-1.06L14.92 10l-6.9-6.43-1.93.51 4.14 7.17-4.97 1.33-1.97-1.54-1.45.39 2.59 4.49L21 11.49c.81-.23 1.28-1.05 1.07-1.85z"/></svg>',
        arrival: '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M2.5 19h19v2h-19zM9.68 13.27l4.35 1.16 5.31 1.42c.8.21 1.62-.26 1.84-1.06.21-.8-.26-1.62-1.06-1.84l-5.31-1.42-2.76-9.02L10.12 2v8.28L5.15 8.95l-.93-2.32-1.45-.39v5.17l1.6.43 5.31 1.43z"/></svg>',
        desk: '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M17 6h-2V3c0-.55-.45-1-1-1h-4c-.55 0-1 .45-1 1v3H7c-1.1 0-2 .9-2 2v11c0 1.1.9 2 2 2 0 .55.45 1 1 1s1-.45 1-1h6c0 .55.45 1 1 1s1-.45 1-1c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2zm-6.5 0V3.5h3V6h-3z"/></svg>',
        gate: '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M10 4H4v16h6V4zm10 0h-6v16h6V4zM7 13h1v-2H7v2zm10 0h-1v-2h1v2z"/></svg>'
    };

    // tenant, name, screen, rows, debug, logMessages and sample, from the screen's URL.
    var params = FidsClient.params();
    var tenant = params.tenant;
    var name = params.name;

    var el = function (id) { return document.getElementById(id); };
    var info = null;
    // In a bank, the part of the list this screen shows among the connected screens (server bankSlot message).
    var bankSlot = null;
    var items = [];
    var rowsPerScreen = params.rows || DEFAULT_ROWS;
    var rowsLaidOut = false;
    // A flight with more than one route airport, or with code shares, shows them one after another. The step is the same
    // for every flight and for both, so they change together; the timer is started by displayInfo (its routeRotationSeconds is set in Settings), and nothing comes from the server.
    var routeStep = 0;
    var stopRouteRotation = null;

    function esc(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    // A value inside a right-to-left screen that must keep its own left-to-right order: times, flight numbers, codes.
    function ltr(value) {
        return '<bdi dir="ltr">' + esc(value) + '</bdi>';
    }

    // A name in whatever language the flight data has it.
    function bdi(value) {
        return '<bdi>' + esc(value) + '</bdi>';
    }

    // The same two for a value put into a text with {placeholders} (Unicode isolates, since the text is not markup).
    function isolate(value, leftToRight) {
        return (leftToRight ? '\u2066' : '\u2068') + value + '\u2069';
    }

    function showMessage(title, text) {
        el('message').innerHTML = '<strong dir="auto">' + esc(title) + '</strong><div dir="auto">' + esc(text) + '</div>';
        el('message').hidden = false;
    }

    function hideMessage() {
        el('message').hidden = true;
    }

    // The airport's wall clock (FidsClient.clock), set once the server has sent the tenant's time zone. Until then
    // it is blank: this PC may be set to any time zone, so its own is never used.
    var airportClock = null;
    // The same clock writing the date in the screen's language.
    var airportDate = null;

    function tick() {
        if (!airportClock) return;
        var now = new Date();
        el('clock').textContent = airportClock.time(now);
        el('date').textContent = airportDate.date(now);
    }

    // The designator of the current rotation step: the operating flight, then its code shares. The airline name and
    // logo shown with it are those of the same step.
    function designatorOf(f) {
        return FidsClient.designatorAt(f, routeStep);
    }

    function flightNumberOf(f) {
        var d = designatorOf(f);
        return (d.airlineCode + ' ' + d.flightNumber).trim();
    }

    function airlineOf(f) {
        var d = designatorOf(f);
        return d.airlineName || d.airlineCode;
    }

    function hasShares(f) {
        return !!f.designators && f.designators.length > 1;
    }

    function shareMark(f, part) {
        return hasShares(f) ? ' data-share="' + part + '" data-flight="' + esc(f.flightId) + '"' : '';
    }

    // What an element of each part shows of the current designator.
    var SHARE_PARTS = {
        number: function (f) { return ltr(flightNumberOf(f)); },
        airline: function (f) { return bdi(airlineOf(f)); },
        // Gate and belt screens: the flight number with the airline's name beside it.
        title: function (f) {
            var name = designatorOf(f).airlineName;
            return ltr(flightNumberOf(f)) + (name ? ' <span class="desk__airline-name">' + bdi(name) + '</span>' : '');
        },
        logo: function (f) { return logoImg(designatorOf(f).airlineCode); }
    };

    function shareHtml(f, part, tag, cls) {
        return '<' + tag + (cls ? ' class="' + cls + '"' : '') + shareMark(f, part) + '>' + SHARE_PARTS[part](f) + '</' + tag + '>';
    }

    // The logo of a flight with code shares sits in a box of the logo's height, so an airline without a logo moves nothing.
    function logoHtml(f) {
        return hasShares(f) ? shareHtml(f, 'logo', 'div', 'desk__logo-box') : SHARE_PARTS.logo(f);
    }

    // City or airport name from the Flight reference data; the code when it is not known. For a flight with more than one
    // route airport, the one of the current rotation step.
    function placeOf(f) {
        var airport = FidsClient.routeAirportAt(f, routeStep);
        return airport.name || airport.code;
    }

    function countryOf(f) {
        return FidsClient.routeAirportAt(f, routeStep).countryName || '';
    }

    function hasRoute(f) {
        return !!f.routeAirports && f.routeAirports.length > 1;
    }

    function hasRotation(f) {
        return hasRoute(f) || hasShares(f);
    }

    // The place of a flight as markup. A flight with several airports is marked so that the rotation can change its text
    // where it stands: the row, its height and its neighbours are not drawn again.
    function placeHtml(f, tag, cls) {
        var mark = hasRoute(f) ? ' data-route="place" data-flight="' + esc(f.flightId) + '"' : '';
        return '<' + tag + (cls ? ' class="' + cls + '"' : '') + mark + '>' + bdi(placeOf(f)) + '</' + tag + '>';
    }

    // Writes the place, country and designator of the current step into the marked elements.
    function refreshRotations() {
        var byId = {};
        items.forEach(function (f) { byId[f.flightId] = f; });
        Array.prototype.forEach.call(document.querySelectorAll('[data-route]'), function (node) {
            var f = byId[node.getAttribute('data-flight')];
            if (!f) return;
            switch (node.getAttribute('data-route')) {
                case 'place': node.innerHTML = bdi(placeOf(f)); break;
                case 'country': node.innerHTML = bdi(countryOf(f)); break;
                case 'counterNext': node.textContent = counterNextText(f); break;
            }
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-share]'), function (node) {
            var f = byId[node.getAttribute('data-flight')];
            if (f) node.innerHTML = SHARE_PARTS[node.getAttribute('data-share')](f);
        });
    }

    function startRouteRotation() {
        if (stopRouteRotation) stopRouteRotation();
        routeStep = 0;
        stopRouteRotation = FidsClient.routeRotation(info, function (step) {
            routeStep = step;
            if (items.some(hasRotation)) refreshRotations();
        });
    }

    function countryHtml(f) {
        var any = FidsClient.routeAirports(f).some(function (a) { return a.countryName; });
        if (!any) return '';
        var mark = hasRoute(f) ? ' data-route="country" data-flight="' + esc(f.flightId) + '"' : '';
        return '<div class="desk__country"' + mark + '>' + bdi(countryOf(f)) + '</div>';
    }

    function counterNextText(f) {
        return T('COUNTER_NEXT_FLIGHT', { flight: isolate(flightNumberOf(f), true), place: isolate(placeOf(f)), time: f.scheduledTimeLocal });
    }

    function isLate(item) {
        return item.estimatedTimeLocal && item.estimatedTime && item.scheduledTime &&
            new Date(item.estimatedTime) > new Date(item.scheduledTime) && item.estimatedTimeLocal !== item.scheduledTimeLocal;
    }

    function codesOf(flight, kind) {
        return (flight.resources || [])
            .filter(function (r) { return r.kind === kind; })
            .map(function (r) { return r.code; })
            .sort(function (a, b) { return a.localeCompare(b, undefined, { numeric: true }); });
    }

    function resourceOpen(flight, kind) {
        return (flight.resources || []).some(function (r) { return r.kind === kind && r.status === 'OPEN'; });
    }

    // Counters 101,102,103,104 read as "101-104" on the board.
    function counterRange(codes) {
        if (codes.length === 0) return '';
        var consecutive = codes.length > 1 && codes.every(function (c, i) {
            return /^\d+$/.test(c) && (i === 0 || Number(c) === Number(codes[i - 1]) + 1);
        });
        return consecutive ? codes[0] + '-' + codes[codes.length - 1] : codes.join(', ');
    }

    // Every word on the screen comes from displayInfo.texts, which the server fills in the screen's language (see the
    // Languages admin page). These few are needed before the server has said anything, so they are also here in English.
    var BEFORE_CONNECT = {
        TITLE_FLIGHTS: 'Flight information',
        CONNECTING_TITLE: 'Connecting',
        CONNECTING_TEXT: 'Display client "{name}"',
        SETUP_TITLE: 'Screen not set up',
        SETUP_HELP: 'Open this page as {address}',
        UNAVAILABLE_TITLE: 'This screen is not available'
    };

    // {time}, {flight}, {place} and the like in a text are replaced with the values in vars.
    function T(key, vars) {
        var sent = info && info.texts ? info.texts[key] : undefined;
        var text = String(sent === undefined ? BEFORE_CONNECT[key] || '' : sent);
        Object.keys(vars || {}).forEach(function (name) { text = text.split('{' + name + '}').join(vars[name] == null ? '' : vars[name]); });
        return text.trim();
    }

    // A note beside a desk, gate or belt, and the line at the foot of the screen. An emptied text leaves them out.
    function para(key) {
        var text = T(key);
        return text ? '<p>' + esc(text) + '</p>' : '';
    }

    function footLine(badge, key) {
        var text = T(key);
        return text ? '<span class="screen-foot__badge">' + badge + '</span><span>' + esc(text) + '</span>' : '';
    }

    // The server decides which remark a flight gets ({ code, tone, time }); a design only words it, looking the text up by the
    // code. The tone (ok, info, warn, alert, muted) is a CSS class: its colour is set in Settings.
    function remarkOf(remark) {
        if (!remark) return { text: '', tone: 'muted' };
        return { text: T(remark.code, { time: remark.time }), tone: remark.tone || 'muted' };
    }

    // The colours chosen in Settings override the design's own for every tone the server sends.
    function applyRemarkColors(colors) {
        Object.keys(colors || {}).forEach(function (tone) {
            document.documentElement.style.setProperty('--' + tone, colors[tone]);
        });
    }

    function isDeparture() {
        return info.type === 'DepartureFlightList';
    }

    function setHeader(icon, title, code) {
        el('headIcon').innerHTML = ICONS[icon];
        el('headTitle').textContent = title;
        el('headCode').hidden = !code;
        el('headCode').textContent = code || '';
        document.title = title + (code ? ' ' + code : '');
    }

    function boardRow(f) {
        var dep = isDeparture();
        var remark = remarkOf(f.remark);
        var cancelled = f.status === 'CANCELLED' ? ' class="row--cancelled"' : '';
        var res = dep ? counterRange(codesOf(f, 'Counter')) : codesOf(f, 'Belt').join(', ');
        var gate = dep ? codesOf(f, 'Gate').join(', ') : '';
        return '<tr' + cancelled + '>' +
            '<td class="c-time">' + ltr(f.scheduledTimeLocal) + '</td>' +
            placeHtml(f, 'td', 'c-place') +
            shareHtml(f, 'number', 'td', 'c-flight') +
            '<td class="c-res">' + (res ? '<span class="chip">' + ltr(res) + '</span>' : '') + '</td>' +
            (dep ? '<td class="c-gate">' + ltr(gate) + '</td>' : '') +
            '<td class="c-remark remark--' + remark.tone + '">' + esc(remark.text) + '</td>' +
            '</tr>';
    }

    function boardTable(rows) {
        var dep = isDeparture();
        return '<table class="board"><thead><tr>' +
            '<th class="c-time">' + esc(T('COL_TIME')) + '</th>' +
            '<th class="c-place">' + esc(T(dep ? 'COL_DESTINATION' : 'COL_ORIGIN')) + '</th>' +
            '<th class="c-flight">' + esc(T('COL_FLIGHT')) + '</th>' +
            '<th class="c-res">' + esc(T(dep ? 'COL_CHECKIN' : 'COL_BELT')) + '</th>' +
            (dep ? '<th class="c-gate">' + esc(T('COL_GATE')) + '</th>' : '') +
            '<th class="c-remark">' + esc(T('COL_REMARKS')) + '</th>' +
            '</tr></thead><tbody>' + rows + '</tbody></table>';
    }

    // Splits the height under the column headers into the fixed number of lines, and sizes the text to the line.
    function layoutRows() {
        var body = el('body');
        body.innerHTML = boardTable('');
        var head = body.querySelector('thead').getBoundingClientRect().height;
        var rowHeight = Math.floor((body.clientHeight - head) / rowsPerScreen);
        document.documentElement.style.setProperty('--row-h', rowHeight + 'px');
        document.documentElement.style.setProperty('--row-font', Math.round(rowHeight * 0.48) + 'px');
        rowsLaidOut = true;
    }

    function emptyRow() {
        return '<tr class="row--empty"><td class="c-time"></td><td class="c-place"></td><td class="c-flight"></td><td class="c-res"></td>' +
            (isDeparture() ? '<td class="c-gate"></td>' : '') + '<td class="c-remark"></td></tr>';
    }

    function visibleFlights() {
        // Departed and landed flights with baggage delivered drop off a public list once they are history.
        return items.filter(function (f) { return f.status !== 'DEPARTED'; });
    }

    function renderBoard() {
        if (!rowsLaidOut) layoutRows();
        var flights = visibleFlights();
        // No paging. A single screen shows the first lines; a bank shows one continuous list across its screens,
        // and a screen to the right takes over when one before it is offline (FidsClient.bankSlice).
        var part = FidsClient.bankSlice(flights, info, bankSlot, rowsPerScreen);
        var html = part.items.map(boardRow).join('');
        for (var i = part.items.length; i < rowsPerScreen; i++) html += emptyRow();
        el('body').innerHTML = flights.length === 0 && part.slot === 1
            ? '<div class="board-empty">' + esc(T(isDeparture() ? 'EMPTY_DEPARTURES' : 'EMPTY_ARRIVALS')) + '</div>'
            : boardTable(html);

        var label = part.label;
        el('foot').innerHTML = isDeparture() ? footLine('!', 'FOOT_DEPARTURES') : footLine('i', 'FOOT_ARRIVALS');
        if (label) el('foot').innerHTML += '<span class="screen-foot__page">' + esc(label) + '</span>';
    }

    function logoImg(airline) {
        if (!airline) return '';
        return '<img class="desk__logo" alt="" src="/images/airlines/' + encodeURIComponent(airline) + '/lg" onerror="this.remove()" />';
    }

    function nextList(title, flights) {
        if (flights.length === 0) return '';
        return '<div class="desk__next"><h3>' + esc(title) + '</h3>' +
            flights.slice(0, 4).map(function (f) {
                return '<div><span>' + ltr(f.scheduledTimeLocal) + '</span>' + shareHtml(f, 'number', 'span') +
                    placeHtml(f, 'span') + '</div>';
            }).join('') + '</div>';
    }

    // A desk shows the flight it is open for, or the next flight it will open for.
    function renderCounter() {
        var flights = items.filter(function (f) { return f.status !== 'CANCELLED' && f.status !== 'DEPARTED'; });
        var current = flights.find(function (f) { return f.counterStatus === 'OPEN'; });
        var upcoming = flights.filter(function (f) { return f !== current; });

        var main;
        if (current) {
            main = '<div class="desk__main desk__main--open">' +
                logoHtml(current) +
                shareHtml(current, 'airline', 'div', 'desk__airline') +
                '<div class="desk__service">' + esc(current.counterDisplayCode || T('TITLE_CHECKIN')) + '</div>' +
                '<div class="desk__flight">' + shareHtml(current, 'number', 'span') + placeHtml(current, 'span') +
                '<span class="muted">' + esc(T('LABEL_DEPARTURE', { time: current.scheduledTimeLocal })) + '</span>' +
                (isLate(current) ? '<span class="remark--alert">' + esc(T('DELAYED', { time: current.estimatedTimeLocal })) + '</span>' : '') + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">' + esc(T('COUNTER_CLOSED')) + '</div>' +
                (upcoming.length > 0
                    ? '<div class="desk__flight"><span class="muted"' +
                      (hasRotation(upcoming[0]) ? ' data-route="counterNext" data-flight="' + esc(upcoming[0].flightId) + '"' : '') + '>' +
                      esc(counterNextText(upcoming[0])) + '</span></div>'
                    : '') +
                '</div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>' + esc(T('COUNTER_SIDE_TITLE')) + '</h2>' +
            para('COUNTER_SIDE_1') + para('COUNTER_SIDE_2') +
            nextList(T('COUNTER_LATER'), upcoming) +
            '</aside></div>';
        el('foot').innerHTML = footLine('!', 'COUNTER_FOOT');
    }

    // Departures only: an arrival at this gate is not something passengers act on.
    function renderGate() {
        var flights = items.filter(function (f) { return f.flightType !== 'Arrival' && f.status !== 'DEPARTED'; });
        var current = flights[0];
        var upcoming = flights.slice(1);

        var main;
        if (current) {
            var status = remarkOf(current.remark);
            main = '<div class="desk__main desk__main--open">' +
                logoHtml(current) +
                shareHtml(current, 'title', 'div', 'desk__airline') +
                placeHtml(current, 'div', 'desk__service') +
                countryHtml(current) +
                '<div class="desk__flight"><span>' + esc(T('LABEL_DEPARTURE', { time: current.scheduledTimeLocal })) + '</span>' +
                (isLate(current) ? '<span class="muted">' + esc(T('EXPECTED', { time: current.estimatedTimeLocal })) + '</span>' : '') + '</div>' +
                '<div class="desk__status desk__status--' + status.tone + '">' + esc(status.text) + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">' + esc(T('GATE_NONE')) + '</div></div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>' + esc(T('GATE_SIDE_TITLE')) + '</h2>' +
            para('GATE_SIDE_1') + para('GATE_SIDE_2') +
            nextList(T('GATE_LATER'), upcoming) +
            '</aside></div>';
        el('foot').innerHTML = footLine('!', 'GATE_FOOT');
    }

    // Baggage belts: an arrival belt shows the flight whose baggage is on it, a departure belt the flight it loads.
    function renderBelt(arrival) {
        var flights = items.filter(function (f) {
            return f.status !== 'CANCELLED' && f.status !== 'DEPARTED' && f.beltStatus !== 'CLOSED';
        });
        var current = flights.find(function (f) { return f.beltStatus === 'OPEN'; }) || flights[0];
        var upcoming = flights.filter(function (f) { return f !== current; });

        var main;
        if (current) {
            var status = remarkOf(current.remark);
            main = '<div class="desk__main desk__main--open">' +
                logoHtml(current) +
                shareHtml(current, 'title', 'div', 'desk__airline') +
                placeHtml(current, 'div', 'desk__service') +
                countryHtml(current) +
                '<div class="desk__flight"><span>' + esc(T(arrival ? 'LABEL_ARRIVAL' : 'LABEL_DEPARTURE', { time: current.scheduledTimeLocal })) + '</span>' +
                (isLate(current) ? '<span class="muted">' + esc(T('EXPECTED', { time: current.estimatedTimeLocal })) + '</span>' : '') + '</div>' +
                '<div class="desk__status desk__status--' + status.tone + '">' + esc(status.text) + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">' +
                esc(T(arrival ? 'BELT_NONE_ARRIVAL' : 'BELT_NONE_DEPARTURE')) + '</div></div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>' + esc(T(arrival ? 'TITLE_BELT_ARRIVAL' : 'TITLE_BELT_DEPARTURE')) + '</h2>' +
            (arrival ? para('BELT_SIDE_ARRIVAL_1') + para('BELT_SIDE_ARRIVAL_2') : para('BELT_SIDE_DEPARTURE')) +
            nextList(T(arrival ? 'BELT_LATER_ARRIVAL' : 'BELT_LATER_DEPARTURE'), upcoming) +
            '</aside></div>';
        el('foot').innerHTML = footLine('i', arrival ? 'BELT_FOOT_ARRIVAL' : 'BELT_FOOT_DEPARTURE');
    }

    function render() {
        if (!info) return;
        switch (info.type) {
            case 'DepartureFlightList':
            case 'ArrivalFlightList':
                renderBoard();
                break;
            case 'Counter':
                renderCounter();
                break;
            case 'Gate':
                renderGate();
                break;
            case 'ArrivalBelt':
                renderBelt(true);
                break;
            case 'DepartureBelt':
                renderBelt(false);
                break;
            default:
                showMessage(T('UNSUPPORTED_TITLE'), T('UNSUPPORTED_TEXT', { name: info.name, type: info.type }));
        }
    }

    function withTerminal(title) {
        return info.terminalName ? title + ' · ' + info.terminalName : title;
    }

    function onBankSlot(value) {
        bankSlot = value;
        if (info && info.bankName) renderBoard();
    }

    // Right-to-left languages mirror the whole layout.
    function setLanguage() {
        document.documentElement.lang = info.language || 'en';
        document.documentElement.dir = info.rightToLeft ? 'rtl' : 'ltr';
    }

    function onDisplayInfo(value) {
        info = value;
        bankSlot = null;
        airportClock = FidsClient.clock(info);
        airportDate = FidsClient.clock(info, FidsClient.locale(info));
        setLanguage();
        applyRemarkColors(info.remarkColors);
        hideMessage();
        rowsLaidOut = false;
        switch (info.type) {
            case 'DepartureFlightList': setHeader('departure', T('TITLE_DEPARTURES')); break;
            case 'ArrivalFlightList': setHeader('arrival', T('TITLE_ARRIVALS')); break;
            case 'Counter': setHeader('desk', withTerminal(T('TITLE_CHECKIN')), info.resourceCode); break;
            case 'Gate': setHeader('gate', withTerminal(T('TITLE_GATE')), info.resourceCode); break;
            case 'ArrivalBelt': setHeader('arrival', withTerminal(T('TITLE_BELT_ARRIVAL')), info.resourceCode); break;
            case 'DepartureBelt': setHeader('departure', withTerminal(T('TITLE_BELT_DEPARTURE')), info.resourceCode); break;
            default: setHeader('departure', info.name); break;
        }
        startRouteRotation();
        tick();
        render();
    }

    el('headTitle').textContent = T('TITLE_FLIGHTS');

    if ((!tenant || !name) && !params.sample) {
        showMessage(T('SETUP_TITLE'), T('SETUP_HELP', { address: '/screen/?tenant=<tenant id>&name=<display client name>' }));
        return;
    }

    showMessage(T('CONNECTING_TITLE'), T('CONNECTING_TEXT', { name: name || params.sample }));
    tick();
    setInterval(tick, 1000);
    window.addEventListener('resize', function () {
        rowsLaidOut = false;
        render();
    });

    FidsClient.connect({
        tenant: tenant,
        name: name,
        screen: params.screen,
        lang: params.lang,
        debug: params.debug,
        logMessages: params.logMessages,
        onDisplayInfo: onDisplayInfo,
        onBankSlot: onBankSlot,
        onUpdate: function (list) {
            items = list;
            render();
        },
        onError: function (err) {
            showMessage((err && err.title) || T('UNAVAILABLE_TITLE'), err && err.message ? err.message : String(err));
        }
    });
})();
