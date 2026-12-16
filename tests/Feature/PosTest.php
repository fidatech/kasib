<?php

namespace Tests\Feature;

use App\Models\Branch;
use App\Models\Currency;
use App\Models\Invoice;
use App\Models\Item;
use App\Models\Party;
use App\Models\Voucher;
use App\Services\Accounts;
use App\Services\Ledger;
use App\Services\Rates;
use App\Services\Trade;
use App\Support\Num;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

/** The till (POS): cash, several boxes and currencies, credit, receipts, cancelling. */
class PosTest extends TestCase
{
    use RefreshDatabase;

    private Item $rice;

    private function setUpShop(): void
    {
        $this->business(['plan' => 'pro']);
        $this->owner();
        Rates::set(Branch::main(), Currency::where('code', 'USD')->firstOrFail(), '70');
        $this->rice = Item::create(['name' => 'Rice 5 kg', 'code' => '6200001', 'unit' => 'pcs', 'category' => 'Food', 'sale_price' => '700', 'cost_price' => '500', 'track_stock' => true, 'is_active' => true]);
        Trade::adjust($this->rice, '20', '500');
    }

    private function box(string $code): \App\Models\Account
    {
        return Accounts::cash(Branch::main(), Currency::where('code', $code)->firstOrFail());
    }

    private function sell(array $payments, ?int $party = null, string $qty = '2', string $currency = 'AFN', string $price = '700')
    {
        return $this->postJson('/pos', ['party_id' => $party, 'currency_id' => Currency::where('code', $currency)->value('id'),
            'lines' => [['item_id' => $this->rice->id, 'qty' => $qty, 'price' => $price]], 'payments' => $payments]);
    }

    public function test_the_till_shows_the_products_and_sells_to_a_cash_customer(): void
    {
        $this->setUpShop();
        $this->get('/pos')->assertOk()->assertSee('Rice 5 kg')->assertSee('6200001')->assertSee('Food');
        $afn = $this->box('AFN');
        $before = Ledger::balance($afn);

        $r = $this->sell([['account_id' => $afn->id, 'amount' => '1400']])->assertOk()->assertJsonPath('ok', true);
        $invoice = Invoice::findOrFail($r->json('id'));
        $this->assertSame('1400.00', Num::money($invoice->total));
        $this->assertSame('1400.00', Num::money($invoice->paid));
        $this->assertSame('1400.00', Num::money(Num::sub(Ledger::balance($afn), $before)));
        $this->assertSame('18', qty($this->rice->fresh()->stock));

        // receipts on three papers, and the link for the customer that needs no sign-in
        foreach (['80', '58', 'a4'] as $size) {
            $this->get($r->json('receipt.'.$size))->assertOk()->assertSee($invoice->number)->assertSee('Rice 5 kg')->assertSee('1,400.00');
        }
        $this->assertStringStartsWith('https://wa.me/', $r->json('whatsapp'));
        parse_str(parse_url($r->json('whatsapp'), PHP_URL_QUERY), $q);
        preg_match('/https?:\S+/', $q['text'], $link);
        auth()->logout();
        $this->get($link[0])->assertOk()->assertSee($invoice->number);
        $this->get(preg_replace('/signature=\w+/', 'signature=x', $link[0]))->assertForbidden();
    }

    public function test_a_cash_customer_pays_in_afghanis_and_dollars_and_the_dollars_go_to_their_box(): void
    {
        $this->setUpShop();
        [$afn, $usd] = [$this->box('AFN'), $this->box('USD')];
        $usdBefore = Ledger::balance($usd);
        $afnBefore = Ledger::balance($afn);
        // 1,400 AFN: 10 USD (700 AFN at 70) and 700 AFN
        $r = $this->sell([['account_id' => $usd->id, 'amount' => '10'], ['account_id' => $afn->id, 'amount' => '700']]);
        $r->assertOk();
        $invoice = Invoice::findOrFail($r->json('id'));
        $this->assertSame('1400.00', Num::money($invoice->paid));
        $this->assertSame('10.00', Num::money(Num::sub(Ledger::balance($usd), $usdBefore)));
        $this->assertSame('700.00', Num::money(Num::sub(Ledger::balance($afn), $afnBefore)));
        $this->assertSame(1, Voucher::where('reference', 'pos:'.$invoice->id)->where('kind', Voucher::EXCHANGE)->count());
        // the cash customer owes nothing
        foreach (Trade::walkIn()->accounts as $a) {
            $this->assertTrue(Num::isZero(Ledger::balance($a)), $a->currency_id.': '.Ledger::balance($a));
        }
        $this->get('/pos/receipt/'.$invoice->id.'?size=80')->assertOk()->assertSee('10.00 USD')->assertSee('700.00 AFN');

        // a cash customer pays all of it
        $this->sell([['account_id' => $afn->id, 'amount' => '1000']])->assertStatus(422)->assertJsonPath('ok', false);
        $this->sell([['account_id' => $afn->id, 'amount' => '5000']])->assertStatus(422);

        // cancelling the sale takes back every box and the exchange, and the stock
        Trade::cancel($invoice->fresh(), 'test');
        $this->assertSame(Num::money($usdBefore), Num::money(Ledger::balance($usd)));
        $this->assertSame(Num::money($afnBefore), Num::money(Ledger::balance($afn)));
        $this->assertSame(0, Voucher::where('reference', 'pos:'.$invoice->id)->whereNull('cancelled_at')->count());
        $this->assertSame('20', qty($this->rice->fresh()->stock));
    }

    public function test_the_rest_goes_on_the_account_of_a_customer(): void
    {
        $this->setUpShop();
        $karim = Party::create(['account_group_id' => \App\Models\AccountGroup::byKey('customers')->id, 'name' => 'Karim', 'phone' => '0700123456']);
        $r = $this->sell([['account_id' => $this->box('AFN')->id, 'amount' => '400']], $karim->id)->assertOk();
        $this->assertStringStartsWith('https://wa.me/93700123456', $r->json('whatsapp'));
        $this->assertSame('-1000.00', Num::money(\App\Services\Vouchers::balances($karim->fresh())[0]['amount']));   // the books show what a customer owes below zero
        $this->get('/pos/receipt/'.$r->json('id').'?size=a4')->assertOk()->assertSee('Karim')->assertSee('1,000.00 AFN');

        // nothing paid at all: all of it on the account
        $this->sell([], $karim->id)->assertOk();
    }

    public function test_the_till_belongs_to_the_pro_plan(): void
    {
        $this->business(['plan' => 'starter']);
        $this->owner();
        $this->get('/pos')->assertStatus(403);
    }
}
