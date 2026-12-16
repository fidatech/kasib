@extends('layouts.app', ['title' => __('My Profile')])

@section('content')
<x-page-header :title="__('My Profile')" icon="user" />

<div class="row g-3">
    <div class="col-12 col-xl-7 d-flex flex-column gap-3">
        <form method="POST" action="{{ route('profile.update') }}" class="card">
            @csrf
            @method('PUT')
            <div class="card-header d-flex align-items-center gap-2">
                <span class="avatar avatar-md avatar-soft-primary">{{ $user->initials() }}</span>
                <div><h2 class="h5 card-title mb-0">{{ $user->name }}</h2><small class="text-muted" dir="ltr">{{ $user->email }}</small></div>
            </div>
            <div class="card-body">
                <div class="row g-3">
                    <div class="col-12 col-md-6">
                        <label class="form-label" for="p-name">{{ __('Full name') }} <span class="text-danger">*</span></label>
                        <input type="text" class="form-control @error('name') is-invalid @enderror" id="p-name" name="name" value="{{ old('name', $user->name) }}" required maxlength="255">
                        @error('name')<div class="invalid-feedback d-block">{{ $message }}</div>@enderror
                    </div>
                    <div class="col-12 col-md-6">
                        <label class="form-label" for="p-email">{{ __('Email address') }} <span class="text-danger">*</span></label>
                        <input type="email" class="form-control @error('email') is-invalid @enderror" id="p-email" name="email" value="{{ old('email', $user->email) }}" required dir="ltr">
                        @error('email')<div class="invalid-feedback d-block">{{ $message }}</div>@enderror
                    </div>
                    <div class="col-12 col-md-6"><label class="form-label">{{ __('Branch') }}</label><input type="text" class="form-control" value="{{ $user->branch?->name }}" disabled></div>
                    <div class="col-12 col-md-6"><label class="form-label">{{ __('Role') }}</label><input type="text" class="form-control" value="{{ $user->roles->pluck('name')->implode(', ') }}" disabled></div>
                </div>
            </div>
            <div class="card-footer d-flex gap-2 justify-content-end">
                <a class="btn btn-light-secondary" href="{{ route('password.edit') }}" data-modal><x-icon name="key" class="me-1" /> {{ __('Change Password') }}</a>
                <button type="submit" class="btn btn-primary"><x-icon name="check" class="me-1" /> {{ __('Save') }}</button>
            </div>
        </form>

        @include('two-step.panel')
    </div>

    <div class="col-12 col-xl-5">
        <div class="card" id="sign-ins">
            <div class="card-header d-flex flex-nowrap align-items-center gap-2">
                <span class="icon-soft primary flex-shrink-0"><x-icon name="clock-rotate-left" /></span>
                <div class="flex-grow-1"><h2 class="h5 card-title mb-0">{{ __('Sign-in History') }}</h2><small class="text-muted">{{ __('Your last sign-ins. If one is not yours, change your password.') }}</small></div>
            </div>
            @if ($signIns->isEmpty())
                <div class="card-body text-muted">{{ __('No sign-ins yet.') }}</div>
            @else
                <ul class="list-group list-group-flush">
                    @foreach ($signIns as $signIn)
                        <li class="list-group-item d-flex align-items-center gap-3">
                            <span class="icon-soft {{ $loop->first ? 'success' : 'secondary' }}"><x-icon name="right-to-bracket" /></span>
                            <div class="flex-grow-1 min-w-0">
                                <div class="fw-semibold">{{ fmt_date($signIn->created_at) }} <span class="text-muted" dir="ltr">{{ $signIn->created_at->format('H:i') }}</span>@if ($loop->first) <span class="badge bg-success-subtle text-success ms-1">{{ __('Latest') }}</span>@endif</div>
                                <small class="text-muted text-truncate d-block">{{ $signIn->description }}</small>
                            </div>
                            @if ($signIn->ip)<small class="text-muted" dir="ltr">{{ $signIn->ip }}</small>@endif
                        </li>
                    @endforeach
                </ul>
            @endif
            <div class="card-footer d-flex gap-2 justify-content-end">
                <a class="btn btn-sm btn-outline-soft" href="{{ route('sessions.index') }}"><x-icon name="laptop" class="me-1" /> {{ __('Active Sessions') }}</a>
                <a class="btn btn-sm btn-outline-soft" href="{{ route('sync-conflicts.index') }}"><x-icon name="mobile-screen" class="me-1" /> {{ __('Apps and devices') }}</a>
                @can('audit.view')
                    <a class="btn btn-sm btn-outline-soft" href="{{ route('audit.index', ['action' => 'signed in']) }}"><x-icon name="clock-rotate-left" class="me-1" /> {{ __('Everyone\'s sign-ins') }}</a>
                @endcan
            </div>
        </div>
    </div>
</div>
@endsection
