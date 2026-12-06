@extends('layouts.site', ['title' => __('Simple accounting for every business')])

@php
    $name = __(config('app.name'));
    $img = fn ($file) => asset_v('img/site/'.$file);
    $who = [['store', 'Shops'], ['boxes-stacked', 'Wholesale'], ['right-left', 'Sarafs'], ['truck', 'Trade and transport'], ['industry', 'Factories'], ['kit-medical', 'Pharmacies']];
    $answers = [
        ['ks-t-red', 'Debtors', 'Who owes me?', 'Who, how much, in which currency — the largest first.', 'debtors.webp'],
        ['ks-t-green', 'Creditors', 'Whose money is with me?', 'So no trust is ever forgotten.', 'creditors.webp'],
        ['ks-t-gold', 'Roznamcha', 'How much came and went today?', "Yesterday's balance, today's, and the difference.", 'journal.webp'],
        ['ks-t-blue', 'Profit and Loss', 'Did I make a profit this month?', 'No accountant, no headache.', 'profit.webp'],
    ];
    $features = [
        ['ks-ic-g', 'wallet', 'A balance for every currency', 'Afghani, dollar, or any currency you add: each account keeps them apart, so you always see what you hold and what you owe.'],
        ['ks-ic-s', 'receipt', 'Money in and money out', 'Write a receipt in seconds. Print it in three languages or send it to the customer on WhatsApp with his new balance.'],
        ['ks-ic-b', 'right-left', 'Exchange profit, counted for you', 'Record an exchange as it happened. The gain or loss against your rate is worked out by the system.'],
        ['ks-ic-g', 'link', 'Statements customers can open', 'Send a private link and the customer reads his own balance and latest lines, without calling you.'],
        ['ks-ic-s', 'chart-column', 'Reports and Excel', 'Profit and loss, balance sheet, cash forecast and more. Every page downloads as Excel or PDF.'],
        ['ks-ic-b', 'database', 'Your own database, saved every night', 'Each business has a separate database. A backup is made every night and you can download one any time.'],
    ];
    $steps = ($trial ?? null)
        ? [['Register and choose your address', 'Your system opens at once at yourname.:domain.'], ['Add your accounts', 'Type them in, or bring them from Excel with their opening balances.'], ['Start writing', 'Money in, money out, exchange, expense. The books stay balanced behind the forms.']]
        : [['Register', 'Fill in the form with the name of your business and the address you want.'], ['We check and approve', 'Our team looks at the request and contacts you.'], ['Sign in and work', 'Your system is opened at your own address, with the password you chose.']];
    // what each plan holds, when the administrator has not written notes for it
    $planPoints = [
        'starter' => ['For one shop or a small business', ['All accounts and currencies', 'Receipts and WhatsApp statements', 'Reports in Excel and PDF', 'One user']],
        'pro' => ['For a growing business', [__('Everything in :plan', ['plan' => __('Starter')]), 'Users, roles and branches', 'Warehouses and stock', 'Budgets, assets and shareholders', 'AI assistant in your language']],
    ];
    $faq = [
        ['Do I need to know accounting?', 'No. You fill in simple forms and the system keeps the double-entry books behind them.'],
        ['Where is my data kept?', 'Each business has its own database, and a copy is made every night.'],
        ['Does it work on a phone?', 'Yes, on phone and computer, in Dari, Pashto and English.'],
    ];
    if ($trial ?? null) {
        $faq[] = ['What happens after the free days?', 'You choose a plan and carry on with the same data — nothing is lost.'];
    }
    $start = ($trial ?? null) ? __('Try it free for :days days', ['days' => $trial]) : __('Register your business');
@endphp

