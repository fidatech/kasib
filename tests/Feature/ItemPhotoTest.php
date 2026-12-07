<?php

namespace Tests\Feature;

use App\Models\Central\CentralSetting;
use App\Models\Item;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Facades\Storage;
use Tests\TestCase;

/** Items with a picture and a category; the AI reads a product's details from its photo. */
class ItemPhotoTest extends TestCase
{
    use RefreshDatabase;

    private function photo(string $name = 'tea.jpg'): UploadedFile
    {
        $image = imagecreatetruecolor(1600, 1200);
        imagefill($image, 0, 0, imagecolorallocate($image, 30, 120, 60));
        $path = tempnam(sys_get_temp_dir(), 'kasib').'.jpg';
        imagejpeg($image, $path, 90);

        return new UploadedFile($path, $name, 'image/jpeg', null, true);
    }

    public function test_an_item_keeps_a_picture_and_a_small_copy_and_a_category(): void
    {
        $this->business(['plan' => 'pro']);
        $this->owner();
        $this->post('/items', ['name' => 'Green tea', 'unit' => 'pcs', 'sale_price' => '120', 'cost_price' => '90', 'category' => 'Drinks', 'track_stock' => '1', 'is_active' => '1', 'photo' => $this->photo()])
            ->assertSessionHasNoErrors();
        $item = Item::where('name', 'Green tea')->sole();
        $this->assertSame('Drinks', $item->category);
        $this->assertNotNull($item->image);
        [$w, $h] = getimagesizefromstring(Storage::disk('local')->get($item->image));
        $this->assertSame([800, 600], [$w, $h]);
        $thumb = $this->get('/items/'.$item->id.'/image?size=thumb')->assertOk()->assertHeader('Content-Type', 'image/jpeg');
        $this->assertSame(240, getimagesizefromstring($thumb->getContent())[0]);
        $this->get('/items/'.$item->id.'/edit')->assertOk()->assertSee('/items/'.$item->id.'/image', false)->assertSee('Drinks');

        // removed with its small copy
        $old = $item->image;
        $this->put('/items/'.$item->id, ['name' => 'Green tea', 'unit' => 'pcs', 'sale_price' => '120', 'cost_price' => '90', 'track_stock' => '1', 'is_active' => '1', 'photo_remove' => '1'])->assertSessionHasNoErrors();
        $this->assertNull($item->fresh()->image);
        Storage::disk('local')->assertMissing($old);
        $this->get('/items/'.$item->id.'/image')->assertNotFound();
    }

    public function test_the_ai_reads_the_details_of_a_product_from_its_photo_without_saving_anything(): void
    {
        $this->business(['plan' => 'pro']);
        $this->owner();
        // not switched on: the form offers no reading
        $this->get('/items/create')->assertOk()->assertDontSee('data-photo-read', false);
        $this->postJson('/items/read-photo', ['photo' => $this->photo()])->assertStatus(422)->assertJsonPath('ok', false);

        CentralSetting::put('assistant_key', Crypt::encryptString('sk-ant-test'));
        Http::fake(['api.anthropic.com/*' => Http::sequence()
            ->push(['content' => [['type' => 'text', 'text' => 'Here: {"name": "washing powder", "brand": "Ariel", "size": "3 kg", "unit": "pcs", "barcode": "8 001090 621 231", "category": "Cleaning", "description": "Original scent"}']], 'usage' => ['input_tokens' => 1, 'output_tokens' => 1]])
            ->push(['content' => [['type' => 'text', 'text' => '{"name": null, "unit": "crate", "barcode": "12", "category": null}']]])]);
        $this->get('/items/create')->assertOk()->assertSee('data-photo-read', false);
        $this->postJson('/items/read-photo', ['photo' => $this->photo()])->assertOk()
            ->assertJsonPath('fields.name', 'Ariel washing powder 3 kg')->assertJsonPath('fields.code', '8001090621231')
            ->assertJsonPath('fields.unit', 'pcs')->assertJsonPath('fields.category', 'Cleaning')->assertJsonPath('fields.notes', 'Original scent');
        Http::assertSent(fn ($request) => $request['messages'][0]['content'][0]['type'] === 'image' && strlen($request['messages'][0]['content'][0]['source']['data']) > 100);
        $this->assertSame(0, Item::count());

        // what cannot be read stays empty; a made-up barcode or unit is dropped
        $this->postJson('/items/read-photo', ['photo' => $this->photo()])->assertOk()->assertJsonPath('fields.name', null)->assertJsonPath('fields.unit', null)->assertJsonPath('fields.code', null);
    }
}
