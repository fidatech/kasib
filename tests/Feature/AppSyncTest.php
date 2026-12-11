<?php

namespace Tests\Feature;

use App\Models\Account;
use App\Models\AppConflict;
use App\Models\AppOperation;
use App\Models\Currency;
use App\Models\Invoice;
use App\Models\Item;
use App\Models\Party;
use App\Models\Voucher;
use App\Services\Accounts;
use App\Services\Ledger;
use App\Services\Vouchers;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Str;
use Tests\TestCase;

/** The phone and computer apps: sign in once, keep a copy of the books, record offline, sync. */
class AppSyncTest extends TestCase
{
    use RefreshDatabase;

    private function signIn(): array
    {
        $this->postJson('/api/app/login', ['email' => 'owner@acme.test', 'password' => 'wrong'])->assertStatus(422);
        $token = $this->postJson('/api/app/login', ['email' => 'owner@acme.test', 'password' => 'password123', 'device' => 'Samsung A54', 'platform' => 'android'])
            ->assertOk()->assertJsonPath('user.email', 'owner@acme.test')->json('token');
        $this->assertStringStartsWith('kad_', $token);

        return ['Authorization' => 'Bearer '.$token];
    }

    public function test_a_device_pulls_the_books_records_offline_and_sends_it_once(): void
    {
        $this->business(['plan' => 'pro']);
        $base = Currency::base();
        $cash = Accounts::cash(\App\Models\Branch::main(), $base);
        $old = Party::create(['account_group_id' => \App\Models\AccountGroup::byKey('customers')->id, 'name' => 'Old customer']);
        $this->owner();
        Vouchers::moneyIn($old, $cash, today_iso(), '1000');
        auth()->logout();
        $this->travel(1)->minutes();

        $this->getJson('/api/app/pull')->assertStatus(401);
        $with = $this->signIn();

        // the first pull: the lists, the balances and the lines of the books
        $first = $this->getJson('/api/app/pull', $with)->assertOk()->assertJsonPath('full', true)->assertJsonPath('business.licence_until', null)->assertJsonPath('business.plan', 'pro')->assertJsonPath('user.is_owner', true);
        $this->assertContains('Old customer', collect($first->json('parties'))->pluck('name')->all());
        $this->assertTrue(collect($first->json('accounts'))->contains(fn ($a) => $a['id'] === $cash->id && $a['money']));
        $this->assertSame('1000.00', collect($first->json('balances'))->firstWhere('account_id', $cash->id)['balance']);
        $this->assertCount(2, $first->json('lines'));
        $this->assertCount(1, $first->json('vouchers'));

        $this->travel(2)->minutes();

        // offline: a new customer, money from him, a customer made after and an expense; sent twice
        [$a, $b, $c, $d] = [(string) Str::uuid(), (string) Str::uuid(), (string) Str::uuid(), (string) Str::uuid()];
        $category = \App\Models\AccountCategory::where('key', 'expense_rent')->firstOrFail();
        $ops = ['operations' => [
            ['id' => $a, 'type' => 'party.save', 'data' => ['after' => ['name' => 'Karim', 'phone' => '0700', 'group' => 'customers']]],
            ['id' => $b, 'type' => 'money_in', 'data' => ['party' => ['op' => $a], 'money' => $cash->id, 'amount' => '250', 'date' => today_iso(), 'note' => 'Offline']],
            ['id' => $c, 'type' => 'money_out', 'data' => ['party' => ['op' => (string) Str::uuid()], 'money' => $cash->id, 'amount' => '5']],
            ['id' => $d, 'type' => 'expense', 'data' => ['category' => $category->id, 'money' => $cash->id, 'amount' => '100', 'note' => 'Rent']],
        ]];
        $results = $this->postJson('/api/app/push', $ops, $with)->assertOk()->json('results');
        $this->assertSame(['done', 'done', 'error', 'done'], array_column($results, 'status'));
        $this->assertSame('party', $results[0]['subject']);
        $this->assertNotNull($results[1]['number']);
        $again = $this->postJson('/api/app/push', $ops, $with)->assertOk()->json('results');
        $this->assertTrue($again[1]['repeated']);
        $this->assertSame($results[1]['number'], $again[1]['number']);
        $this->assertSame(1, Voucher::where('reference', 'app:'.$b)->count());
        $this->assertSame(1, Party::where('name', 'Karim')->count());
        $this->assertSame('1150.00', \App\Support\Num::money(Ledger::balance($cash)));

        // the next pull brings only what changed, with the paper of the device marked as its own
        $next = $this->getJson('/api/app/pull?since='.urlencode($first->json('server_time')).'&line='.$first->json('line'), $with)->assertOk()->assertJsonPath('full', false);
        $this->assertSame('1150.00', collect($next->json('balances'))->firstWhere('account_id', $cash->id)['balance']);
        $this->assertSame($b, collect($next->json('vouchers'))->firstWhere('number', $results[1]['number'])['op']);
        $this->assertContains('Karim', collect($next->json('parties'))->pluck('name')->all());
        $this->assertNotContains('Old customer', collect($next->json('parties'))->pluck('name')->all());

        // the device cancels its paper
        $this->postJson('/api/app/push', ['operations' => [['id' => (string) Str::uuid(), 'type' => 'cancel', 'data' => ['paper' => ['op' => $b], 'reason' => 'Mistake']]]], $with)->assertJsonPath('results.0.status', 'done');
        $this->assertNotNull(Voucher::where('reference', 'app:'.$b)->value('cancelled_at'));
    }

