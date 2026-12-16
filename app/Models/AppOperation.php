<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Model;

/** One thing a device recorded or changed, kept by its id so that sending it again does nothing twice. */
class AppOperation extends Model
{
    protected $guarded = [];

    public function answer(): array
    {
        return ['id' => $this->uuid, 'status' => $this->status, 'subject' => $this->subject_type, 'server_id' => $this->subject_id, 'number' => $this->number, 'message' => $this->message];
    }
}
