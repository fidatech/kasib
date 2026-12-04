@extends(request()->boolean('print') ? 'layouts.print' : 'layouts.app', ['title' => __('Roznamcha')])

@php
    $typeName = fn (string $type) => __(ucfirst(str_replace('_', ' ', $type)));
    $chosen = ($f['account'] ?? null) ? $accounts->firstWhere('id', (int) $f['account']) : null;
@endphp

@section('content')
<x-page-header :title="__('Roznamcha')" icon="book" :subtitle="__('Every transaction, today unless other days are chosen.')">
</x-page-header>

@if ($balances)
    <div class="card mb-3">
        <div class="card-header d-flex flex-wrap gap-2 align-items-center justify-content-between">
            <h2 class="h5 card-title mb-0">{{ $chosen ? $chosen->label() : ($group ? $group->label() : __('Cash, banks and sarafs')) }}@if (($f['currency'] ?? null) && ($c = $currencies->firstWhere('id', (int) $f['currency']))) · {{ $c->code }}@endif</h2>
            @if ($single)
                @if (! $day)
                    <span class="badge bg-secondary-subtle text-secondary">{{ __('The branch did not open on this day') }}</span>
                @elseif ($day->isOpen())
                    <span class="badge bg-success-subtle text-success">{{ __('Day open') }}</span>
                @else
                    <span class="badge bg-secondary-subtle text-secondary">{{ __('Day closed and locked') }}</span>
                @endif
            @endif
        </div>
        <div class="card-body">
            <table class="table w-100 keep-table mb-0">
                <thead><tr><th>{{ __('Currency') }}</th><th class="text-end">{{ $oneDay ? __("Yesterday's balance") : __('Balance before :date', ['date' => fmt_date($from)]) }}</th><th class="text-end">{{ $oneDay ? __("Today's balance") : __('Balance on :date', ['date' => fmt_date($to)]) }}</th><th class="text-end">{{ __('Difference') }}</th></tr></thead>
                <tbody>
                    @foreach ($balances as $row)
                        <tr>
                            <td><strong>{{ $row['currency']->code }}</strong></td>
                            @include('accounts.balance-cell', ['amount' => $row['before'], 'code' => null])
                            @include('accounts.balance-cell', ['amount' => $row['after'], 'code' => null, 'strong' => true])
                            <td class="text-end text-nowrap {{ \App\Support\Num::isNegative($row['difference']) ? 'text-danger' : (\App\Support\Num::isZero($row['difference']) ? '' : 'text-success') }}" dir="ltr">{{ \App\Support\Num::isPositive($row['difference']) ? '+' : '' }}{{ money($row['difference']) }}</td>
                        </tr>
                    @endforeach
                </tbody>
            </table>
        </div>
    </div>
@endif

