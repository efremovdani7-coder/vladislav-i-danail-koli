// US02: търсене с каскадни менюта (марка → модел → поколение → двигател) и филтри.
// Резултатите се обновяват без презареждане; активните филтри се показват като етикети, които се махат с „×“.
(function () {
    'use strict';

    const form = document.getElementById('search-form');
    const results = document.getElementById('search-results');
    const chips = document.getElementById('filter-chips');
    if (!form) return;

    const $ = function (id) { return document.getElementById(id); };
    const thisYear = new Date().getFullYear();
    let page = 1;
    let requestNo = 0;

    // ---------- Годините следват избраното поколение ----------
    function fillYears(years) {
        ['YearFrom', 'YearTo'].forEach(function (id) {
            const sel = $(id);
            const keep = sel.value;
            const list = id === 'YearFrom' ? years.slice().sort(function (a, b) { return a - b; }) : years.slice().sort(function (a, b) { return b - a; });
            sel.innerHTML = '<option value="">—</option>';
            list.forEach(function (y) {
                const o = document.createElement('option');
                o.value = y; o.textContent = y;
                sel.appendChild(o);
            });
            if (list.indexOf(parseInt(keep, 10)) >= 0) sel.value = keep;
        });
    }
    const allYears = [];
    for (let y = thisYear; y >= 1990; y--) allYears.push(y);

    $('GenerationId').addEventListener('change', async function () {
        const gen = $('GenerationId').value;
        if (!gen) { fillYears(allYears); return; }
        try {
            const res = await fetch('/api/catalog/years?generationId=' + gen);
            fillYears(await res.json());
        } catch (e) { /* остава пълният списък */ }
    });

    // ---------- Търсене без презареждане ----------
    function params() {
        const p = new URLSearchParams(new FormData(form));
        for (const [k, v] of [...p.entries()]) { if (v === '' || (k === 'Sort' && v === 'rating')) p.delete(k); }
        if (page > 1) p.set('CurrentPage', page);
        return p;
    }

    async function run() {
        const no = ++requestNo;
        const p = params();
        const url = form.action + (p.toString() ? '?' + p.toString() : '');
        results.style.opacity = '.5';
        try {
            const res = await fetch(url, { headers: { 'X-Requested-With': 'fetch' } });
            const html = await res.text();
            if (no !== requestNo) return;          // по-стара заявка — пропускаме
            results.innerHTML = html;
            history.replaceState(null, '', url);
        } finally {
            if (no === requestNo) results.style.opacity = '1';
        }
        renderChips();
    }

    let timer = null;
    function runSoon() { clearTimeout(timer); timer = setTimeout(run, 120); }

    form.addEventListener('change', function () { page = 1; runSoon(); });
    form.addEventListener('submit', function (e) { e.preventDefault(); page = 1; run(); });

    results.addEventListener('click', function (e) {
        const link = e.target.closest('[data-page]');
        if (!link) return;
        e.preventDefault();
        page = parseInt(link.dataset.page, 10);
        run();
        window.scrollTo({ top: results.offsetTop - 90, behavior: 'smooth' });
    });

    // ---------- Етикети на активните филтри ----------
    const labels = {
        BrandId: 'Марка', ModelId: 'Модел', GenerationId: 'Поколение', EngineName: 'Двигател',
        YearFrom: 'От', YearTo: 'До', Fuel: 'Гориво', Body: 'Купе', Gearbox: 'Кутия', Drive: 'Задвижване',
        MaxMileage: 'Пробег до', PriceFrom: 'Цена от', PriceTo: 'Цена до', MinRating: 'Оценка от'
    };
    // (при махане на марка/модел/поколение зависимите менюта се изчистват автоматично от каскадата)

    function renderChips() {
        chips.innerHTML = '';
        Object.keys(labels).forEach(function (id) {
            const el = $(id);
            if (!el || !el.value || el.disabled) return;
            const text = el.tagName === 'SELECT' ? el.options[el.selectedIndex].text : el.value;
            chips.appendChild(chip(labels[id] + ': ' + text, function () {
                el.value = '';
                el.dispatchEvent(new Event('change', { bubbles: true }));
            }));
        });
        if ($('OnlyVerified').checked) {
            chips.appendChild(chip('Само проверени', function () {
                $('OnlyVerified').checked = false;
                $('OnlyVerified').dispatchEvent(new Event('change', { bubbles: true }));
            }));
        }
    }

    function chip(text, onRemove) {
        const span = document.createElement('span');
        span.className = 'badge rounded-pill text-bg-primary filter-chip';
        span.textContent = text;
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'btn-close btn-close-white ms-2';
        btn.setAttribute('aria-label', 'Махни филтъра ' + text);
        btn.addEventListener('click', onRemove);
        span.appendChild(btn);
        return span;
    }

    renderChips();
})();
