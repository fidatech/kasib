<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;

/** A record a device changed while someone else changed it too: both versions wait here until a person chooses. */
class AppConflict extends Model
{
    protected $guarded = [];

    protected $casts = ['fields' => 'array', 'resolved_at' => 'datetime'];

    public function user(): BelongsTo
    {
        return $this->belongsTo(User::class);
    }

    public function device(): BelongsTo
    {
        return $this->belongsTo(AppDevice::class, 'app_device_id');
    }

    public function subject(): ?Model
    {
        return match ($this->subject_type) {
            'party' => Party::find($this->subject_id),
            'item' => Item::find($this->subject_id),
            default => null,
        };
    }

    public function answer(): array
    {
        $subject = $this->subject();

        return ['id' => $this->id, 'operation' => $this->operation_uuid, 'subject' => $this->subject_type, 'server_id' => $this->subject_id, 'name' => $subject?->name,
            'fields' => $this->fields, 'user' => $this->user?->name, 'device' => $this->device?->name, 'at' => $this->created_at?->toIso8601String(),
            'resolved' => $this->resolution];
    }
}
