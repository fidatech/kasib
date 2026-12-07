{{-- A receipt of the till: 80 mm and 58 mm receipt printers, or A4; it opens the print window by itself. --}}
<!DOCTYPE html>
<html lang="{{ str_replace('_', '-', app()->getLocale()) }}" dir="{{ text_dir() }}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex, nofollow">
<title>{{ $invoice->number }} · {{ $business }}</title>
<style>
    @page { size: {{ $size === 'a4' ? 'A4' : $size.'mm auto' }}; margin: {{ $size === 'a4' ? '14mm' : '2mm' }}; }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: Tahoma, 'Segoe UI', Arial, sans-serif; color: #000; background: {{ $print ? '#fff' : '#f4f1e8' }}; }
    .paper { width: {{ $size === 'a4' ? '100%' : ($size === '58' ? '48mm' : '72mm') }}; max-width: {{ $size === 'a4' ? '190mm' : 'none' }}; margin: 0 auto; padding: {{ $size === 'a4' ? '0' : '1mm' }}; font-size: {{ $size === '58' ? '11px' : ($size === '80' ? '12.5px' : '14px') }}; background: #fff; }
    @if (! $print) .paper { margin: 24px auto; padding: 24px; border-radius: 16px; box-shadow: 0 10px 30px rgba(0,0,0,.08); max-width: 560px; } @endif
    .center { text-align: center; }
    h1 { font-size: 1.35em; margin: 0 0 2px; }
    .muted { color: #444; }
    hr { border: 0; border-top: 1px dashed #000; margin: 6px 0; }
    table { width: 100%; border-collapse: collapse; }
    td, th { padding: 2px 0; vertical-align: top; }
    th { text-align: start; border-bottom: 1px solid #000; }
    .num { text-align: end; direction: ltr; unicode-bidi: isolate; white-space: nowrap; }
    .total td { font-weight: bold; font-size: 1.2em; padding-top: 4px; }
    .small { font-size: .85em; }
    @media print { .no-print { display: none !important; } body { background: #fff; } .paper { box-shadow: none; margin: 0 auto; } }
    .bar { text-align: center; margin: 14px; }
    .bar a, .bar button { font: inherit; padding: 8px 16px; border-radius: 10px; border: 1px solid #0f4c3a; background: #0f4c3a; color: #fff; text-decoration: none; cursor: pointer; margin: 2px; }
</style>
</head>
<body>
<div class="paper">
    <div class="center">
        <h1>{{ $business }}</h1>
        @if ($address)<div class="muted small">{{ $address }}</div>@endif
        @if ($phone)<div class="muted small" dir="ltr">{{ $phone }}</div>@endif
    </div>
    <hr>
    <table class="small">
        <tr><td>{{ __('Receipt') }}</td><td class="num">{{ $invoice->number }}</td></tr>
        <tr><td>{{ __('Date') }}</td><td class="num">{{ fmt_date($invoice->date) }} {{ $invoice->created_at?->timezone(config('app.timezone'))->format('H:i') }}</td></tr>
        @if (! $invoice->party?->is_system)<tr><td>{{ __('Customer') }}</td><td style="text-align:end">{{ $invoice->party?->name }}</td></tr>@endif
        @if ($invoice->creator)<tr><td>{{ __('Cashier') }}</td><td style="text-align:end">{{ $invoice->creator->name }}</td></tr>@endif
    </table>
    <hr>
    <table>
        <tr><th>{{ __('Item') }}</th><th class="num">{{ __('Qty') }}</th>@if ($size === 'a4')<th class="num">{{ __('Price') }}</th>@endif<th class="num">{{ __('Amount') }}</th></tr>
        @foreach ($invoice->lines as $line)
            <tr>
                <td>{{ $line->item?->name ?? $line->description }}@if ($size !== 'a4')<div class="small muted num" style="text-align:start">{{ qty($line->qty) }} × {{ money($line->price) }}</div>@endif</td>
                <td class="num">{{ qty($line->qty) }}</td>
                @if ($size === 'a4')<td class="num">{{ money($line->price) }}</td>@endif
                <td class="num">{{ money($line->amount) }}</td>
            </tr>
        @endforeach
    </table>
    <hr>
    <table>
        @if (\App\Support\Num::isPositive($invoice->discount))
            <tr><td>{{ __('Subtotal') }}</td><td class="num">{{ money($invoice->subtotal) }}</td></tr>
            <tr><td>{{ __('Discount') }}</td><td class="num">-{{ money($invoice->discount) }}</td></tr>
        @endif
        <tr class="total"><td>{{ __('Total') }}</td><td class="num">{{ money($invoice->total, $invoice->currency->code) }}</td></tr>
        @foreach ($payments as $p)
            <tr class="small"><td>{{ $p['box'] }}</td><td class="num">{{ money($p['amount'], $p['code']) }}</td></tr>
        @endforeach
        @php($left = \App\Support\Num::money(\App\Support\Num::sub($invoice->total, $invoice->paid)))
        @if (\App\Support\Num::isPositive($left))
            <tr><td>{{ __('On account') }}</td><td class="num">{{ money($left, $invoice->currency->code) }}</td></tr>
        @endif
    </table>
    @if ($invoice->isCancelled())<hr><div class="center"><b>{{ __('Cancelled') }}</b></div>@endif
    <hr>
    <div class="center small">{{ __('Thank you!') }}</div>
    <div class="center small muted" style="margin-top:4px">Kasib · kasib.af</div>
</div>
@if ($print)
    <div class="bar no-print"><button type="button" onclick="window.print()">{{ __('Print') }}</button></div>
    <script>window.addEventListener('load', function () { setTimeout(function () { window.print(); }, 250); });</script>
@endif
</body>
</html>
