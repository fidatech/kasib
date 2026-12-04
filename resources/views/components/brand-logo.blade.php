@props(['size' => 32, 'inverse' => false])
{{-- The Kasib mark: the letter ک whose stroke rises as an arrow, with a coin for its dot. inverse: white tile, for dark panels. --}}
<img src="{{ asset_v($inverse ? 'img/kasib-icon-inverse.svg' : 'img/kasib-icon.svg') }}" width="{{ $size }}" height="{{ $size }}" alt="" class="kasib-mark" {{ $attributes }}>