    public function test_two_changes_to_the_same_customer_are_both_kept_until_the_owner_chooses(): void
    {
        $this->business(['plan' => 'pro']);
        $karim = Party::create(['account_group_id' => \App\Models\AccountGroup::byKey('customers')->id, 'name' => 'Karim', 'phone' => '0700']);
        $with = $this->signIn();

        // someone on the website changes the phone; the device, offline, changed the phone and the address
        $karim->update(['phone' => '0799']);
        $op = (string) Str::uuid();
        $this->postJson('/api/app/push', ['operations' => [['id' => $op, 'type' => 'party.save', 'data' => ['party' => ['id' => $karim->id],
            'before' => ['name' => 'Karim', 'phone' => '0700', 'address' => null], 'after' => ['name' => 'Karim', 'phone' => '0711', 'address' => 'Kabul']]]]], $with)
            ->assertJsonPath('results.0.status', 'conflict');
        // the address nobody else touched is written; the phone keeps the website's change until the owner chooses
        $this->assertSame(['0799', 'Kabul'], [$karim->fresh()->phone, $karim->fresh()->address]);
        $conflict = AppConflict::sole();
        $this->assertSame(['server' => '0799', 'device' => '0711'], $conflict->fields['phone']);
        $this->getJson('/api/app/pull', $with)->assertJsonPath('conflicts.0.fields.phone.device', '0711');

        $this->owner();
        $this->get('/app-devices')->assertOk()->assertSee('Two changes met')->assertSee('0711')->assertSee('Samsung A54');
        $this->post('/app-devices/conflicts/'.$conflict->id, ['choice' => 'device'])->assertSessionHas('success');
        $this->assertSame('0711', $karim->fresh()->phone);
        $this->get('/app-devices')->assertOk()->assertDontSee('Two changes met');
    }

    public function test_items_and_sales_travel_from_the_app_on_the_pro_plan_only(): void
    {
        $this->business(['plan' => 'pro']);
        $with = $this->signIn();
        $base = Currency::base();
        $cash = Accounts::cash(\App\Models\Branch::main(), $base);
        [$item, $buy, $sell] = [(string) Str::uuid(), (string) Str::uuid(), (string) Str::uuid()];
        $supplier = Party::create(['account_group_id' => \App\Models\AccountGroup::byKey('suppliers')->id, 'name' => 'Wholesaler']);
        $results = $this->postJson('/api/app/push', ['operations' => [
            ['id' => $item, 'type' => 'item.save', 'data' => ['after' => ['name' => 'Rice', 'unit' => 'pcs', 'sale_price' => '3000', 'cost_price' => '2000']]],
            ['id' => $buy, 'type' => 'purchase', 'data' => ['party' => ['id' => $supplier->id], 'currency' => $base->id, 'lines' => [['item' => ['op' => $item], 'qty' => '10', 'price' => '2000']]]],
            ['id' => $sell, 'type' => 'sale', 'data' => ['currency' => $base->id, 'lines' => [['item' => ['op' => $item], 'qty' => '2', 'price' => '3000']], 'paid' => '6000', 'money' => $cash->id]],
        ]], $with)->json('results');
        $this->assertSame(['done', 'done', 'done'], array_column($results, 'status'), json_encode($results));
        $this->assertSame(2, Invoice::count());
        $pull = $this->getJson('/api/app/pull', $with)->assertOk();
        $this->assertSame('8.000', number_format((float) collect($pull->json('stocks'))->firstWhere('item_id', Item::where('name', 'Rice')->value('id'))['stock'], 3, '.', ''));

        // a starter business has no sales in the app
        $this->business(['plan' => 'starter', 'slug' => 'small', 'owner_email' => 'owner@small.test']);
        $token = $this->postJson('/api/app/login', ['email' => 'owner@small.test', 'password' => 'password123'])->json('token');
        $this->postJson('/api/app/push', ['operations' => [['id' => (string) Str::uuid(), 'type' => 'item.save', 'data' => ['after' => ['name' => 'Tea']]]]], ['Authorization' => 'Bearer '.$token])
            ->assertJsonPath('results.0.status', 'error');
        $this->getJson('/api/app/pull', ['Authorization' => 'Bearer '.$token])->assertJsonPath('business.plan', 'starter')->assertJsonPath('items', []);
    }

