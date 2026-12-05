{{-- A balance of the statement: green with an arrow up when in credit, red with an arrow down when in debit; no words. --}}
@php($zero = \App\Support\Num::isZero($amount))
@php($up = ! $zero && \App\Support\Num::isPositive($amount))
<td class="text-end text-nowrap {{ ! empty($strong) ? 'fw-semibold' : '' }} {{ $zero ? 'amt-zero' : ($up ? 'amt-in' : 'amt-out') }}">
    @if ($up)<x-icon name="circle-arrow-up" class="bal-arrow" />@elseif (! $zero)<x-icon name="circle-arrow-down" class="bal-arrow" />@endif<span dir="ltr">{{ $code ? money(\App\Support\Num::abs($amount), $code) : money(\App\Support\Num::abs($amount)) }}</span>
</td>
