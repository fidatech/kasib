<?php

namespace Tests\Feature;

use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

/** The programs ask which version is the newest, to update themselves. */
class AppVersionTest extends TestCase
{
    use RefreshDatabase;

    protected function tearDown(): void
    {
        @unlink(storage_path('app/downloads/versions.json'));
        @unlink(storage_path('app/downloads/kasib-setup.exe'));
        parent::tearDown();
    }

    public function test_the_newest_windows_version_and_its_file(): void
    {
        $this->business();
        $this->getJson('/api/app/version')->assertOk()->assertExactJson([]);

        @mkdir(storage_path('app/downloads'), 0775, true);
        file_put_contents(storage_path('app/downloads/kasib-setup.exe'), 'MZ');
        file_put_contents(storage_path('app/downloads/versions.json'), json_encode(['windows' => ['version' => '2.1.120', 'sha256' => str_repeat('a', 64), 'size' => 2], 'android' => ['version' => '2.0.30']]));
        $r = $this->getJson('/api/app/version')->assertOk();
        $this->assertSame('2.1.120', $r->json('windows.version'));
        $this->assertStringEndsWith('/download/kasib-setup.exe', $r->json('windows.url'));
        $this->assertSame(str_repeat('a', 64), $r->json('windows.sha256'));
        $this->assertNull($r->json('android'));   // its file is not on the server
    }
}
