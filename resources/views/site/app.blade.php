{{-- The first screen of the Kasib apps (Android and desktop): the address of the business, to sign in there.
     The app remembers the business it reached, and opens it directly next time. --}}
<!DOCTYPE html>
<html lang="{{ str_replace('_', '-', app()->getLocale()) }}" dir="{{ text_dir() }}" data-bs-theme="light">
<head>
    @include('partials.head', ['title' => __('Sign in')])
    <link rel="stylesheet" href="{{ asset_v('css/site.css') }}">
    <meta name="theme-color" content="#0f4c3a">
</head>
<body class="ks-site ks-app">
<main class="ks-app-main ks-girih">
    <div class="ks-app-card">
        <x-brand-wordmark :height="54" />
        <h1>{{ __('Sign in to your business') }}</h1>
        <p>{{ __('Every business has its own address. Type yours and sign in there.') }}</p>
        @if (session('danger'))<div class="alert alert-danger" role="alert">{{ session('danger') }}</div>@endif
        <form method="GET" action="{{ route('site.open') }}">
            <label class="visually-hidden" for="address">{{ __('Address of your business') }}</label>
            <div class="ks-app-address" dir="ltr">
                <input type="text" id="address" name="address" required autocomplete="off" autocapitalize="none" spellcheck="false" placeholder="kabul" autofocus>
                <span>.{{ config('tenancy.base_domain') }}</span>
            </div>
            <button type="submit" class="ks-btn ks-btn-green ks-btn-lg ks-btn-block">{{ __('Sign in') }}</button>
        </form>
        <p class="ks-app-new">{{ __('No business yet?') }} <a href="{{ route('site.register') }}">{{ __('Register your business') }}</a></p>
        <form method="POST" action="{{ route('preferences.locale') }}" class="ks-langs ks-app-langs">
            @csrf
            @foreach (config('app.locales') as $code => $language)
                <button type="submit" name="locale" value="{{ $code }}" lang="{{ $code }}" class="{{ app()->getLocale() === $code ? 'active' : '' }}">{{ $code === 'en' ? 'English' : $language }}</button>
            @endforeach
        </form>
    </div>
    <p class="ks-app-by">{{ __(':name is made by Fida Technologies, Kabul.', ['name' => __(config('app.name'))]) }} · <a href="{{ route('site.privacy') }}">{{ __('Privacy policy') }}</a></p>
</main>
</body>
</html>
