<?php

namespace App\Services;

use App\Exceptions\UserError;
use App\Models\Account;
use App\Models\AccountCategory;
use App\Models\Currency;
use App\Models\Invoice;
use App\Models\Party;
use App\Models\Warehouse;
use App\Support\Num;
use Illuminate\Support\Facades\DB;

/**
 * The till (POS): a sale over the counter, paid at once in one or several boxes and currencies,
 * the rest (if any) on the customer's account.
 *
 * The sale is an ordinary sale invoice. Each payment is an ordinary Money In paper into its box;
 * a payment in another currency than the sale is first exchanged at the rate of the day (an
 * Exchange paper into the box of that currency) and then counted against the sale. Every paper of
 * the till carries the reference "pos:<invoice id>", so cancelling the sale cancels them all.
 */
class Pos
{
    /**
     * @param  array<int, array{item_id: int, qty: mixed, price: mixed}>  $lines
     * @param  array<int, array{account: Account, amount: mixed}>  $payments  in the currency of each box
     */
    public static function sell(?Party $party, Currency $currency, array $lines, mixed $discount, array $payments, string $date, ?string $note = null, ?Warehouse $warehouse = null): Invoice
    {
        $party ??= Trade::walkIn();
        $branch = current_branch();
        $moneyIds = AccountCategory::moneyIds();

        // what each payment is worth in the currency of the sale
        $taken = [];
        $settled = '0.00';
        foreach ($payments as $p) {
            $account = $p['account'];
            if ((int) $account->branch_id !== (int) $branch->id || ! in_array((int) $account->account_category_id, $moneyIds, true) || ! $account->is_active) {
                throw new UserError(__('Choose a cash box, a bank or a saraf of this branch.'));
            }
            $amount = Num::money($p['amount'] ?? 0);
            if (! Num::isPositive($amount)) {
                continue;
            }
            $worth = (int) $account->currency_id === (int) $currency->id ? $amount : Num::money(Num::mul($amount, Rates::cross($branch, $account->currency, $currency)));
            $taken[] = ['account' => $account, 'amount' => $amount, 'worth' => $worth];
            $settled = Num::money(Num::add($settled, $worth));
        }

        return DB::transaction(function () use ($party, $currency, $lines, $discount, $date, $note, $warehouse, $taken, $settled, $branch) {
            // a cash customer pays it all: a few afghanis of rounding between currencies go to the last payment
            $subtotal = '0';
            foreach ($lines as $line) {
                $subtotal = Num::add($subtotal, Num::money(Num::mul($line['qty'], $line['price'])));
            }
            $total = Num::money(Num::sub($subtotal, Num::money($discount ?: 0)));
            $gap = Num::sub($total, $settled);
            if ($taken && Num::cmp(Num::abs($gap), '1') <= 0 && ($party->is_system || Num::isNegative($gap))) {
                $last = count($taken) - 1;
                $taken[$last]['worth'] = Num::money(Num::add($taken[$last]['worth'], $gap));
                $settled = $total;
            }

            $invoice = Trade::record(Invoice::SALE, $party, $currency, $date, $lines, $discount, 0, null, null, $note, [], $warehouse, $settled);
            $text = trim(__('Till').' '.$invoice->number);
            foreach ($taken as $t) {
                $box = $t['account'];
                $foreign = (int) $box->currency_id !== (int) $currency->id;
                // a payment in another currency is counted in the currency of the sale, then exchanged into its own box
                $into = $foreign ? Accounts::cash($branch, $currency) : $box;
                $voucher = Vouchers::moneyIn($party, $into, $date, $t['worth'], null, $text);
                $voucher->forceFill(['reference' => 'pos:'.$invoice->id])->saveQuietly();
                if ($foreign) {
                    $exchange = Vouchers::exchange($into, $box, $date, $t['worth'], $t['amount'], $text);
                    $exchange->forceFill(['reference' => 'pos:'.$invoice->id])->saveQuietly();
                }
            }

            return $invoice->fresh(['lines', 'party', 'currency']);
        });
    }

    /** The papers that paid a sale of the till: [box name, amount, currency code]. */
    public static function payments(Invoice $invoice): array
    {
        $rows = [];
        $papers = \App\Models\Voucher::where('reference', 'pos:'.$invoice->id)->whereNull('cancelled_at')->orderBy('id')->get()->values();
        foreach ($papers as $i => $v) {
            if ($v->kind === \App\Models\Voucher::EXCHANGE) {
                // a payment in another currency: the exchange that follows its Money In shows what came into its box
                $rows[] = ['box' => Account::find($v->other_account_id)?->label() ?? '', 'amount' => $v->other_amount, 'code' => Currency::find($v->other_currency_id)?->code];
            } elseif (($papers[$i + 1] ?? null)?->kind !== \App\Models\Voucher::EXCHANGE) {
                $rows[] = ['box' => Account::find($v->account_id)?->label() ?? '', 'amount' => $v->amount, 'code' => Currency::find($v->currency_id)?->code];
            }
        }
        if (! $rows && $invoice->paymentVoucher) {
            $v = $invoice->paymentVoucher;
            $rows[] = ['box' => Account::find($v->account_id)?->label() ?? '', 'amount' => $v->amount, 'code' => Currency::find($v->currency_id)?->code];
        }

        return $rows;
    }
}
