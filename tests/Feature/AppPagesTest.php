<?php

namespace Tests\Feature;

use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

/** The Windows program shows every page of the website from the same pages, read as plain parts. */
class AppPagesTest extends TestCase
{
    use RefreshDatabase;

    private array $key;

    private function device(): void
    {
        $this->business(['plan' => 'pro']);
        $token = $this->postJson('/api/app/login', ['email' => 'owner@acme.test', 'password' => 'password123', 'device' => 'Office PC', 'platform' => 'windows'])->assertOk()->json('token');
        $this->key = ['Authorization' => 'Bearer '.$token];
    }

    private function page(string $path, string $method = 'GET', array $fields = [], ?string $from = null)
    {
        return $this->withHeaders($this->key)->postJson('/api/app/page', ['path' => $path, 'method' => $method, 'fields' => $fields, 'from' => $from]);
    }

    private function blocks($r, string $type): array
    {
        return array_values(array_filter($r->json('blocks') ?? [], fn ($b) => $b['t'] === $type));
    }

    public function test_every_page_of_the_menu_opens_in_the_program(): void
    {
        $this->device();
        $menu = $this->withHeaders($this->key)->getJson('/api/app/menu')->assertOk();
        $urls = [];
        foreach ($menu->json('menu') as $item) {
            foreach ($item['children'] ?? (isset($item['url']) ? [$item] : []) as $entry) {
                if (! $entry['external']) {
                    $urls[$entry['url']] = $entry['label'];
                }
            }
        }
        $this->assertGreaterThan(40, count($urls));
        $this->assertContains('Till (POS)', $urls);
        $failed = [];
        foreach ($urls as $url => $label) {
            $r = $this->page($url);
            $kind = $r->json('kind');
            if ($r->status() !== 200 || ! in_array($kind, ['page', 'file', 'json'], true) || ($kind === 'page' && ($r->json('status') >= 400 || ! $r->json('blocks')))) {
                $failed[] = $label.' '.$url.' → '.$r->status().'/'.$r->json('status').' '.substr((string) $r->getContent(), 0, 200);
            }
        }
        $this->assertSame([], $failed);

        // in the language of the program
        $fa = $this->withHeaders($this->key + ['X-Kasib-Lang' => 'fa'])->postJson('/api/app/page', ['path' => '/units']);
        $this->assertSame(__('Units', [], 'fa'), $fa->json('title'));
        $this->assertNotSame('Units', $fa->json('title'));
        $this->withHeaders($this->key + ['X-Kasib-Lang' => 'ps'])->getJson('/api/app/menu')->assertJsonPath('locale', 'ps');

        // the doors of the apps and signing out are not opened through here
        $this->page('/logout', 'POST')->assertForbidden();
        $this->page('/api/app/pull')->assertForbidden();
        $this->flushHeaders()->postJson('/api/app/page', ['path' => '/units'])->assertUnauthorized();
    }

    public function test_a_record_is_added_changed_and_deleted_from_the_program(): void
    {
        $this->device();
        $list = $this->page('/units')->assertOk()->assertJsonPath('kind', 'page');
        $header = $this->blocks($list, 'header')[0];
        $add = collect($header['actions'])->firstWhere('kind', 'add');
        $this->assertNotNull($add, json_encode($header));

        $form = $this->blocks($this->page($add['url']), 'form')[0];
        $names = array_column($form['fields'], 'name');
        $this->assertContains('name', $names);

        // a mistake comes back on the form, beside its box
        $bad = $this->page($form['action'], $form['method'], ['name' => ''], $add['url']);
        $this->assertSame('form', $this->blocks($bad, 'form')[0]['t']);
        $this->assertNotEmpty(collect($this->blocks($bad, 'form')[0]['fields'])->firstWhere('name', 'name')['error'] ?? null, $bad->getContent());

        $values = [];
        foreach ($form['fields'] as $f) {
            $values[$f['name']] = $f['type'] === 'checkbox' ? ($f['checked'] ? $f['value'] : null) : $f['value'];
        }
        $values['name'] = 'Sack';
        $saved = $this->page($form['action'], $form['method'], array_filter($values, fn ($v) => $v !== null));
        $this->assertSame('success', $saved->json('messages.0.tone'), $saved->getContent());
        $row = collect($this->blocks($saved, 'table')[0]['rows'])->first(fn ($r) => collect($r['cells'])->pluck('text')->contains('Sack'));
        $this->assertNotNull($row);
        $kinds = array_column($row['actions'], 'kind');
        $this->assertContains('edit', $kinds);
        $this->assertContains('delete', $kinds);

        $edit = $this->blocks($this->page(collect($row['actions'])->firstWhere('kind', 'edit')['url']), 'form')[0];
        $this->assertSame('PUT', $edit['method']);
        $values = [];
        foreach ($edit['fields'] as $f) {
            $values[$f['name']] = $f['type'] === 'checkbox' ? ($f['checked'] ? $f['value'] : null) : $f['value'];
        }
        $this->assertSame('Sack', $values['name']);
        $values['name'] = 'Big sack';
        $this->page($edit['action'], 'PUT', array_filter($values, fn ($v) => $v !== null))->assertJsonPath('messages.0.tone', 'success');

        $delete = collect($row['actions'])->firstWhere('kind', 'delete');
        $this->assertTrue($delete['post']);
        $gone = $this->page($delete['url'], $delete['fields']['_method'] ?? 'POST');
        $this->assertSame('success', $gone->json('messages.0.tone'));
        $this->assertFalse(str_contains((string) $gone->getContent(), 'Big sack'));
    }
}
