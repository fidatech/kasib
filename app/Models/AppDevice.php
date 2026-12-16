<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Support\Str;

/** A phone or a computer with the Kasib app, signed in as one user. Only the fingerprint of its key is kept. */
class AppDevice extends Model
{
    protected $guarded = [];

    protected $casts = ['last_seen_at' => 'datetime', 'revoked_at' => 'datetime'];

    protected $hidden = ['token'];

    /** @return array{0: self, 1: string} */
    public static function issue(User $user, string $name, string $platform): array
    {
        $plain = 'kad_'.Str::random(52);
        $device = static::create(['user_id' => $user->id, 'name' => mb_substr($name, 0, 120), 'platform' => mb_substr($platform, 0, 20), 'token' => hash('sha256', $plain), 'last_seen_at' => now()]);

        return [$device, $plain];
    }

    public static function match(?string $plain): ?self
    {
        return filled($plain) && str_starts_with((string) $plain, 'kad_') ? static::whereNull('revoked_at')->where('token', hash('sha256', (string) $plain))->first() : null;
    }

    public function user(): BelongsTo
    {
        return $this->belongsTo(User::class);
    }
}
