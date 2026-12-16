@extends('layouts.app', ['title' => __('Apps and devices')])

@section('content')
<x-page-header :title="__('Apps and devices')" icon="mobile-screen" :subtitle="__('The phones and computers that work with the Kasib app, with or without internet.')" />

@if ($conflicts->isNotEmpty())
<div class="card mb-3">
    <div class="card-body">
        <h2 class="h5 mb-1">{{ __('Two changes met') }}</h2>
        <p class="text-muted mb-3">{{ __('A device changed a record while it was offline, and someone else changed it too. Both versions are kept: choose the right one.') }}</p>
        @foreach ($conflicts as $conflict)
            <div class="border rounded-3 p-3 mb-2">
                <div class="fw-bold mb-2">{{ $conflict->subject()?->name ?? '#'.$conflict->subject_id }} <span class="text-muted fw-normal">· {{ $conflict->user?->name }} · {{ $conflict->device?->name }} · {{ fmt_date($conflict->created_at) }}</span></div>
                <table class="table table-sm mb-2">
                    <thead><tr><th>{{ __('Field') }}</th><th>{{ __('In the books now') }}</th><th>{{ __('From the device') }}</th></tr></thead>
                    <tbody>
                        @foreach ($conflict->fields as $field => $pair)
                            <tr><td>{{ __(ucfirst(str_replace('_', ' ', $field))) }}</td><td>{{ is_bool($pair['server']) ? ($pair['server'] ? __('Yes') : __('No')) : $pair['server'] }}</td><td>{{ is_bool($pair['device']) ? ($pair['device'] ? __('Yes') : __('No')) : $pair['device'] }}</td></tr>
                        @endforeach
                    </tbody>
                </table>
                @if ($owner)
                    <form method="POST" action="{{ route('sync-conflicts.resolve', ['id' => $conflict->id]) }}" class="d-flex gap-2 flex-wrap">
                        @csrf
                        <button type="submit" name="choice" value="server" class="btn btn-sm btn-outline-soft">{{ __('Keep what is in the books') }}</button>
                        <button type="submit" name="choice" value="device" class="btn btn-sm btn-primary">{{ __('Use the version of the device') }}</button>
                    </form>
                @else
                    <p class="text-muted small mb-0">{{ __('The owner of the business chooses.') }}</p>
                @endif
            </div>
        @endforeach
    </div>
</div>
@endif

<div class="card">
    <div class="card-body">
        @if ($devices->isEmpty())
            <p class="text-muted mb-0">{{ __('No device is signed in to the app yet.') }}</p>
        @else
        <table class="table table-hover w-100" data-rows>
            <thead><tr>@if ($owner)<th>{{ __('User') }}</th>@endif<th>{{ __('Device') }}</th><th>{{ __('Signed in') }}</th><th>{{ __('Last sync') }}</th><th class="text-end">{{ __('Actions') }}</th></tr></thead>
            <tbody>
                @foreach ($devices as $device)
                    <tr>
                        @if ($owner)<td>{{ $device->user?->name }}</td>@endif
                        <td>{{ $device->name }} <span class="text-muted">· {{ ucfirst($device->platform) }}</span></td>
                        <td class="text-nowrap">{{ fmt_date($device->created_at) }}</td>
                        <td class="text-nowrap">{{ fmt_date($device->last_seen_at) }} {{ $device->last_seen_at?->timezone(config('app.timezone'))->format('H:i') }}</td>
                        <td class="text-end">
                            <form method="POST" action="{{ route('app-devices.destroy', ['id' => $device->id]) }}" class="d-inline" data-confirm="{{ __('Sign the app out on this device? What it has not synced yet stays on it until someone signs in again.') }}" data-confirm-ok="{{ __('Sign out') }}">
                                @csrf
                                @method('DELETE')
                                <button type="submit" class="btn btn-sm btn-light-secondary">{{ __('Sign out') }}</button>
                            </form>
                        </td>
                    </tr>
                @endforeach
            </tbody>
        </table>
        @endif
    </div>
</div>
@endsection
