{{-- The plan of a business, and for those who may change it, the switch to the other one (asked first). --}}
@php
    $isPro = \App\Services\Billing::plan($tenant) === 'pro';
    $to = $isPro ? 'starter' : 'pro';
    $small = $small ?? false;
@endphp
<span class="badge {{ $isPro ? 'bg-primary-subtle text-primary' : 'bg-secondary-subtle text-secondary' }}">{{ $isPro ? 'Pro' : 'Starter' }}</span>
@if (auth('admin')->user()->allows('clients.manage'))
    <form method="POST" action="{{ route('admin.tenants.plan', ['id' => $tenant->id]) }}" class="d-inline"
          data-confirm="{{ $isPro ? __('Move :name to Starter? Sales, purchases, stock, the till and the other Pro pages are hidden; their records are kept.', ['name' => $tenant->name]) : __('Move :name to Pro? Sales, purchases, stock, the till and the other Pro pages open at once.', ['name' => $tenant->name]) }}"
          data-confirm-ok="{{ __('app.actions.yes') }}">
        @csrf
        <input type="hidden" name="plan" value="{{ $to }}">
        <button type="submit" class="btn {{ $small ? 'btn-sm' : '' }} {{ $isPro ? 'btn-light-secondary' : 'btn-light-primary' }} {{ $small ? 'ms-1' : 'w-100' }}" title="{{ $isPro ? __('Move to Starter') : __('Move to Pro') }}">
            <x-icon name="{{ $isPro ? 'arrow-down' : 'arrow-up' }}" class="me-1" />{{ $isPro ? __('Move to Starter') : __('Move to Pro') }}
        </button>
    </form>
@endif
