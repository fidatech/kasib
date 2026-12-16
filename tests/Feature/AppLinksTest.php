<?php

namespace Tests\Feature;

use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

/** kasib.af tells Android which app may open its links (Play Console checks it for https://kasib.af/app). */
class AppLinksTest extends TestCase
{
    use RefreshDatabase;

    public function test_the_site_names_the_app_and_its_keys(): void
    {
        $this->central();
        $r = $this->get('/.well-known/assetlinks.json')->assertOk()->assertHeader('Content-Type', 'application/json');
        $this->assertSame('af.kasib.app', $r->json('0.target.package_name'));
        $this->assertSame(['delegate_permission/common.handle_all_urls'], $r->json('0.relation'));
        $this->assertContains('37:40:67:35:C7:A5:EC:9F:8C:16:F9:14:80:51:C5:C5:AC:97:15:24:36:1D:97:B7:B6:23:4F:77:D9:10:4E:EF', $r->json('0.target.sha256_cert_fingerprints'));
        $this->get('/app')->assertOk();
    }
}