@section('content')
{{-- the opening: what Kasib is, with the phone, the shopkeeper and live-looking balances --}}
<section class="ks-hero ks-girih">
    <div class="ks-wrap">
        <div class="ks-hero-text">
            <p class="ks-pill"><b>{{ __('New') }}</b>{{ __('Simple accounting for shops, sarafs and traders') }}</p>
            <h1 class="ks-h1">{{ __('Your accounts,') }}
                <span class="ks-mark">{{ __('in your pocket.') }}<svg viewBox="0 0 300 24" preserveAspectRatio="none" aria-hidden="true"><path d="M4 16 C 80 4, 200 4, 296 12" fill="none" stroke="#f2a516" stroke-width="7" stroke-linecap="round"/></svg></span>
                <small>{{ __('Who owes you, whom you owe — in one minute.') }}</small>
            </h1>
            <p class="ks-lead-hero">{{ __(':name replaces the notebook with a simple system: money in and out, exchange, expenses, profit and loss — in afghani, dollars and any currency you hold.', ['name' => $name]) }}</p>
            <div class="ks-actions">
                <a class="ks-btn ks-btn-gold ks-btn-lg" href="{{ route('site.register') }}">{{ $start }}</a>
                <a class="ks-link-play" href="#answers"><i><x-icon name="play" /></i>{{ __('See the real screens') }}</a>
            </div>
            <div class="ks-ticks">
                @if ($trial ?? null)<span><x-icon name="check" class="ks-green" />{{ __('Nothing to pay up front') }}</span>@endif
                <span><x-icon name="check" class="ks-green" /><span lang="fa">دری</span> · <span lang="ps">پښتو</span> · <span lang="en">English</span></span>
                <span><x-icon name="check" class="ks-green" />{{ __('Shamsi dates') }}</span>
            </div>
        </div>

        <div class="ks-stage" aria-label="{{ __('Example') }}">
            <div class="ks-blob ks-girih-light"></div>
            <div class="ks-ring"></div>
            <img class="ks-person ks-photo" src="{{ $img('owner-phone.webp') }}" alt="{{ __('Debtors') }}" width="820" height="1041" fetchpriority="high">
            <div class="ks-chip ks-chip-1 ks-float2"><i class="ks-bg-red ks-red"><x-icon name="arrow-down" /></i><div><small>{{ __('Total debtors') }}</small><strong class="ks-num ks-red">283,600 AFN</strong></div></div>
            <div class="ks-chip ks-chip-2 ks-float3"><i class="ks-bg-green ks-green"><x-icon name="arrow-up" /></i><div><small>{{ __("Today's balance") }}</small><strong class="ks-num ks-green">+1,167,100 AFN</strong></div></div>
            <div class="ks-chip-wa ks-float2"><svg width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="11" fill="#25d366"/><path d="M7 12.5l3 3 7-7" fill="none" stroke="#fff" stroke-width="2.4" stroke-linecap="round"/></svg>{{ __('Receipt sent on WhatsApp') }}</div>
        </div>
    </div>
</section>

<section class="ks-who" id="who">
    <div class="ks-wrap">
        <p>{{ __('Built for:') }}</p>
        @foreach ($who as [$icon, $label])
            <span class="ks-tag"><x-icon :name="$icon" />{{ __($label) }}</span>
        @endforeach
    </div>
</section>

{{-- the notebook against Kasib --}}
<section class="ks-section">
    <div class="ks-wrap">
        <div class="ks-head">
            <p class="ks-kicker">{{ __('We know the problem') }}</p>
            <h2 class="ks-h2">{{ __('A notebook loses your money.') }}</h2>
        </div>
        <div class="ks-versus">
            <div class="ks-vs ks-vs-book">
                <h3>{{ __('With a notebook') }}</h3>
                <ul>
                    <li><s>{{ __('Who owes me? Turn the pages…') }}</s></li>
                    <li><s>{{ __('Dollars and afghanis get mixed up') }}</s></li>
                    <li><s>{{ __('One page torn — the account is gone') }}</s></li>
                    <li><s>{{ __('Month end: profit or loss? Nobody knows') }}</s></li>
                </ul>
                <img src="{{ $img('shopkeeper-ledger.webp') }}" alt="" width="560" height="736" loading="lazy">
            </div>
            <div class="ks-vs ks-vs-kasib ks-girih-light">
                <h3>{{ __('With :name', ['name' => $name]) }}</h3>
                <ul>
                    <li>{{ __('List of debtors — one click') }}</li>
                    <li>{{ __("Each currency's balance, separate and exact") }}</li>
                    <li>{{ __('Your own database, copied every night') }}</li>
                    <li>{{ __('Profit and loss — a ready report') }}</li>
                </ul>
                <img src="{{ $img('shopkeeper-phone.webp') }}" alt="" width="560" height="745" loading="lazy">
            </div>
        </div>
    </div>
</section>