<div class="card">
    <div class="card-body">
        <form method="GET" class="filter-bar row g-2 align-items-end mb-3 no-print" data-filter-keep="3">
            <div class="col-12 col-xl">
                <label class="form-label small mb-1" for="j-q">{{ __('Search') }}</label>
                <input type="search" class="form-control" id="j-q" name="q" value="{{ $term }}" placeholder="{{ __('Number, details, account, amount or user') }}">
            </div>
            <div class="col-6 col-md-auto filter-date">
                <label class="form-label small mb-1">{{ __('From') }}</label>
                <x-date name="from" :value="$from" />
            </div>
            <div class="col-6 col-md-auto filter-date">
                <label class="form-label small mb-1">{{ __('To') }}</label>
                <x-date name="to" :value="$to" />
            </div>
            <div class="col-12 col-md-8 col-lg-6 col-xl-4">
                <label class="form-label small mb-1" for="j-account">{{ __('Account') }}</label>
                <select class="form-select" id="j-account" name="account" data-search>
                    <option value="">{{ __('All') }}</option>
                    @foreach ($accounts as $account)
                        <option value="{{ $account->id }}" @selected((int) ($f['account'] ?? 0) === $account->id)>{{ $account->label() }}</option>
                    @endforeach
                </select>
            </div>
            @if (! empty($branches))
                <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                    <label class="form-label small mb-1" for="j-branch">{{ __('Branch') }}</label>
                    <select class="form-select" id="j-branch" name="branch">
                        @foreach ($branches as $id => $name)
                            <option value="{{ $id }}" @selected((int) ($branch?->id) === (int) $id)>{{ $name }}</option>
                        @endforeach
                    </select>
                </div>
            @endif
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-group">{{ __('Category') }}</label>
                <select class="form-select" id="j-group" name="group">
                    <option value="">{{ __('All') }}</option>
                    @foreach ($groups as $g)
                        <option value="{{ $g->id }}" @selected((int) ($f['group'] ?? 0) === $g->id)>{{ $g->label() }}</option>
                    @endforeach
                </select>
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-type">{{ __('Transaction type') }}</label>
                <select class="form-select" id="j-type" name="type">
                    <option value="">{{ __('All') }}</option>
                    @foreach ($types as $type)
                        <option value="{{ $type }}" @selected(($f['type'] ?? '') === $type)>{{ $typeName($type) }}</option>
                    @endforeach
                </select>
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-currency">{{ __('Currency') }}</label>
                <select class="form-select" id="j-currency" name="currency">
                    <option value="">{{ __('All') }}</option>
                    @foreach ($currencies as $currency)
                        <option value="{{ $currency->id }}" @selected((int) ($f['currency'] ?? 0) === $currency->id)>{{ $currency->code }}</option>
                    @endforeach
                </select>
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-user">{{ __('User') }}</label>
                <select class="form-select" id="j-user" name="user">
                    <option value="">{{ __('All') }}</option>
                    @foreach ($users as $id => $name)
                        <option value="{{ $id }}" @selected((int) ($f['user'] ?? 0) === $id)>{{ $name }}</option>
                    @endforeach
                </select>
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-side">{{ __('Side') }}</label>
                <select class="form-select" id="j-side" name="side">
                    <option value="">{{ __('Both') }}</option>
                    <option value="debit" @selected(($f['side'] ?? '') === 'debit')>{{ __('Debit') }}</option>
                    <option value="credit" @selected(($f['side'] ?? '') === 'credit')>{{ __('Credit') }}</option>
                </select>
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-min">{{ __('Amount from') }}</label>
                <input type="text" inputmode="decimal" dir="ltr" class="form-control" id="j-min" name="min" value="{{ $f['min'] ?? '' }}">
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2">
                <label class="form-label small mb-1" for="j-max">{{ __('Amount to') }}</label>
                <input type="text" inputmode="decimal" dir="ltr" class="form-control" id="j-max" name="max" value="{{ $f['max'] ?? '' }}">
            </div>
            <div class="col-6 col-md-4 col-lg-3 col-xl-2 filter-check">
                <div class="form-check"><input class="form-check-input" type="checkbox" id="j-cancelled" name="cancelled" value="1" @checked(! empty($f['cancelled']))><label class="form-check-label" for="j-cancelled">{{ __('Show cancelled') }}</label></div>
            </div>
            <div class="col-auto d-flex gap-2"><button class="btn btn-primary" type="submit">{{ __('Show') }}</button><a class="btn btn-light-secondary" href="{{ route('journal.index') }}">{{ __('Clear') }}</a></div>
        </form>

        <table class="table table-hover w-100 keep-table">
            <thead><tr><th>{{ __('Date') }}</th><th>{{ __('No.') }}</th><th>{{ __('Transaction type') }}</th><th>{{ __('Details') }}</th><th>{{ __('Account') }}</th><th class="text-end">{{ __('Debit') }}</th><th class="text-end">{{ __('Credit') }}</th><th>{{ __('Currency') }}</th><th>{{ __('User') }}</th></tr></thead>
            <tbody>
                @forelse ($lines as $line)
                    <tr class="{{ $line->is_void ? 'text-decoration-line-through text-muted' : '' }}">
                        <td class="text-nowrap">{{ fmt_date($line->date) }}</td>
                        <td class="text-nowrap">{{ $line->entry->number }}</td>
                        <td>{{ $typeName($line->entry->type) }}</td>
                        <td>{{ $line->entry->description }}@if ($line->entry->reversed_by_id)<div class="small text-muted">{{ __('Taken back on a later day') }}</div>@endif @if ($line->is_void && $line->entry->void_reason)<div class="small">{{ $line->entry->void_reason }}</div>@endif</td>
                        <td><a href="{{ request()->fullUrlWithQuery(['account' => $line->account_id, 'page' => null]) }}">{{ $line->account->label() }}</a></td>
                        <td class="text-end text-nowrap" dir="ltr">{{ \App\Support\Num::isZero($line->debit) ? '' : money($line->debit) }}</td>
                        <td class="text-end text-nowrap" dir="ltr">{{ \App\Support\Num::isZero($line->credit) ? '' : money($line->credit) }}</td>
                        <td>{{ $line->account->currency->code }}</td>
                        <td>{{ $line->entry->creator?->name }}</td>
                    </tr>
                @empty
                    <tr><td colspan="9" class="text-center text-muted py-4">{{ __('Nothing was recorded on these days.') }}</td></tr>
                @endforelse
            </tbody>
            @if ($lines->total())
                <tfoot><tr class="fw-semibold"><td colspan="5">{{ __('Total') }} ({{ __('Value in AFN') }})</td><td class="text-end text-nowrap" dir="ltr">{{ money($totals['debit']) }}</td><td class="text-end text-nowrap" dir="ltr">{{ money($totals['credit']) }}</td><td>AFN</td><td></td></tr></tfoot>
            @endif
        </table>
        {{ $lines->links('partials.pagination') }}
    </div>
</div>
@endsection