    public function test_the_till_of_the_apps_sells_with_several_boxes_and_currencies(): void
    {
        $this->business(['plan' => 'pro']);
        $with = $this->signIn();
        $main = \App\Models\Branch::main();
        $afn = Currency::base();
        $usd = Currency::where('code', 'USD')->firstOrFail();
        \App\Services\Rates::set($main, $usd, '70');
        $rice = Item::create(['name' => 'Rice 5 kg', 'unit' => 'pcs', 'category' => 'Food', 'sale_price' => '700', 'track_stock' => true, 'is_active' => true]);
        \App\Services\Trade::adjust($rice, '10', '500');
        $pull = $this->getJson('/api/app/pull', $with)->assertOk();
        $this->assertSame('Food', collect($pull->json('items'))->firstWhere('id', $rice->id)['category']);

        [$afnBox, $usdBox] = [Accounts::cash($main, $afn), Accounts::cash($main, $usd)];
        $id = (string) Str::uuid();
        $r = $this->postJson('/api/app/push', ['operations' => [['id' => $id, 'type' => 'pos_sale', 'data' => [
            'currency' => $afn->id, 'lines' => [['item' => ['id' => $rice->id], 'qty' => '2', 'price' => '700']],
            'payments' => [['money' => $usdBox->id, 'amount' => '10'], ['money' => $afnBox->id, 'amount' => '700']],
        ]]]], $with)->json('results.0');
        $this->assertSame('done', $r['status'], json_encode($r));
        $invoice = Invoice::latest('id')->firstOrFail();
        $this->assertSame($invoice->number, $r['number']);
        $this->assertSame('1400.00', \App\Support\Num::money($invoice->paid));
        $this->assertSame(3, \App\Models\Voucher::where('reference', 'pos:'.$invoice->id)->count());

        // a cash customer who does not pay all of it is refused, with the reason
        $this->postJson('/api/app/push', ['operations' => [['id' => (string) Str::uuid(), 'type' => 'pos_sale', 'data' => [
            'currency' => $afn->id, 'lines' => [['item' => ['id' => $rice->id], 'qty' => '1', 'price' => '700']], 'payments' => [['money' => $afnBox->id, 'amount' => '100']],
        ]]]], $with)->assertJsonPath('results.0.status', 'error');

        // the picture of a product
        $this->get('/api/app/items/'.$rice->id.'/image', $with)->assertNotFound();
    }

    public function test_the_apps_learn_the_last_day_they_may_record_and_an_ended_business_is_refused(): void
    {
        $tenant = $this->business(['plan' => 'pro', 'licence_expires_on' => '2026-11-20']);
        $with = $this->signIn();
        $this->getJson('/api/app/pull', $with)->assertOk()->assertJsonPath('business.licence_until', '2026-11-27');   // seven days of grace
        $tenant->update(['status' => \App\Models\Central\Tenant::SUSPENDED, 'locked_reason' => 'licence']);
        $this->getJson('/api/app/pull', $with)->assertStatus(403)->assertJsonPath('locked', true);
        $this->postJson('/api/app/push', ['operations' => []], $with)->assertStatus(403);
    }

    public function test_a_device_signed_out_on_the_website_can_no_longer_sync(): void
    {
        $this->business(['plan' => 'pro']);
        $with = $this->signIn();
        $this->owner();
        $this->get('/app-devices')->assertOk()->assertSee('Samsung A54');
        $this->delete('/app-devices/'.\App\Models\AppDevice::sole()->id)->assertSessionHas('success');
        auth()->logout();
        $this->getJson('/api/app/pull', $with)->assertStatus(401)->assertJsonPath('signed_out', true);
        $this->assertSame(0, AppOperation::count());
    }
}
