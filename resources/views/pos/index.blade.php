{{-- The till (POS): products as pictures, a scanner or a search, the cart, and payment in several boxes and currencies. --}}
<!DOCTYPE html>
<html lang="{{ str_replace('_', '-', app()->getLocale()) }}" dir="{{ text_dir() }}" data-bs-theme="light" data-icons="{{ asset_v('icons.svg') }}" data-home="{{ route('dashboard') }}">
<head>
    @include('partials.head')
    <style>
        body{background:#f4f1e8;overflow:hidden}
        .pos{display:grid;grid-template-columns:1fr 420px;grid-template-rows:56px 1fr;height:100vh;height:100dvh}
        .pos-top{grid-column:1/-1;display:flex;align-items:center;gap:12px;padding:0 14px;background:#0f4c3a;color:#fff}
        .pos-top a,.pos-top button{color:#fff}
        .pos-top .title{font-weight:800;font-size:18px}
        .pos-top .who{margin-inline-start:auto;opacity:.85;font-size:14px}
        .pos-left{display:flex;flex-direction:column;min-height:0;padding:12px}
        .pos-search{display:flex;gap:8px}
        .pos-search input{font-size:18px;height:48px;border-radius:14px}
        .pos-cats{display:flex;gap:6px;overflow-x:auto;padding:10px 0 8px;flex:none}
        .pos-cats button{white-space:nowrap;border-radius:999px;border:1px solid #ddd5c2;background:#fff;padding:6px 14px;font-weight:700}
        .pos-cats button.on{background:#0f4c3a;color:#fff;border-color:#0f4c3a}
        .pos-grid{flex:1;overflow-y:auto;display:grid;grid-template-columns:repeat(auto-fill,minmax(140px,1fr));gap:10px;align-content:start;padding-bottom:20px}
        .pos-card{background:#fff;border:1px solid #e7e0cf;border-radius:16px;padding:8px;text-align:center;cursor:pointer;display:flex;flex-direction:column;gap:6px;transition:transform .08s,box-shadow .08s;user-select:none}
        .pos-card:hover{box-shadow:0 6px 16px rgba(0,0,0,.08)}
        .pos-card:active{transform:scale(.97)}
        .pos-card .pic{aspect-ratio:1;border-radius:12px;background:#eef5f1;display:grid;place-items:center;overflow:hidden;font-size:30px;font-weight:800;color:#0f4c3a}
        .pos-card .pic img{width:100%;height:100%;object-fit:contain;background:#fff}
        .pos-card .nm{font-weight:700;font-size:14px;line-height:1.3;max-height:2.6em;overflow:hidden}
        .pos-card .pr{font-weight:800;color:#0f4c3a;direction:ltr}
        .pos-card .st{font-size:12px;color:#8a8270}
        .pos-card .st.low{color:#c0392b}
        .pos-right{background:#fff;border-inline-start:1px solid #e3dccb;display:flex;flex-direction:column;min-height:0}
        .pos-head{padding:12px;display:grid;gap:8px;border-bottom:1px solid #eee6d4}
        .pos-lines{flex:1;overflow-y:auto}
        .pos-line{display:grid;grid-template-columns:1fr auto;gap:4px 8px;padding:10px 12px;border-bottom:1px solid #f1ebde}
        .pos-line .nm{font-weight:700}
        .pos-line .amt{font-weight:800;direction:ltr;text-align:end}
        .pos-line .ctl{display:flex;align-items:center;gap:6px;grid-column:1/-1}
        .pos-line .ctl button{width:34px;height:34px;border-radius:10px;border:1px solid #ddd5c2;background:#faf8f2;font-weight:800}
        .pos-line .ctl input{width:74px;text-align:center;direction:ltr}
        .pos-line .ctl .x{margin-inline-start:auto;color:#c0392b}
        .pos-sum{padding:10px 12px;border-top:1px solid #eee6d4;display:grid;gap:4px}
        .pos-sum .sum-row{margin:0;display:flex;justify-content:space-between;align-items:center}
        .pos-sum .sum-row.total{font-size:26px;font-weight:800;color:#0f4c3a}
        .pos-actions{display:grid;grid-template-columns:1fr 1fr 2fr;gap:8px;padding:0 12px 12px}
        .pos-actions .btn{height:58px;font-weight:800;border-radius:14px}
        .pos-pay{font-size:20px}
        .pos-empty{padding:40px 20px;text-align:center;color:#8a8270}
        .money{direction:ltr;unicode-bidi:isolate}
        .pay-row{display:grid;grid-template-columns:1fr 150px 32px;gap:8px;margin-bottom:8px}
        @media (max-width:900px){.pos{grid-template-columns:1fr;grid-template-rows:56px 1fr 46vh}.pos-right{border-inline-start:0;border-top:1px solid #e3dccb}}
    </style>
</head>
<body>
<div class="pos" id="pos">
    <header class="pos-top">
        <a href="{{ route('dashboard') }}" class="btn btn-sm" title="{{ __('Back') }}" aria-label="{{ __('Back') }}"><x-icon name="arrow-left" /></a>
        <span class="title">{{ __('Till') }}</span>
        <button type="button" class="btn btn-sm btn-outline-light" data-held>{{ __('Held sales') }} <span class="badge bg-warning text-dark" data-held-count>0</span></button>
        <span class="who">{{ $data['business'] }} · {{ $data['user'] }}</span>
    </header>

    <section class="pos-left">
        <div class="pos-search">
            <input type="search" class="form-control" id="pos-find" placeholder="{{ __('Scan a barcode or type a name…') }}" autocomplete="off" autofocus aria-label="{{ __('Scan a barcode or type a name…') }}">
        </div>
        <div class="pos-cats" id="pos-cats" role="tablist"></div>
        <div class="pos-grid" id="pos-grid"></div>
    </section>

    <aside class="pos-right">
        <div class="pos-head">
            <select class="form-select" id="pos-party" aria-label="{{ __('Customer') }}">
                <option value="">{{ __('Cash customer') }}</option>
                @foreach ($data['customers'] as $c)<option value="{{ $c['id'] }}" data-phone="{{ $c['phone'] }}">{{ $c['name'] }}{{ $c['phone'] ? ' · '.$c['phone'] : '' }}</option>@endforeach
            </select>
            <div class="d-flex gap-2">
                <select class="form-select" id="pos-currency" aria-label="{{ __('Currency') }}">
                    @foreach ($data['currencies'] as $c)@if ($c['base'] || $c['rate'])<option value="{{ $c['id'] }}" @selected($c['base'])>{{ $c['code'] }}</option>@endif @endforeach
                </select>
                @if (count($data['warehouses']) > 1)
                    <select class="form-select" id="pos-warehouse" aria-label="{{ __('Warehouse') }}">@foreach ($data['warehouses'] as $w)<option value="{{ $w['id'] }}">{{ $w['name'] }}</option>@endforeach</select>
                @endif
            </div>
        </div>
        <div class="pos-lines" id="pos-lines"></div>
        <div class="pos-sum">
            <div class="sum-row"><span>{{ __('Subtotal') }}</span><span class="money" id="pos-subtotal">0</span></div>
            <div class="sum-row align-items-center"><span>{{ __('Discount') }}</span><input type="text" inputmode="decimal" dir="ltr" class="form-control form-control-sm text-end" style="width:120px" id="pos-discount" value=""></div>
            <div class="sum-row total"><span>{{ __('Total') }}</span><span class="money" id="pos-total">0</span></div>
        </div>
        <div class="pos-actions">
            <button type="button" class="btn btn-light" id="pos-hold">{{ __('Hold') }}</button>
            <button type="button" class="btn btn-light" id="pos-clear">{{ __('Clear') }}</button>
            <button type="button" class="btn btn-primary pos-pay" id="pos-pay">{{ __('Pay') }} <small class="opacity-75">F12</small></button>
        </div>
    </aside>
</div>

{{-- payment --}}
<div class="modal fade" id="pay-modal" tabindex="-1" aria-hidden="true">
    <div class="modal-dialog modal-dialog-centered modal-lg"><div class="modal-content">
        <div class="modal-header"><h5 class="modal-title">{{ __('Payment') }} — <span class="money" id="pay-total"></span></h5><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="{{ __('Close') }}"></button></div>
        <div class="modal-body">
            <div id="pay-rows"></div>
            <button type="button" class="btn btn-sm btn-outline-soft" id="pay-add"><x-icon name="plus" class="me-1" /> {{ __('Another box or currency') }}</button>
            <div class="row g-2 mt-3 align-items-center">
                <div class="col-sm-6"><label class="form-label" for="pay-given">{{ __('Cash given by the customer') }}</label><input type="text" inputmode="decimal" dir="ltr" class="form-control" id="pay-given"></div>
                <div class="col-sm-6"><div class="fs-5 fw-bold" id="pay-change"></div></div>
            </div>
            <div class="mt-3 fs-6" id="pay-left"></div>
            <div class="alert alert-danger mt-3 d-none" id="pay-error"></div>
        </div>
        <div class="modal-footer"><button type="button" class="btn btn-light" data-bs-dismiss="modal">{{ __('Back') }}</button><button type="button" class="btn btn-primary btn-lg" id="pay-ok">{{ __('Finish the sale') }}</button></div>
    </div></div>
</div>

{{-- done --}}
<div class="modal fade" id="done-modal" tabindex="-1" aria-hidden="true" data-bs-backdrop="static">
    <div class="modal-dialog modal-dialog-centered"><div class="modal-content text-center">
        <div class="modal-body p-4">
            <div class="display-6 text-success mb-2">✓</div>
            <h4 id="done-number"></h4>
            <div class="fs-4 fw-bold money mb-3" id="done-total"></div>
            <div class="d-grid gap-2">
                <div class="btn-group">
                    <a class="btn btn-outline-primary" id="done-80" target="_blank">{{ __('Receipt') }} 80 mm</a>
                    <a class="btn btn-outline-primary" id="done-58" target="_blank">58 mm</a>
                    <a class="btn btn-outline-primary" id="done-a4" target="_blank">A4</a>
                </div>
                <a class="btn btn-success" id="done-wa" target="_blank" rel="noopener">WhatsApp</a>
                <button type="button" class="btn btn-primary btn-lg" id="done-new">{{ __('New sale') }}</button>
            </div>
        </div>
    </div></div>
</div>

{{-- held sales --}}
<div class="modal fade" id="held-modal" tabindex="-1" aria-hidden="true">
    <div class="modal-dialog modal-dialog-centered"><div class="modal-content">
        <div class="modal-header"><h5 class="modal-title">{{ __('Held sales') }}</h5><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="{{ __('Close') }}"></button></div>
        <div class="modal-body" id="held-list"></div>
    </div></div>
</div>

@php
    $words = [
    'all' => __('All'), 'empty' => __('Tap a product, scan its barcode or search for it.'), 'none' => __('Nothing found.'),
    'stock' => __('In stock'), 'remove' => __('Remove'), 'worth' => __('worth'), 'change' => __('Change to give back'),
    'left' => __('Left on the account of the customer'), 'needCustomer' => __('A cash customer pays in full. For a sale on credit choose the customer.'),
    'tooMuch' => __('What is paid cannot be more than the total.'), 'emptyCart' => __('Add at least one item.'), 'resume' => __('Resume'),
    'noHeld' => __('No sale is held.'), 'failed' => __('It could not be saved. Check the internet and try again.'), 'noRate' => __('There is no rate for this currency today.'),
];
@endphp
<script>
window.KASIB_POS = {{ Illuminate\Support\Js::from($data) }};
window.KASIB_POS_WORDS = {{ Illuminate\Support\Js::from($words) }};
</script>
<script>
document.addEventListener('DOMContentLoaded', function () {
    var D = window.KASIB_POS, W = window.KASIB_POS_WORDS;
    var $ = function (id) { return document.getElementById(id); };
    var cents = function (v) { v = String(v == null ? '' : v).replace(/[۰-۹]/g, function (d) { return '۰۱۲۳۴۵۶۷۸۹'.indexOf(d); }).replace(/[٠-٩]/g, function (d) { return '٠١٢٣٤٥٦٧٨٩'.indexOf(d); }).replace(/[,\s٬]/g, '').replace('٫', '.'); var n = parseFloat(v); return isFinite(n) ? Math.round(n * 100) : 0; };
    var money = function (c) { var neg = c < 0; c = Math.abs(c); var s = Math.floor(c / 100).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ','); var f = c % 100; return (neg ? '-' : '') + s + (f ? '.' + String(f).padStart(2, '0') : ''); };
    var plain = function (c) { return (c / 100).toFixed(2); };
    var cur = function (id) { return D.currencies.find(function (c) { return c.id == id; }); };
    var rate = function (id) { var c = cur(id); return c ? (c.base ? 1 : parseFloat(c.rate)) : NaN; };
    var convert = function (c, from, to) { if (from == to) return c; var a = rate(from), b = rate(to); return isFinite(a) && isFinite(b) && b ? Math.round(c * a / b) : NaN; };
    var code = function (id) { var c = cur(id); return c ? c.code : ''; };

    var cart = [], category = '', saleCurrency = D.base;

    // ---------------------------------------------------------------- products
    var cats = [];
    D.items.forEach(function (i) { if (i.category && cats.indexOf(i.category) < 0) cats.push(i.category); });
    cats.sort();
    function drawCats() {
        var box = $('pos-cats');
        box.innerHTML = '';
        [''].concat(cats).forEach(function (c) {
            var b = document.createElement('button');
            b.type = 'button'; b.textContent = c || W.all; b.className = c === category ? 'on' : '';
            b.onclick = function () { category = c; drawCats(); drawGrid(); };
            box.appendChild(b);
        });
        box.hidden = cats.length === 0;
    }
    function priceOf(item) { return convert(cents(item.price), D.base, saleCurrency); }
    function drawGrid() {
        var q = $('pos-find').value.trim().toLowerCase();
        var grid = $('pos-grid');
        grid.innerHTML = '';
        var shown = D.items.filter(function (i) { return (!category || i.category === category) && (!q || i.name.toLowerCase().indexOf(q) >= 0 || i.code.toLowerCase().indexOf(q) >= 0); }).slice(0, 300);
        if (!shown.length) { grid.innerHTML = '<div class="pos-empty">' + W.none + '</div>'; return; }
        shown.forEach(function (i) {
            var card = document.createElement('div');
            card.className = 'pos-card'; card.tabIndex = 0; card.setAttribute('role', 'button');
            var pic = i.image ? '<img loading="lazy" alt="" src="' + i.image + '">' : (i.name.trim()[0] || '?');
            var stock = i.track ? '<div class="st' + (parseFloat(i.stock) <= 0 ? ' low' : '') + '">' + W.stock + ': ' + parseFloat(i.stock) + ' ' + i.unit + '</div>' : '';
            card.innerHTML = '<div class="pic">' + pic + '</div><div class="nm"></div><div class="pr">' + money(priceOf(i)) + ' ' + code(saleCurrency) + '</div>' + stock;
            card.querySelector('.nm').textContent = i.name;
            card.onclick = function () { add(i); };
            card.onkeydown = function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); add(i); } };
            grid.appendChild(card);
        });
    }

    // ---------------------------------------------------------------- the cart
    function add(item, qty) {
        var line = cart.find(function (l) { return l.item_id === item.id; });
        if (line) line.qty += (qty || 1); else cart.push({ item_id: item.id, name: item.name, qty: qty || 1, price: priceOf(item) });
        drawCart();
    }
    function subtotal() { return cart.reduce(function (s, l) { return s + Math.round(l.price * l.qty); }, 0); }
    function total() { return subtotal() - cents($('pos-discount').value); }
    function drawCart() {
        var box = $('pos-lines');
        box.innerHTML = '';
        if (!cart.length) box.innerHTML = '<div class="pos-empty">' + W.empty + '</div>';
        cart.forEach(function (l, n) {
            var row = document.createElement('div');
            row.className = 'pos-line';
            row.innerHTML = '<div class="nm"></div><div class="amt">' + money(Math.round(l.price * l.qty)) + '</div>'
                + '<div class="ctl"><button type="button" data-d="-1" aria-label="-1">−</button><input type="text" inputmode="decimal" class="form-control form-control-sm" value="' + l.qty + '" aria-label="qty">'
                + '<button type="button" data-d="1" aria-label="+1">+</button><span class="text-muted">×</span><input type="text" inputmode="decimal" class="form-control form-control-sm" data-price value="' + plain(l.price).replace(/\.00$/, '') + '" aria-label="price">'
                + '<button type="button" class="x" title="' + W.remove + '" aria-label="' + W.remove + '">✕</button></div>';
            row.querySelector('.nm').textContent = l.name;
            row.querySelectorAll('[data-d]').forEach(function (b) { b.onclick = function () { l.qty = Math.max(0, Math.round((l.qty + parseFloat(b.dataset.d)) * 1000) / 1000); if (!l.qty) cart.splice(n, 1); drawCart(); }; });
            var inputs = row.querySelectorAll('input');
            inputs[0].onchange = function () { var q = parseFloat(this.value.replace(',', '.')); if (q > 0) l.qty = q; else cart.splice(n, 1); drawCart(); };
            inputs[1].onchange = function () { l.price = Math.max(0, cents(this.value)); drawCart(); };
            row.querySelector('.x').onclick = function () { cart.splice(n, 1); drawCart(); };
            box.appendChild(row);
        });
        $('pos-subtotal').textContent = money(subtotal()) + ' ' + code(saleCurrency);
        $('pos-total').textContent = money(total()) + ' ' + code(saleCurrency);
    }
    $('pos-discount').oninput = drawCart;
    $('pos-currency').onchange = function () {
        var to = parseInt(this.value, 10);
        cart.forEach(function (l) { l.price = convert(l.price, saleCurrency, to); });
        saleCurrency = to; drawGrid(); drawCart();
    };
    $('pos-clear').onclick = function () { cart = []; $('pos-discount').value = ''; $('pos-party').value = ''; drawCart(); $('pos-find').focus(); };

    // ---------------------------------------------------------------- scanner and search
    var find = $('pos-find');
    find.oninput = drawGrid;
    find.onkeydown = function (e) {
        if (e.key !== 'Enter') return;
        var q = find.value.trim();
        if (!q) return;
        var hit = D.items.find(function (i) { return i.code && i.code === q; }) || (function () { var m = D.items.filter(function (i) { return i.name.toLowerCase().indexOf(q.toLowerCase()) >= 0; }); return m.length === 1 ? m[0] : null; })();
        if (hit) { add(hit); find.value = ''; drawGrid(); }
        e.preventDefault();
    };
    // a scanner types into the page wherever the focus is: send it to the search box
    document.addEventListener('keydown', function (e) {
        if (e.key === 'F12') { e.preventDefault(); openPay(); return; }
        var t = e.target;
        if (t && (t.tagName === 'INPUT' || t.tagName === 'SELECT' || t.tagName === 'TEXTAREA') || document.querySelector('.modal.show')) return;
        if (e.key.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey) find.focus();
    });

    // ---------------------------------------------------------------- holding a sale
    var HELD = 'kasib-pos-held-' + D.user;
    function held() { try { return JSON.parse(localStorage.getItem(HELD) || '[]'); } catch (e) { return []; } }
    function saveHeld(list) { try { localStorage.setItem(HELD, JSON.stringify(list)); } catch (e) {} document.querySelector('[data-held-count]').textContent = list.length; }
    saveHeld(held());
    $('pos-hold').onclick = function () {
        if (!cart.length) return;
        var list = held();
        list.push({ at: new Date().toLocaleTimeString(), cart: cart, party: $('pos-party').value, partyName: $('pos-party').selectedOptions[0].textContent, currency: saleCurrency, discount: $('pos-discount').value, total: money(total()) + ' ' + code(saleCurrency) });
        saveHeld(list);
        $('pos-clear').onclick();
    };
    document.querySelector('[data-held]').onclick = function () {
        var list = held(), box = $('held-list');
        box.innerHTML = list.length ? '' : '<p class="text-muted mb-0">' + W.noHeld + '</p>';
        list.forEach(function (h, n) {
            var row = document.createElement('div');
            row.className = 'd-flex align-items-center gap-2 border-bottom py-2';
            row.innerHTML = '<div class="flex-grow-1"><div class="fw-bold"></div><div class="small text-muted"></div></div><button type="button" class="btn btn-sm btn-primary">' + W.resume + '</button><button type="button" class="btn btn-sm btn-light text-danger">✕</button>';
            row.querySelector('.fw-bold').textContent = h.partyName + ' · ' + h.total;
            row.querySelector('.small').textContent = h.at + ' · ' + h.cart.length + ' ×';
            row.querySelectorAll('button')[0].onclick = function () {
                if (cart.length) $('pos-hold').onclick();
                var now = held(); now.splice(n, 1); saveHeld(now);
                cart = h.cart; $('pos-party').value = h.party; saleCurrency = h.currency; $('pos-currency').value = h.currency; $('pos-discount').value = h.discount;
                drawGrid(); drawCart(); ERP.hideModal($('held-modal'));
            };
            row.querySelectorAll('button')[1].onclick = function () { var now = held(); now.splice(n, 1); saveHeld(now); row.remove(); };
            box.appendChild(row);
        });
        ERP.showModal($('held-modal'));
    };

    // ---------------------------------------------------------------- payment
    function boxOptions(selected) {
        return D.money.map(function (m) { return '<option value="' + m.id + '"' + (m.id == selected ? ' selected' : '') + '>' + m.label.replace(/</g, '&lt;') + '</option>'; }).join('');
    }
    function boxCurrency(id) { var m = D.money.find(function (x) { return x.id == id; }); return m ? m.currency : saleCurrency; }
    function payRow(box, amount) {
        var row = document.createElement('div');
        row.className = 'pay-row';
        row.innerHTML = '<div><select class="form-select">' + boxOptions(box) + '</select><div class="small text-muted mt-1" data-worth></div></div><input type="text" inputmode="decimal" dir="ltr" class="form-control form-control-lg text-end" value="' + (amount ? plain(amount).replace(/\.00$/, '') : '') + '"><button type="button" class="btn btn-light text-danger" aria-label="' + W.remove + '">✕</button>';
        row.querySelector('select').onchange = payDraw;
        row.querySelector('input').oninput = payDraw;
        row.querySelector('button').onclick = function () { row.remove(); payDraw(); };
        $('pay-rows').appendChild(row);
    }
    function payments() {
        return Array.prototype.map.call(document.querySelectorAll('#pay-rows .pay-row'), function (row) {
            var box = parseInt(row.querySelector('select').value, 10), amount = cents(row.querySelector('input').value);
            return { row: row, box: box, amount: amount, worth: convert(amount, boxCurrency(box), saleCurrency) };
        });
    }
    function payDraw() {
        var paid = 0, problem = '';
        payments().forEach(function (p) {
            var c = boxCurrency(p.box);
            p.row.querySelector('[data-worth]').textContent = c == saleCurrency ? '' : (isNaN(p.worth) ? W.noRate : W.worth + ' ' + money(p.worth) + ' ' + code(saleCurrency));
            if (isNaN(p.worth)) problem = W.noRate; else paid += p.worth;
        });
        var left = total() - paid;
        var given = cents($('pay-given').value);
        var first = payments()[0];
        $('pay-change').textContent = given && first && given > first.amount ? W.change + ': ' + money(given - first.amount) + ' ' + code(boxCurrency(first.box)) : '';
        $('pay-left').textContent = left > 0 ? W.left + ': ' + money(left) + ' ' + code(saleCurrency) : '';
        return { paid: paid, left: left, problem: problem };
    }
    $('pay-given').oninput = payDraw;
    function defaultBox(currency) { var m = D.money.find(function (x) { return x.currency == currency; }); return m ? m.id : (D.money[0] || {}).id; }
    function openPay() {
        if (!cart.length) { find.focus(); return; }
        $('pay-rows').innerHTML = '';
        $('pay-given').value = '';
        $('pay-error').classList.add('d-none');
        $('pay-total').textContent = money(total()) + ' ' + code(saleCurrency);
        payRow(defaultBox(saleCurrency), $('pos-party').value ? 0 : total());
        payDraw();
        ERP.showModal($('pay-modal'));
        setTimeout(function () { var i = document.querySelector('#pay-rows input'); if (i) { i.focus(); i.select(); } }, 300);
    }
    $('pos-pay').onclick = openPay;
    $('pay-add').onclick = function () { var other = D.currencies.find(function (c) { return c.id != saleCurrency && (c.base || c.rate); }); payRow(defaultBox(other ? other.id : saleCurrency), 0); payDraw(); };
    function fail(text) { var e = $('pay-error'); e.textContent = text; e.classList.remove('d-none'); }
    $('pay-ok').onclick = function () {
        var state = payDraw();
        if (!cart.length) return fail(W.emptyCart);
        if (state.problem) return fail(state.problem);
        if (state.left < -1) return fail(W.tooMuch);
        if (state.left > 1 && !$('pos-party').value) return fail(W.needCustomer);
        var button = this; button.disabled = true;
        var body = {
            party_id: $('pos-party').value || null, currency_id: saleCurrency, discount: plain(cents($('pos-discount').value)),
            warehouse_id: $('pos-warehouse') ? $('pos-warehouse').value : null,
            lines: cart.map(function (l) { return { item_id: l.item_id, qty: l.qty, price: plain(l.price) }; }),
            payments: payments().filter(function (p) { return p.amount > 0; }).map(function (p) { return { account_id: p.box, amount: plain(p.amount) }; }),
        };
        fetch(D.sell, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'Accept': 'application/json', 'X-CSRF-TOKEN': document.querySelector('meta[name="csrf-token"]').content }, body: JSON.stringify(body) })
            .then(function (r) { return r.json().then(function (j) { return { status: r.status, body: j }; }); })
            .then(function (r) {
                if (!r.body.ok) throw new Error(r.body.message || (r.body.errors ? Object.values(r.body.errors)[0][0] : W.failed));
                ERP.hideModal($('pay-modal'));
                $('done-number').textContent = r.body.number;
                $('done-total').textContent = r.body.total;
                $('done-80').href = r.body.receipt['80']; $('done-58').href = r.body.receipt['58']; $('done-a4').href = r.body.receipt.a4; $('done-wa').href = r.body.whatsapp;
                // what was sold leaves the stock on the screen too
                cart.forEach(function (l) { var i = D.items.find(function (x) { return x.id === l.item_id; }); if (i && i.track) i.stock = String(parseFloat(i.stock) - l.qty); });
                ERP.showModal($('done-modal'));
            })
            .catch(function (e) { fail(e.message || W.failed); })
            .finally(function () { button.disabled = false; });
    };
    $('done-new').onclick = function () { ERP.hideModal($('done-modal')); $('pos-clear').onclick(); drawGrid(); };

    drawCats(); drawGrid(); drawCart();
});
</script>
@include('partials.scripts')
</body>
</html>
