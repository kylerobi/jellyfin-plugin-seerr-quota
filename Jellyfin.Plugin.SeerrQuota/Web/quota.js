'use strict';

/*
 * Seerr Quota: shows a signed-in person their own Seerr request limits on their Jellyfin profile page
 * (how many movies and TV seasons they can still request, and when that next goes up), and a one-line version on the
 * Search page, Jellyfin Enhanced's Seerr Recommendations and Requests, KefinTweaks' Discover, and the pages of Network Pages.
 * On Jellyfin Enhanced's Calendar it shows the numbers on top and marks the days requests come back.
 * The server answers only for the person who is signed in. Nothing is written to Jellyfin's own elements;
 * only elements with this script's own class names are added, and removed again when they no longer apply.
 */
(function () {
    var CARD = 'arQuotaCard';
    var BAR = 'arQuotaBar';
    var DAY = 'arQuotaDay';
    var REFRESH_MS = 60000;
    var lastFetch = 0;
    var lastUser = null;
    var user = null;
    var stamp = '';
    var data = null;
    var busy = false;

    function client() { return typeof ApiClient !== 'undefined' && ApiClient ? ApiClient : null; }
    function onProfile() { return /^#!?\/?userprofile/i.test(location.hash); }
    function onSearch() { return /^#!?\/?search/i.test(location.hash); }

    function ownProfile() {
        var m = /[?&]userId=([0-9a-f-]+)/i.exec(location.hash);
        if (!m) { return true; }
        try { return client().getCurrentUserId().replace(/-/g, '').toLowerCase() === m[1].replace(/-/g, '').toLowerCase(); } catch (e) { return false; }
    }

    function style() {
        if (document.getElementById('arQuotaStyle')) { return; }
        var s = document.createElement('style');
        s.id = 'arQuotaStyle';
        s.textContent =
            '.' + CARD + '{margin:0 auto 1.4em;max-width:50em;padding:1.2em 1.5em;background:rgba(255,255,255,.05);border-radius:1.2em;box-sizing:border-box}' +
            '.' + CARD + ' .arqTitle{font-size:.8em;text-transform:uppercase;letter-spacing:.08em;opacity:.65;margin:0 0 .6em}' +
            '.' + CARD + ' .arqRow{display:flex;justify-content:space-between;align-items:flex-start;gap:1em;padding:.5em 0}' +
            '.' + CARD + ' .arqRow>div:first-child{flex:1 1 auto;min-width:0}' +
            '.' + CARD + ' .arqRow+.arqRow{border-top:1px solid rgba(255,255,255,.1)}' +
            '.' + CARD + ' .arqKind{font-size:1.1em}' +
            '.' + CARD + ' .arqLeft{font-size:1.1em;font-weight:600;white-space:nowrap}' +
            '.' + CARD + ' .arqNote{font-size:.9em;opacity:.7;margin-top:.2em}' +
            '.' + CARD + ' .arqBack{opacity:.95;margin-top:.35em}' +
            '.' + BAR + '{display:flex;flex-wrap:wrap;align-items:center;justify-content:center;gap:.3em 1.4em;margin:.2em auto 1em;padding:.5em 1.2em;max-width:50em;box-sizing:border-box;background:rgba(255,255,255,.05);border-radius:1.4em;font-size:.9em;text-align:center}' +
            '#np .' + BAR + '{max-width:min(50em,calc(100% - 2rem))}' +
            '.' + BAR + ' .arqBarTitle{opacity:.65;text-transform:uppercase;letter-spacing:.08em;font-size:.85em}' +
            '.' + BAR + ' .arqBarNext{opacity:.7}' +
            '.' + DAY + '{margin:.4em;padding:.35em .6em;border-radius:.6em;background:rgba(82,181,75,.22);font-size:.85em;font-weight:600;line-height:1.3;text-align:center;overflow-wrap:anywhere}' +
            '.' + DAY + '.arqDayList{margin:0 0 1em;padding:.7em 1em;text-align:left}' +
            '.' + DAY + ' .arqDayLine{display:flex;flex-wrap:wrap;gap:.2em 1.2em}' +
            '.' + DAY + ' .arqDayLine+.arqDayLine{margin-top:.35em}' +
            '.' + DAY + ' .arqDayTitle{opacity:.7}' +
            '.' + DAY + ' .arqBarNext{opacity:.7}';
        document.head.appendChild(s);
    }

    function when(iso) {
        var d = new Date(iso);
        if (isNaN(d)) { return ''; }
        try { return d.toLocaleString(undefined, { weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' }); } catch (e) { return d.toLocaleString(); }
    }

    var SEASONS = 'TV seasons';

    function next(k) { return k.returns && k.returns[0]; }

    function row(label, k) {
        var r = document.createElement('div');
        r.className = 'arqRow';
        var left = document.createElement('div');
        var kind = document.createElement('div');
        kind.className = 'arqKind';
        kind.textContent = label;
        left.appendChild(kind);
        var right = document.createElement('div');
        right.className = 'arqLeft';
        right.textContent = k ? k.remaining + ' of ' + k.limit + ' left' : 'No limit';
        if (k) {
            var note = document.createElement('div');
            note.className = 'arqNote';
            var per = k.days === 1 ? 'day' : k.days + ' days';
            note.textContent = (label === SEASONS ? 'Each season counts as one request. ' : '') +
                (k.days ? 'Each request comes back ' + (k.days === 1 ? '1 day' : per) + ' after you make it.' : 'This limit doesn\'t reset.');
            left.appendChild(note);
            if (next(k)) {
                var back = document.createElement('div');
                back.className = 'arqNote arqBack';
                back.textContent = 'Next back: ' + when(next(k).at) + ' (+' + next(k).count + ')';
                left.appendChild(back);
            }
        }
        r.appendChild(left);
        r.appendChild(right);
        return r;
    }

    // "on Wed, Dec 30", or "today at 9:37 AM".
    function onDay(iso) {
        var d = new Date(iso);
        return dayKey(d) === dayKey(new Date())
            ? 'today at ' + d.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' })
            : 'on ' + d.toLocaleDateString(undefined, { weekday: 'short', month: 'short', day: 'numeric' });
    }

    // "Movies: 3 of 5 left (+1 on Wed, Dec 30)"; short leaves out when the next one comes back.
    function kindText(label, k, short) {
        var item = document.createElement('span');
        item.className = 'arqBarItem';
        if (!k) { item.textContent = label + ': no limit'; return item; }
        item.textContent = label + ': ' + k.remaining + ' of ' + k.limit + ' left';
        if (!short && next(k)) {
            var n = document.createElement('span');
            n.className = 'arqBarNext';
            n.textContent = ' (+' + next(k).count + ' ' + onDay(next(k).at) + ')';
            n.title = 'Next back: ' + when(next(k).at);
            item.appendChild(n);
        }
        return item;
    }

    // Where the compact bar goes. Each place returns [parent, element to go in front of], or null when that page isn't there.
    // Nothing here needs an add-on: when one isn't installed, its elements never exist.
    var PLACES = {
        search: function () { return onSearch() ? behind('.searchFields') : null; },
        // Jellyfin Enhanced's Seerr Recommendations, as its own page and as a tab on Home: between its title bar and its rows.
        jePage: function () { return inFrontOf('#je-recommendations-container > .je-reco-rows'); },
        jeTab: function () { return inFrontOf('#je-recommendations-container-tab > .je-reco-rows'); },
        // Jellyfin Enhanced's Requests, as its own page and as a tab on Home: under the title.
        jeRequestsPage: function () { return behind('#je-downloads-container > .je-page-topbar'); },
        jeRequestsTab: function () { return behind('#je-downloads-container-tab > .je-page-topbar'); },
        // KefinTweaks marks the home sections with the category picked in its Home / Discover / Pinned buttons.
        // In front of the sections, not among them: it hides everything in there that isn't in the category.
        kefinDiscover: function () {
            return inFrontOf('.homePage:not(.hide) .homeSectionsContainer[data-category="discovery"], .libraryPage:not(.hide) .homeSectionsContainer[data-category="discovery"]');
        },
        // Network Pages: under a network's line of sections and categories. Its page with all networks has nothing to request.
        networkPages: function () {
            var el = document.querySelector('#np:not([hidden]) .np-cats');
            return el ? behindElement(el.closest('.np-bar') || el) : null;
        }
    };

    function behind(selector) {
        var el = document.querySelector(selector);
        return el ? behindElement(el) : null;
    }

    function behindElement(el) {
        var next = el.nextElementSibling;
        while (next && next.classList.contains(BAR)) { next = next.nextElementSibling; }
        return [el.parentNode, next];
    }

    function inFrontOf(selector) {
        var el = document.querySelector(selector);
        return el ? [el.parentNode, el] : null;
    }

    function makeBar(key) {
        var bar = document.createElement('div');
        bar.className = BAR;
        bar.setAttribute('data-aq-place', key);
        var t = document.createElement('span');
        t.className = 'arqBarTitle';
        t.textContent = 'Requests left';
        bar.appendChild(t);
        bar.appendChild(kindText('Movies', data.movie));
        bar.appendChild(kindText(SEASONS, data.tv));
        return bar;
    }

    // Adds, moves or removes bars only where something differs, so watching the page doesn't keep re-triggering this.
    function renderBars() {
        var show = !!(data && data.available);
        Object.keys(PLACES).forEach(function (key) {
            var at = show ? PLACES[key]() : null;
            var bars = document.querySelectorAll('.' + BAR + '[data-aq-place="' + key + '"]');
            var keep = null;
            for (var i = 0; i < bars.length; i++) {
                if (at && !keep && bars[i].parentNode === at[0] && bars[i].nextElementSibling === at[1] && bars[i].aqStamp === stamp) { keep = bars[i]; } else { bars[i].remove(); }
            }
            if (at && !keep) {
                style();
                var bar = makeBar(key);
                bar.aqStamp = stamp;
                at[0].insertBefore(bar, at[1]);
            }
        });
    }

    // Jellyfin Enhanced's Calendar: which day each number comes back, for the person signed in.
    // Its day boxes carry no dates, so the shown range is read (never changed) from its own state.
    function calendars() {
        return document.querySelectorAll('#je-calendar-container .je-calendar-main, #je-calendar-container-tab .je-calendar-main');
    }

    function dayKey(d) { return d.getFullYear() + '-' + d.getMonth() + '-' + d.getDate(); }

    function plural(n, one, many) { return '+' + n + ' ' + (n === 1 ? one : many); }

    function returnsBetween(start, end) {
        var days = {};
        [['movie', 'movie', 'movies'], ['tv', 'TV season', 'TV seasons']].forEach(function (t) {
            var k = data && data.available && data[t[0]];
            (k && k.returns || []).forEach(function (r) {
                var at = new Date(r.at);
                if (at < start || at > end) { return; }
                var day = days[dayKey(at)] || (days[dayKey(at)] = { date: at, counts: {} });
                if (at < day.date) { day.date = at; }
                var c = day.counts[t[0]] || (day.counts[t[0]] = { n: 0, one: t[1], many: t[2] });
                c.n += r.count;
            });
        });
        return days;
    }

    // "+1 movie, +3 TV seasons", or on its own in a day box "+1 movie request, +3 TV season requests".
    function dayText(day, full) {
        return Object.keys(day.counts).map(function (t) {
            var c = day.counts[t];
            return full ? plural(c.n, c.one + ' request', c.one + ' requests') : plural(c.n, c.one, c.many);
        }).join(', ');
    }

    function line(title, items) {
        var row = document.createElement('div');
        row.className = 'arqDayLine';
        var t = document.createElement('span');
        t.className = 'arqDayTitle';
        t.textContent = title;
        row.appendChild(t);
        items.forEach(function (i) { row.appendChild(i); });
        return row;
    }

    function renderCalendars() {
        var mains = calendars();
        if (!mains.length) { return; }
        var page = window.JellyfinEnhanced && window.JellyfinEnhanced.internals && window.JellyfinEnhanced.internals.calendarPage;
        var state = page && page.state;
        if (!state || !page.getRangeForView || state.isLoading) { return; }
        var range = page.getRangeForView(new Date(state.currentDate), state.viewMode);
        var key = stamp + '|' + state.viewMode + '|' + range.start.getTime();
        Array.prototype.forEach.call(mains, function (main) {
            var mine = main.querySelectorAll('.' + DAY);
            if (main.aqKey === key && main.aqCount === mine.length) { return; }
            Array.prototype.forEach.call(mine, function (e) { e.remove(); });
            var days = returnsBetween(range.start, range.end);
            var keys = Object.keys(days);
            var cells = main.querySelectorAll('.je-calendar-day:not(.je-calendar-day-placeholder)');
            var grid = (state.viewMode === 'month' || state.viewMode === 'week') && cells.length;
            if (grid) {
                Array.prototype.forEach.call(cells, function (cell, i) {
                    var date = new Date(range.start);
                    date.setDate(date.getDate() + i);
                    var day = days[dayKey(date)];
                    if (!day) { return; }
                    var chip = document.createElement('div');
                    chip.className = DAY;
                    chip.textContent = dayText(day, true);
                    chip.title = 'Requests you get back from ' + when(day.date);
                    var head = cell.querySelector('.je-calendar-day-header');
                    cell.insertBefore(chip, head ? head.nextSibling : cell.firstChild);
                });
            }
            if (data && data.available) {
                style();
                var top = document.createElement('div');
                top.className = DAY + ' arqDayList';
                // The day and agenda views, and a month or week with no releases, have no box per day: list the days here.
                var list = !grid && keys.length > 0;
                top.appendChild(line('Requests left:', [kindText('Movies', data.movie, list), kindText(SEASONS, data.tv, list)]));
                if (list) {
                    top.appendChild(line('You get back:', keys.map(function (k) { return days[k]; }).sort(function (x, y) { return x.date - y.date; }).map(function (day) {
                        var e = document.createElement('span');
                        e.className = 'arqBarItem';
                        e.textContent = day.date.toLocaleDateString(undefined, { weekday: 'short', month: 'short', day: 'numeric' }) + ': ' + dayText(day);
                        return e;
                    })));
                }
                main.insertBefore(top, main.firstChild);
            }
            main.aqKey = key;
            main.aqCount = main.querySelectorAll('.' + DAY).length;
        });
    }

    function render() {
        renderCalendars();
        if (!onProfile()) { renderBars(); removeCard(); return; }
        var existing = document.querySelector('.' + CARD);
        document.querySelectorAll('.' + BAR).forEach(function (b) { b.remove(); });
        if (!ownProfile() || !data || !data.available) {
            if (existing) { existing.remove(); }
            return;
        }
        if (existing && existing.aqStamp === stamp) { return; }
        if (existing) { existing.remove(); }
        var anchor = document.querySelector('form.updatePasswordForm');
        var parent = anchor ? anchor.parentNode : document.querySelector('#userProfilePage .content-primary, .userProfilePage .content-primary');
        if (!parent) { return; }
        style();
        var card = document.createElement('div');
        card.className = CARD;
        card.aqStamp = stamp;
        var t = document.createElement('div');
        t.className = 'arqTitle';
        t.textContent = 'Requests left';
        card.appendChild(t);
        card.appendChild(row('Movies', data.movie));
        card.appendChild(row(SEASONS, data.tv));
        parent.insertBefore(card, parent.firstChild);
    }

    function removeCard() {
        var c = document.querySelector('.' + CARD);
        if (c) { c.remove(); }
    }

    function wanted() {
        return (onProfile() && ownProfile()) || calendars().length > 0 || Object.keys(PLACES).some(function (k) { return !!PLACES[k](); });
    }

    function currentUser() {
        var c = client();
        try { return (c && c.getCurrentUserId && c.getCurrentUserId()) || null; } catch (e) { return null; }
    }

    function load() {
        var me = currentUser();
        if (!me || busy) { return; }
        busy = true;
        lastFetch = Date.now();
        client().getJSON(client().getUrl('SeerrQuota/Quota')).then(function (r) {
            busy = false;
            if (currentUser() !== me) { return; }
            var text = JSON.stringify(r);
            if (user !== me || text !== stamp) { data = r; user = me; stamp = text; }
            update();
        }, function () { busy = false; });
    }

    // Draws at once from what is known, before the browser paints, so a page that redraws itself doesn't flicker or jump.
    function update() {
        if (data && user !== currentUser()) { data = null; user = null; stamp = ''; }
        render();
        // Once a minute at most, also when it failed, unless someone else signed in.
        var due = Date.now() - lastFetch > REFRESH_MS || lastUser !== currentUser();
        if (due && !document.hidden && wanted()) { lastUser = currentUser(); load(); }
    }

    new MutationObserver(update).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-category'] });
    window.addEventListener('hashchange', update);
    document.addEventListener('visibilitychange', update);
    setInterval(update, 5000);

    // A request was just made or changed from this page (through Jellyfin Enhanced or Network Pages): show the new numbers.
    try {
        new PerformanceObserver(function (list) {
            if (list.getEntries().some(function (e) { return /\/(jellyseerr\/request(\/|$)|arr\/requests\/\d+|networkpages\/requests(\?|$))/i.test(e.name); })) {
                // Twice, because the server reuses an answer for a few seconds.
                setTimeout(load, 1000);
                setTimeout(load, 4500);
            }
        }).observe({ type: 'resource' });
    } catch (e) { /* the numbers still refresh every minute */ }
})();
