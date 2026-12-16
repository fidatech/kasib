<?php

namespace App\Services;

use App\Exceptions\UserError;
use App\Models\Central\CentralSetting;
use App\Models\Item;
use App\Models\Unit;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Facades\RateLimiter;

/**
 * Reading a product from its photo: the name on the package (with the brand and the size), the
 * unit it is sold in, the barcode when it can be read, and a category. The same AI service as
 * the assistant reads it, with the key of the company; what it reads only fills the form, and the
 * user checks it before saving. Prices and stock are never guessed.
 */
class ItemVision
{
    public static function ready(): bool
    {
        return Assistant::ready();
    }

    /**
     * @return array{name: ?string, code: ?string, unit: ?string, category: ?string, notes: ?string}
     */
    public static function read(string $path, string $language = 'fa'): array
    {
        $key = Assistant::key();
        if (! $key) {
            throw new UserError(__('Reading photos is not switched on for this system yet.'));
        }
        $limiter = 'item-vision:'.tenant()->id;
        if (RateLimiter::tooManyAttempts($limiter, 30)) {
            throw new UserError(__('Too many photos in a moment. Try again in a minute.'));
        }
        RateLimiter::hit($limiter, 60);

        $units = Unit::orderBy('id')->pluck('name')->all();
        $categories = Item::whereNotNull('category')->distinct()->orderBy('category')->limit(80)->pluck('category')->all();
        $prompt = 'This is a photo of a product a shop in Afghanistan sells. Read what is printed on it and answer with one JSON object only, no other text:'
            ."\n".'{"name": "...", "brand": "...", "size": "...", "unit": "...", "barcode": "...", "category": "...", "description": "..."}'
            ."\n".'- name: the product as a shop would list it, with brand and size, e.g. "Ariel washing powder 3 kg". Write it in '.match ($language) { 'en' => 'English', 'ps' => 'Pashto', default => 'Dari' }
            .' when the package shows that language, otherwise as printed on the package (usually English).'
            ."\n".'- unit: one of '.json_encode($units).' (pcs for single packs).'
            ."\n".'- barcode: only the digits printed under the barcode lines, if they are fully readable; otherwise null.'
            ."\n".'- category: a short category; prefer one of '.json_encode($categories).' when it fits.'
            ."\n".'- description: one short line (flavour, colour, variant), or null.'
            ."\n".'Use null for anything you cannot read. Never invent a price.';

        try {
            $response = Http::withHeaders(['x-api-key' => $key, 'anthropic-version' => '2023-06-01'])->timeout(45)->post('https://api.anthropic.com/v1/messages', [
                'model' => CentralSetting::read('assistant_model') ?: Assistant::MODEL,
                'max_tokens' => 400,
                'messages' => [['role' => 'user', 'content' => [
                    ['type' => 'image', 'source' => ['type' => 'base64', 'media_type' => 'image/jpeg', 'data' => base64_encode(ItemPhotos::small($path, 1024))]],
                    ['type' => 'text', 'text' => $prompt],
                ]]],
            ]);
        } catch (\Throwable $e) {
            report($e);
            throw new UserError(__('The photo could not be read now. Try again in a moment.'));
        }
        $text = collect($response->json('content') ?? [])->where('type', 'text')->pluck('text')->implode("\n");
        if (! $response->successful() || ! preg_match('/\{.*\}/s', $text, $m) || ! is_array($data = json_decode($m[0], true))) {
            logger()->warning('Item photo: '.$response->status().' '.mb_substr($response->body(), 0, 300));
            throw new UserError(__('The photo could not be read now. Try again in a moment.'));
        }

        return self::clean($data, $units);
    }

    /** What came back, made safe for the form. */
    public static function clean(array $data, array $units): array
    {
        $str = fn ($v, int $max) => is_string($v) && trim($v) !== '' && strtolower(trim($v)) !== 'null' ? mb_substr(trim($v), 0, $max) : null;
        $name = $str($data['name'] ?? null, 150);
        foreach (['brand', 'size'] as $part) {
            // a name without its brand or size gets them added
            if (($p = $str($data[$part] ?? null, 60)) && $name && ! str_contains(mb_strtolower($name), mb_strtolower($p))) {
                $name = $part === 'brand' ? $p.' '.$name : $name.' '.$p;
            }
        }
        $barcode = preg_replace('/\D/', '', (string) ($data['barcode'] ?? ''));
        $unit = $str($data['unit'] ?? null, 30);

        return [
            'name' => $name ? mb_substr($name, 0, 150) : null,
            'code' => strlen($barcode) >= 6 && strlen($barcode) <= 14 ? $barcode : null,
            'unit' => $unit && in_array($unit, $units, true) ? $unit : null,
            'category' => $str($data['category'] ?? null, 60),
            'notes' => $str($data['description'] ?? null, 500),
        ];
    }
}
