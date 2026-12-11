<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

/**
 * The phone and computer apps work without internet and sync later. Each device signs in once and
 * keeps a key; each thing it records travels as an operation with its own id, so an operation
 * sent twice is recorded once; and when a device changed a record that someone else changed too,
 * both versions are kept until a person chooses.
 */
return new class extends Migration
{
    public function up(): void
    {
        Schema::create('app_devices', function (Blueprint $table) {
            $table->id();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('name', 120);
            $table->string('platform', 20);
            $table->string('token', 64)->unique();
            $table->timestamp('last_seen_at')->nullable();
            $table->timestamp('revoked_at')->nullable();
            $table->timestamps();
        });
        Schema::create('app_operations', function (Blueprint $table) {
            $table->id();
            $table->uuid('uuid')->unique();
            $table->foreignId('app_device_id')->constrained()->cascadeOnDelete();
            $table->foreignId('user_id')->nullable();
            $table->string('type', 30);
            $table->string('status', 12);            // done, error, conflict
            $table->string('subject_type', 30)->nullable();
            $table->unsignedBigInteger('subject_id')->nullable();
            $table->string('number', 40)->nullable();
            $table->text('message')->nullable();
            $table->timestamps();
        });
        Schema::create('app_conflicts', function (Blueprint $table) {
            $table->id();
            $table->foreignId('app_device_id')->nullable();
            $table->foreignId('user_id')->nullable();
            $table->uuid('operation_uuid');
            $table->string('subject_type', 30);
            $table->unsignedBigInteger('subject_id');
            $table->json('fields');                   // field => [server, device]
            $table->string('resolution', 12)->nullable();  // device, server
            $table->foreignId('resolved_by')->nullable();
            $table->timestamp('resolved_at')->nullable();
            $table->timestamps();
            $table->index(['resolved_at', 'id']);
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('app_conflicts');
        Schema::dropIfExists('app_operations');
        Schema::dropIfExists('app_devices');
    }
};
