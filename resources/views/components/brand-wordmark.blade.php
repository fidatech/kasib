@props(['height' => 38, 'white' => false])
{{-- The full Kasib logo on one line: کاسب | Kasib. white: for dark or green backgrounds. --}}
<img src="{{ asset_v($white ? 'img/kasib-logo-white.svg' : 'img/kasib-logo.svg') }}" height="{{ $height }}" alt="{{ config('app.name') }}" class="kasib-wordmark" style="height: {{ $height }}px; width: auto" {{ $attributes }}>
