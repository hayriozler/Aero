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

    function esc(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    function showMessage(title, text) {
        el('message').innerHTML = '<strong>' + esc(title) + '</strong><div>' + esc(text) + '</div>';
        el('message').hidden = false;
    }

    function hideMessage() {
        el('message').hidden = true;
    }

    // The airport's wall clock (FidsClient.clock), set once the server has sent the tenant's time zone. Until then
    // it is blank: this PC may be set to any time zone, so its own is never used.
    var airportClock = null;

    function tick() {
        if (!airportClock) return;
        var now = new Date();
        el('clock').textContent = airportClock.time(now);
        el('date').textContent = airportClock.date(now);
    }

    function designators(list) {
        if (!list || list.length === 0) return '';
        return list.map(function (d) { return d.airlineCode + ' ' + d.flightNumber; }).join(' / ');
    }

    // City or airport name from the Flight reference data; the code when it is not known.
    function placeOf(f) {
        return f.routeAirportName || f.routeAirportCode;
    }

    function airlineOf(f) {
        return f.airlineName || mainAirline(f.designators);
    }

    function mainAirline(list) {
        return list && list.length > 0 ? list[0].airlineCode : '';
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

    // Remarks use the server's internal statuses (SCHEDULED, BOARDING, DEPARTED, LANDED, CANCELLED, DIVERTED).
    function departureRemark(f) {
        switch (f.status) {
            case 'CANCELLED': return { text: 'Cancelled', cls: 'alert' };
            case 'DIVERTED': return { text: 'Diverted', cls: 'alert' };
            case 'DEPARTED': return { text: 'Departed', cls: 'muted' };
            case 'BOARDING': return { text: 'Boarding', cls: 'ok' };
        }
        if (isLate(f)) return { text: 'Delayed ' + f.estimatedTimeLocal, cls: 'alert' };
        if (resourceOpen(f, 'Gate')) return { text: 'Go to gate', cls: 'warn' };
        if (resourceOpen(f, 'Counter')) return { text: 'Check-in open', cls: 'info' };
        return { text: '', cls: 'muted' };
    }

    function arrivalRemark(f) {
        switch (f.status) {
            case 'CANCELLED': return { text: 'Cancelled', cls: 'alert' };
            case 'DIVERTED': return { text: 'Diverted', cls: 'alert' };
            case 'LANDED':
                return resourceOpen(f, 'Belt')
                    ? { text: 'Baggage on belt', cls: 'ok' }
                    : { text: 'Landed ' + (f.estimatedTimeLocal || ''), cls: 'ok' };
        }
        if (isLate(f)) return { text: 'Expected ' + f.estimatedTimeLocal, cls: 'info' };
        return { text: '', cls: 'muted' };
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
        var remark = dep ? departureRemark(f) : arrivalRemark(f);
        var cancelled = f.status === 'CANCELLED' ? ' class="row--cancelled"' : '';
        var res = dep ? counterRange(codesOf(f, 'Counter')) : codesOf(f, 'Belt').join(', ');
        var gate = dep ? codesOf(f, 'Gate').join(', ') : '';
        return '<tr' + cancelled + '>' +
            '<td class="c-time">' + esc(f.scheduledTimeLocal) + '</td>' +
            '<td class="c-place">' + esc(placeOf(f)) + '</td>' +
            '<td class="c-flight">' + esc(designators(f.designators)) + '</td>' +
            '<td class="c-res">' + (res ? '<span class="chip">' + esc(res) + '</span>' : '') + '</td>' +
            (dep ? '<td class="c-gate">' + esc(gate) + '</td>' : '') +
            '<td class="c-remark remark--' + remark.cls + '">' + esc(remark.text) + '</td>' +
            '</tr>';
    }

    function boardTable(rows) {
        var dep = isDeparture();
        return '<table class="board"><thead><tr>' +
            '<th class="c-time">Time</th>' +
            '<th class="c-place">' + (dep ? 'Destination' : 'Origin') + '</th>' +
            '<th class="c-flight">Flight</th>' +
            '<th class="c-res">' + (dep ? 'Check-in' : 'Belt') + '</th>' +
            (dep ? '<th class="c-gate">Gate</th>' : '') +
            '<th class="c-remark">Remarks</th>' +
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
            ? '<div class="board-empty">' + (isDeparture() ? 'No departures scheduled.' : 'No arrivals scheduled.') + '</div>'
            : boardTable(html);

        var label = part.label;
        el('foot').innerHTML = isDeparture()
            ? '<span class="screen-foot__badge">!</span><span>Have your passport and boarding pass ready. Check-in closes 60 minutes before departure.</span>'
            : '<span class="screen-foot__badge">i</span><span>Welcome. Baggage reclaim and the exit are in the arrival hall.</span>';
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
                return '<div><span>' + esc(f.scheduledTimeLocal) + '</span><span>' + esc(designators(f.designators)) +
                    '</span><span>' + esc(placeOf(f)) + '</span></div>';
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
                logoImg(mainAirline(current.designators)) +
                '<div class="desk__airline">' + esc(airlineOf(current)) + '</div>' +
                '<div class="desk__service">' + esc(current.counterDisplayCode || 'Check-in') + '</div>' +
                '<div class="desk__flight"><span>' + esc(designators(current.designators)) + '</span><span>' + esc(placeOf(current)) + '</span>' +
                '<span class="muted">Departure ' + esc(current.scheduledTimeLocal) + '</span>' +
                (isLate(current) ? '<span class="remark--alert">Delayed ' + esc(current.estimatedTimeLocal) + '</span>' : '') + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">Desk closed</div>' +
                (upcoming.length > 0
                    ? '<div class="desk__flight"><span class="muted">Next: ' + esc(designators(upcoming[0].designators)) + ' to ' +
                      esc(placeOf(upcoming[0])) + ', departs ' + esc(upcoming[0].scheduledTimeLocal) + '</span></div>'
                    : '') +
                '</div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>Security</h2>' +
            '<p>Liquids in hand luggage only in containers of 100 ml or less, packed in one clear plastic bag.</p>' +
            '<p>Power banks and spare batteries go in your hand luggage, never in checked baggage.</p>' +
            nextList('Later at this desk', upcoming) +
            '</aside></div>';
        el('foot').innerHTML = '<span class="screen-foot__badge">!</span><span>Please have your passport and booking reference ready.</span>';
    }

    function gateStatus(f) {
        switch (f.status) {
            case 'CANCELLED': return { text: 'Cancelled', cls: 'alert' };
            case 'BOARDING': return { text: 'Boarding', cls: 'ok' };
            case 'DEPARTED': return { text: 'Departed', cls: 'muted' };
        }
        if (isLate(f)) return { text: 'Delayed ' + f.estimatedTimeLocal, cls: 'alert' };
        if (f.gateStatus === 'OPEN') return { text: 'Gate open', cls: 'warn' };
        return { text: 'Scheduled', cls: 'info' };
    }

    // Departures only: an arrival at this gate is not something passengers act on.
    function renderGate() {
        var flights = items.filter(function (f) { return f.flightType !== 'Arrival' && f.status !== 'DEPARTED'; });
        var current = flights[0];
        var upcoming = flights.slice(1);

        var main;
        if (current) {
            var status = gateStatus(current);
            main = '<div class="desk__main desk__main--open">' +
                logoImg(mainAirline(current.designators)) +
                '<div class="desk__airline">' + esc(designators(current.designators)) +
                (current.airlineName ? ' <span class="desk__airline-name">' + esc(current.airlineName) + '</span>' : '') + '</div>' +
                '<div class="desk__service">' + esc(placeOf(current)) + '</div>' +
                (current.routeCountryName ? '<div class="desk__country">' + esc(current.routeCountryName) + '</div>' : '') +
                '<div class="desk__flight"><span>Departure ' + esc(current.scheduledTimeLocal) + '</span>' +
                (isLate(current) ? '<span class="muted">Expected ' + esc(current.estimatedTimeLocal) + '</span>' : '') + '</div>' +
                '<div class="desk__status desk__status--' + status.cls + '">' + esc(status.text) + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">No departures from this gate</div></div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>Boarding</h2>' +
            '<p>Boarding starts in groups. Please wait until your group is called.</p>' +
            '<p>Have your boarding pass and passport open and ready.</p>' +
            nextList('Later from this gate', upcoming) +
            '</aside></div>';
        el('foot').innerHTML = '<span class="screen-foot__badge">!</span><span>The gate closes 20 minutes before departure.</span>';
    }

    function beltStatus(f, arrival) {
        switch (f.status) {
            case 'CANCELLED': return { text: 'Cancelled', cls: 'alert' };
            case 'DEPARTED': return { text: 'Departed', cls: 'muted' };
        }
        if (f.beltStatus === 'OPEN') return { text: arrival ? 'Baggage on the belt' : 'Belt open', cls: 'ok' };
        if (f.beltStatus === 'CLOSED') return { text: 'Belt closed', cls: 'muted' };
        if (arrival && f.status === 'LANDED') return { text: 'Landed', cls: 'info' };
        if (isLate(f)) return { text: 'Expected ' + f.estimatedTimeLocal, cls: 'warn' };
        return { text: 'Expected ' + (f.estimatedTimeLocal || f.scheduledTimeLocal), cls: 'info' };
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
            var status = beltStatus(current, arrival);
            main = '<div class="desk__main desk__main--open">' +
                logoImg(mainAirline(current.designators)) +
                '<div class="desk__airline">' + esc(designators(current.designators)) +
                (current.airlineName ? ' <span class="desk__airline-name">' + esc(current.airlineName) + '</span>' : '') + '</div>' +
                '<div class="desk__service">' + esc(placeOf(current)) + '</div>' +
                (current.routeCountryName ? '<div class="desk__country">' + esc(current.routeCountryName) + '</div>' : '') +
                '<div class="desk__flight"><span>' + (arrival ? 'Arrival ' : 'Departure ') + esc(current.scheduledTimeLocal) + '</span>' +
                (isLate(current) ? '<span class="muted">Expected ' + esc(current.estimatedTimeLocal) + '</span>' : '') + '</div>' +
                '<div class="desk__status desk__status--' + status.cls + '">' + esc(status.text) + '</div>' +
                '</div>';
        } else {
            main = '<div class="desk__main desk__main--closed"><div class="desk__closed">' +
                (arrival ? 'No baggage on this belt' : 'No flights on this belt') + '</div></div>';
        }

        el('body').innerHTML = '<div class="desk">' + main +
            '<aside class="desk__side"><h2>' + (arrival ? 'Baggage reclaim' : 'Baggage loading') + '</h2>' +
            (arrival
                ? '<p>Please check your bag tag before you take a bag from the belt.</p><p>Trolleys are free of charge.</p>'
                : '<p>Baggage for the flight shown is being loaded from this belt.</p>') +
            nextList(arrival ? 'Next on this belt' : 'Later on this belt', upcoming) +
            '</aside></div>';
        el('foot').innerHTML = '<span class="screen-foot__badge">i</span><span>' +
            (arrival ? 'Report missing or damaged baggage to the baggage service desk.' : 'Baggage is accepted at check-in only.') + '</span>';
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
                showMessage('Screen type not supported', 'Display client "' + info.name + '" is a ' + info.type + ' screen.');
        }
    }

    function withTerminal(title) {
        return info.terminalName ? title + ' · ' + info.terminalName : title;
    }

    function onBankSlot(value) {
        bankSlot = value;
        if (info && info.bankName) renderBoard();
    }

    function onDisplayInfo(value) {
        info = value;
        bankSlot = null;
        airportClock = FidsClient.clock(info);
        hideMessage();
        rowsLaidOut = false;
        switch (info.type) {
            case 'DepartureFlightList': setHeader('departure', 'Departures'); break;
            case 'ArrivalFlightList': setHeader('arrival', 'Arrivals'); break;
            case 'Counter': setHeader('desk', withTerminal('Check-in'), info.resourceCode); break;
            case 'Gate': setHeader('gate', withTerminal('Gate'), info.resourceCode); break;
            case 'ArrivalBelt': setHeader('arrival', withTerminal('Baggage reclaim'), info.resourceCode); break;
            case 'DepartureBelt': setHeader('departure', withTerminal('Baggage loading'), info.resourceCode); break;
            default: setHeader('departure', info.name); break;
        }
        tick();
        render();
    }

    if ((!tenant || !name) && !params.sample) {
        showMessage('Screen not set up', 'Open this page as /screen/?tenant=<tenant id>&name=<display client name>.');
        return;
    }

    showMessage('Connecting', 'Display client "' + name + '"');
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
        debug: params.debug,
        logMessages: params.logMessages,
        onDisplayInfo: onDisplayInfo,
        onBankSlot: onBankSlot,
        onUpdate: function (list) {
            items = list;
            render();
        },
        onError: function (err) {
            showMessage('This screen is not available', err && err.message ? err.message : String(err));
        }
    });
})();
