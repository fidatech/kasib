{{-- The public website of the system: what it is, what it costs, and the request form. --}}
<!DOCTYPE html>
<html lang="{{ str_replace('_', '-', app()->getLocale()) }}" dir="{{ text_dir() }}" data-bs-theme="light" data-primary="blue" data-icons="{{ asset_v('icons.svg') }}">
<head>
    @include('partials.head', ['indexable' => true])
    <link rel="stylesheet" href="{{ asset_v('css/site.css') }}">
    <link rel="preload" href="{{ asset('fonts/vazirmatn.woff2') }}" as="font" type="font/woff2" crossorigin>
    <meta name="theme-color" content="#0f4c3a">
    <link rel="canonical" href="{{ url()->current() }}">
    <meta property="og:title" content="{{ $title ?? config('app.name') }}">
    <meta property="og:description" content="{{ $description ?? __('app.meta_description', ['name' => config('app.name')]) }}">
    <meta property="og:type" content="website">
    <meta property="og:image" content="{{ asset('img/kasib-icon-512.png') }}">
</head>
<body class="site-body ks-site">
<a class="visually-hidden-focusable" href="#main">{{ __('Skip to the content') }}</a>
@if ($trial ?? null)
    <div class="ks-topbar">{{ __('Try it free for :days days, nothing to pay up front.', ['days' => $trial]) }}<a href="{{ route('site.register') }}">{{ __('Start now') }} {{ text_dir() === 'rtl' ? '←' : '→' }}</a></div>
@endif
<header class="ks-header" id="ks-header">
    <div class="ks-wrap">
        <a href="{{ url('/') }}" class="ks-brand" aria-label="{{ config('app.name') }}"><x-brand-wordmark :height="44" /></a>
        <nav class="ks-nav" aria-label="{{ __('Main menu') }}">
            <a href="{{ url('/') }}#answers">{{ __('Features') }}</a>
            <a href="{{ url('/') }}#who">{{ __('Who it is for') }}</a>
            <a href="{{ url('/') }}#how">{{ __('How to start') }}</a>
            <a href="{{ url('/') }}#pricing">{{ __('Prices') }}</a>
            @if (\App\Services\Demo::info())<a href="{{ url('/') }}#demo">{{ __('Demo') }}</a>@endif
            <a href="{{ url('/') }}#faq">{{ __('Questions') }}</a>
            @php($ksApps = \App\Http\Controllers\SiteController::downloads())
            @if ($ksApps['play'] || $ksApps['store'] || $ksApps['files'])<a href="{{ url('/') }}#apps" class="ks-nav-app"><x-icon name="download" /> {{ __('Download') }}</a>@endif
        </nav>
        <div class="ks-tools">
            <form method="POST" action="{{ route('preferences.locale') }}" class="ks-langs">
                @csrf
                @foreach (config('app.locales') as $code => $language)
                    <button type="submit" name="locale" value="{{ $code }}" lang="{{ $code }}" class="{{ app()->getLocale() === $code ? 'active' : '' }}">{{ $code === 'en' ? 'EN' : $language }}</button>
                @endforeach
            </form>
            <a class="ks-signin" href="{{ url('/') }}#signin">{{ __('Sign in') }}</a>
            <a class="ks-btn ks-btn-green" href="{{ route('site.register') }}">{{ ($trial ?? null) ? __('Free trial') : __('Register your business') }}</a>
            <button type="button" class="ks-menu-btn" aria-label="{{ __('Main menu') }}" aria-controls="ks-header" onclick="document.getElementById('ks-header').classList.toggle('open')"><span></span></button>
        </div>
    </div>
</header>
<main id="main">
    @if (session('danger'))
        <div class="ks-wrap"><div class="alert alert-danger mt-3 mb-0" role="alert">{{ session('danger') }}</div></div>
    @endif
    @yield('content')
</main>
<footer class="ks-footer">
    <div class="ks-wrap">
        <div class="ks-footer-cols">
            <div>
                <x-brand-wordmark :height="44" white />
                <p>{{ __('Simple accounting for businesses in Afghanistan.') }}</p>
            </div>
            <div>
                <strong>{{ __(config('app.name')) }}</strong>
                <p><a href="{{ url('/') }}#answers">{{ __('Features') }}</a></p>
                <p><a href="{{ url('/') }}#pricing">{{ __('Prices') }}</a></p>
                <p><a href="{{ url('/') }}#faq">{{ __('Questions') }}</a></p>
                @if ($ksApps['play'] || $ksApps['store'] || $ksApps['files'])<p><a href="{{ url('/') }}#apps">{{ __('Get the app') }}</a></p>@endif
            </div>
            <div>
                <strong>{{ __('Links') }}</strong>
                <p><a href="{{ route('site.register') }}">{{ __('Register your business') }}</a></p>
                <p><a href="{{ url('/') }}#signin">{{ __('Sign in') }}</a></p>
                <p><a href="{{ route('admin.login') }}">{{ __('System administration') }}</a></p>
                <p><a href="{{ route('site.privacy') }}">{{ __('Privacy policy') }}</a></p>
                <p><a href="{{ route('site.terms') }}">{{ __('Terms of service') }}</a></p>
            </div>
            <div>
                <strong>{{ $company['company_name'] }}</strong>
                @if ($company['company_address'])<p>{{ $company['company_address'] }}</p>@endif
                @if ($company['company_phone'])<p dir="ltr" class="ks-num"><a href="tel:{{ preg_replace('/[^0-9+]/', '', $company['company_phone']) }}">{{ $company['company_phone'] }}</a></p>@endif
                @if ($company['company_email'])<p><a href="mailto:{{ $company['company_email'] }}">{{ $company['company_email'] }}</a></p>@endif
            </div>
        </div>
        <div class="ks-footer-copy">
            <span>© {{ date('Y') }} {{ config('app.name') }} · <a href="https://fida.af" target="_blank" rel="noopener"><b>Fida Technologies</b></a></span>
        </div>
    </div>
</footer>
<script>(function(){var h=document.getElementById('ks-header');if(!h)return;function f(){h.classList.toggle('scrolled',window.scrollY>40)}f();window.addEventListener('scroll',f,{passive:true});h.querySelectorAll('.ks-nav a').forEach(function(a){a.addEventListener('click',function(){h.classList.remove('open')})})})();</script>
</body>
</html>