{{-- the four questions, with the real screens --}}
<section class="ks-section ks-cream" id="answers">
    <div class="ks-wrap">
        <div class="ks-head">
            <p class="ks-kicker">{{ __('Four questions, four answers') }}</p>
            <h2 class="ks-h2">{{ __('All your accounts in front of you, in one minute') }}</h2>
            <p class="ks-lead">{{ __('Real screens of :name, as you see them on your phone.', ['name' => $name]) }}</p>
        </div>
        <div class="ks-answers">
            @foreach ($answers as $n => [$tone, $tag, $question, $text, $file])
                <article class="ks-answer ks-lift {{ $tone }}">
                    <span class="ks-badge"><b>{{ $n + 1 }}</b>{{ __($tag) }}</span>
                    <h3>{{ __($question) }}</h3>
                    <p>{{ __($text) }}</p>
                    <div class="ks-screen"><img src="{{ $img($file) }}" alt="{{ __($tag) }}" width="520" height="1098" loading="lazy"></div>
                </article>
            @endforeach
        </div>
    </div>
</section>

<section class="ks-section" id="features">
    <div class="ks-wrap">
        <div class="ks-split-head">
            <h2 class="ks-h2">{{ __('Everything an Afghan business needs') }}</h2>
            <p>{{ __('Simple forms in front, double-entry books behind — no accounting to learn.') }}</p>
        </div>
        <div class="ks-features">
            @foreach ($features as [$tone, $icon, $title, $text])
                <article class="ks-feature ks-lift"><span class="ks-ic {{ $tone }}"><x-icon :name="$icon" /></span><h3>{{ __($title) }}</h3><p>{{ __($text) }}</p></article>
            @endforeach
        </div>
    </div>
</section>

<section class="ks-section ks-how ks-girih-light" id="how">
    <div class="ks-wrap">
        <div class="ks-how-text">
            <p class="ks-kicker">{{ ($trial ?? null) ? __('Less than a minute') : __('Working the same day') }}</p>
            <h2 class="ks-h2">{{ __('Start in three steps') }}</h2>
            <ol class="ks-steps">
                @foreach ($steps as $n => [$title, $text])
                    <li><em>{{ $n + 1 }}</em><strong>{{ __($title) }}</strong><span>{{ __($text, ['domain' => config('tenancy.base_domain')]) }}</span></li>
                @endforeach
            </ol>
            <a class="ks-btn ks-btn-gold ks-btn-lg" href="{{ route('site.register') }}">{{ ($trial ?? null) ? __('Open your system') : __('Register your business') }}</a>
        </div>
        <div class="ks-how-art"><div class="ks-arch"><img class="ks-portrait" src="{{ $img('owner-palm.webp') }}" alt="" width="640" height="827" loading="lazy"></div></div>
    </div>
</section>

@if (\App\Services\Demo::info())
<section class="ks-section ks-demo-wrap"><div class="ks-wrap">@include('site.demo')</div></section>
@endif

<section class="ks-section" id="pricing">
    <div class="ks-wrap">
        <div class="ks-head">
            <p class="ks-kicker">{{ __('Prices') }}</p>
            <h2 class="ks-h2">{{ __('Two plans. One clear price each.') }}</h2>
            <p class="ks-lead">{{ ($trial ?? null) ? __('Free for :days days. Your system opens at once; nothing is paid now.', ['days' => $trial]) : __('In US dollars. The first year includes the setup; after that you pay by the year.') }}</p>
        </div>
        <div class="ks-prices">
            @foreach ($plans as $key => $plan)
                @php([$for, $points] = $planPoints[$key] ?? ['', []])
                <article class="ks-price ks-lift {{ $key === 'pro' ? 'ks-price-pro ks-girih-light' : '' }}">
                    @if ($key === 'pro')<span class="ks-ribbon">★ {{ __('Our pick') }}</span>@endif
                    <h3>{{ __($plan['name']) }}</h3>
                    @if ($for)<p class="ks-for">{{ __($for) }}</p>@endif
                    <p class="ks-amount"><b class="ks-num">${{ $plan['first'] + 0 }}</b><span>{{ __('first year') }}</span></p>
                    <p class="ks-then">{{ __('then :amount a year', ['amount' => '$'.($plan['renewal'] + 0)]) }}</p>
                    <ul>
                        @foreach ($plan['notes'] ?: array_map(fn ($p) => __($p), $points) as $point)<li>{{ $point }}</li>@endforeach
                    </ul>
                    <a class="ks-btn ks-btn-block {{ $key === 'pro' ? 'ks-btn-gold' : 'ks-btn-line' }}" href="{{ route('site.register', ['plan' => $key]) }}">{{ __('Choose :plan', ['plan' => __($plan['name'])]) }}</a>
                </article>
            @endforeach
        </div>
        <p class="ks-price-note">{{ __('In US dollars. The first year includes the setup; after that you pay by the year.') }}</p>
    </div>
</section>

