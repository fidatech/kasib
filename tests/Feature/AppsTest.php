<?php

namespace Tests\Feature;

use App\Models\Central\CentralSetting;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\File;
use Tests\TestCase;

/** The Kasib apps for Android and the desktop: their first screen, their files, and the rules of Google Play. */
class AppsTest extends TestCase
{
    use RefreshDatabase;

    private const ANDROID = 'Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/130 Mobile Safari/537.36 KasibApp/1.0 (Android)';
    private const DESKTOP = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/130 Safari/537.36 KasibApp/1.0 (Desktop)';

    public function test_the_apps_open_on_the_address_of_the_business_and_their_files_are_offered_once_they_are_built(): void
    {
        config(['tenancy.base_domain' => 'kasib.test']);
        $this->central();
        $this->get('/app')->assertOk()->assertSee('Sign in to your business')->assertSee('.kasib.test')->assertSee('manifest.webmanifest', false);

        // nothing to download before the build has put the files on the server
        File::deleteDirectory(storage_path('app/downloads'));
        $this->get('/download/kasib.apk')->assertNotFound();
        $this->get('/download/other.exe')->assertNotFound();
        $this->get('/')->assertOk()->assertDontSee('Get the app')->assertDontSee('ks-nav-app', false);

        File::ensureDirectoryExists(storage_path('app/downloads'));
        File::put(storage_path('app/downloads/kasib.apk'), str_repeat('a', 2048));
        $this->get('/')->assertOk()->assertSee('Get the app')->assertSee('Download for Android')->assertSee('/download/kasib.apk')->assertSee('Installing the Android app without Google Play')->assertSee('<svg', false)->assertSee('ks-nav-app', false);
        $this->get('/download/kasib.apk')->assertOk()->assertHeader('Content-Type', 'application/vnd.android.package-archive');
        File::deleteDirectory(storage_path('app/downloads'));
    }

    public function test_inside_the_android_app_the_subscription_is_not_paid_and_the_desktop_app_shows_everything(): void
    {
        $this->business(['licence_expires_on' => now()->addDays(5)->toDateString()]);
        $this->owner();
        CentralSetting::put('hesabpay_number', '0799123456');

        $this->get('/service/licence')->assertOk()->assertSee('Pay the subscription through HesabPay');
        $this->withHeader('User-Agent', self::DESKTOP)->get('/service/licence')->assertOk()->assertSee('Pay the subscription through HesabPay');
        $this->withHeader('User-Agent', self::ANDROID)->get('/service/licence')->assertOk()
            ->assertDontSee('Pay the subscription through HesabPay')->assertDontSee('0799123456')
            ->assertSee('The subscription of the business is renewed by its owner with Fida Technologies.');
    }

    public function test_the_sign_in_of_a_business_inside_the_app_stays_signed_in_and_can_go_to_another_business(): void
    {
        $this->business();
        $this->get('/login')->assertOk()->assertDontSee('Another business');
        $this->withHeader('User-Agent', self::ANDROID)->get('/login')->assertOk()->assertSee('Another business')->assertSee('/app?switch=1', false);
    }

    public function test_the_privacy_policy_of_the_website_and_the_apps_is_public_in_the_three_languages(): void
    {
        $this->central();
        $this->get('/privacy')->assertOk()->assertSee('Privacy policy')->assertSee('id="delete"', false)->assertSee('We do not sell');
        $this->get('/')->assertOk()->assertSee('/privacy');
        $this->get('/app')->assertOk()->assertSee('/privacy');
        $this->get('/terms')->assertOk()->assertSee('Terms of service')->assertSee('Subscription and payment');
        $this->withSession(['locale' => 'fa'])->get('/terms')->assertOk()->assertSee('شرایط استفاده');
        $this->get('/')->assertSee('/terms');
        $this->withSession(['locale' => 'fa'])->get('/privacy')->assertOk()->assertSee('پالیسی حریم خصوصی');
        $this->withSession(['locale' => 'ps'])->get('/privacy')->assertOk()->assertSee('د محرمیت تګلاره');
    }

    public function test_while_the_system_is_updated_the_browser_and_the_apps_see_a_page_that_tries_again_by_itself(): void
    {
        $this->central();
        $this->app->maintenanceMode()->activate(['retry' => 30]);
        $this->get('/app')->assertStatus(503)->assertSee('Kasib is being updated')->assertSee('http-equiv="refresh"', false)->assertSee('کاسب تازه کېږي');
        $this->app->maintenanceMode()->deactivate();
    }
}
