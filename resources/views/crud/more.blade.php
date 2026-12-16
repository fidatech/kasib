{{-- Fields marked 'more' (rarely needed) folded behind one toggle, so a form shows only what most people fill in.
     It opens by itself when one of them is wrong, or already holds something on an edit. --}}
@php
    $moreRecord = $record ?? null;
    $moreFields = array_values(array_filter($fields, fn ($f) => ! empty($f['more'])));
    $moreOpen = collect($moreFields)->contains(function ($f) use ($errors, $moreRecord) {
        if ($errors->has($f['name'])) {
            return true;
        }
        if (($f['type'] ?? 'text') === 'checkbox') {
            return $moreRecord && ! $moreRecord->{$f['name']};
        }
        $v = old($f['name'], $moreRecord?->{$f['name']});

        return $v !== null && trim((string) $v) !== '';
    });
@endphp
@if ($moreFields)
    <div class="col-12">
        <details class="form-more" @if ($moreOpen) open @endif>
            <summary><span class="icon-soft primary"><x-icon name="sliders" /></span><span class="form-more-title">{{ __('More details') }}<small>{{ collect($moreFields)->map(fn ($f) => __($f['label']))->join('، ') }}</small></span><x-icon name="chevron-down" class="form-more-caret" /></summary>
            <div class="form-more-body"><div class="row g-3">
                @foreach ($moreFields as $field)
                    @include('crud.field', ['field' => $field, 'compact' => $compact ?? false])
                @endforeach
            </div></div>
        </details>
    </div>
@endif