<section class="ks-section" id="faq" style="padding-top:0">
    <div class="ks-wrap">
        <div class="ks-head" style="margin-bottom:30px"><h2 class="ks-h2">{{ __('Your questions') }}</h2></div>
        <div class="ks-faq">
            @foreach ($faq as $n => [$q, $a])
                <details @if ($n === 0) open @endif><summary>{{ __($q) }}</summary><p>{{ __($a) }}</p></details>
            @endforeach
        </div>
    </div>
</section>

@php($apps = \App\Http\Controllers\SiteController::downloads())
@if ($apps['play'] || $apps['store'] || $apps['files'])
<section class="ks-section ks-apps" id="apps" style="padding-top:0">
    <div class="ks-wrap">
        <div class="ks-apps-box ks-girih-light">
            <div class="ks-apps-text">
                <h2>{{ __('Get the app') }}</h2>
                <p>{{ __('Kasib on your phone and your computer: Android and Windows.') }}</p>
            </div>
            <div class="ks-apps-buttons">
                @if ($apps['play'])<a class="ks-store" href="{{ $apps['play'] }}" target="_blank" rel="noopener"><x-icon name="google-play" /><span>{{ __('Get it on Google Play') }}</span></a>@endif
                @if ($apps['store'])<a class="ks-store" href="{{ $apps['store'] }}" target="_blank" rel="noopener"><x-icon name="windows" /><span>{{ __('Get it from Microsoft') }}</span></a>@endif
                @foreach ($apps['files'] as $file)
                    <a class="ks-store ks-store-file" href="{{ $file['url'] }}" download><x-icon name="download" /><span>{{ __('Download for :what', ['what' => __($file['label'])]) }}<small>{{ $file['size'] }}</small></span></a>
                @endforeach
            </div>
            @if (isset($apps['files']['kasib.apk']))
                <div class="ks-apk-help">
                    <div class="ks-apk-qr">{!! \App\Support\QrCode::svg($apps['files']['kasib.apk']['url'], 132) !!}<span>{{ __('Scan with the phone to download') }}</span></div>
                    <div>
                        <strong>{{ __('Installing the Android app without Google Play') }}</strong>
                        <ol>
                            <li>{{ __('Open kasib.af in Chrome on the phone and tap Download for Android, or scan the code.') }}</li>
                            <li>{{ __('Open the downloaded kasib.apk. If the phone asks, allow Chrome to install apps (Settings, then Install unknown apps).') }}</li>
                            <li>{{ __('Tap Install, then Open. Type the address of your business and sign in.') }}</li>
                        </ol>
                        <p>{{ __('If Google Play Protect warns about an unknown app, tap More details, then Install anyway. The file comes from Kasib itself.') }}</p>
                        <p>{{ __('On Samsung phones, Auto Blocker stops apps from outside the Play Store: turn it off for a moment (Settings, Security and privacy, Auto Blocker), install Kasib, then turn it on again.') }}</p>
                    </div>
                </div>
            @endif
        </div>
    </div>
</section>
@endif

<section class="ks-section" id="signin" style="padding-top:0">
    <div class="ks-wrap">
        <div class="ks-open">
            <div>
                <h2>{{ __('Already a client?') }}</h2>
                <p>{{ __('Every business signs in at its own address. Type yours and we take you there.') }}</p>
            </div>
            <form method="GET" action="{{ route('site.open') }}">
                <label class="visually-hidden" for="address">{{ __('Address of your business') }}</label>
                <div class="input-group" dir="ltr">
                    <input type="text" class="form-control" id="address" name="address" required autocomplete="off" autocapitalize="none" spellcheck="false" placeholder="kabul">
                    <span class="input-group-text">.{{ config('tenancy.base_domain') }}</span>
                    <button class="ks-btn ks-btn-green" type="submit">{{ __('Sign in') }}</button>
                </div>
            </form>
        </div>
    </div>
</section>

<section class="ks-cta">
    <div class="ks-wrap">
        <div class="ks-cta-box ks-girih-light">
            <div class="ks-cta-text">
                <h2>{{ __('Put the notebook away.') }}<br><span>{{ __('Start today.') }}</span></h2>
                @if ($trial ?? null)<p>{{ __('Free for :days days. Your system opens at once; nothing is paid now.', ['days' => $trial]) }}</p>@endif
                <a class="ks-btn ks-btn-gold ks-btn-lg" href="{{ route('site.register') }}">{{ $start }}</a>
            </div>
            <img class="ks-portrait ks-noflip" src="{{ $img('owner-arms.webp') }}" alt="" width="620" height="821" loading="lazy">
        </div>
    </div>
</section>
@endsection
