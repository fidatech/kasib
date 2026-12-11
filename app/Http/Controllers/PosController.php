<?php

namespace App\Http\Controllers;

use App\Exceptions\UserError;
use App\Models\Account;
use App\Models\AccountGroup;
use App\Models\Currency;
use App\Models\Invoice;
use App\Models\Item;
use App\Models\ItemStock;
use App\Models\Party;
use App\Models\Warehouse;
use App\Services\Accounts;
use App\Services\Pos;
use App\Services\Rates;
use App\Services\Trade;
use App\Support\Num;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Gate;
use Illuminate\Support\Facades\URL;
use Illuminate\View\View;

/**
 * The till (POS) of the Pro plan: products as pictures by category, a barcode scanner or a search,
 * the cart, and payment in one or several boxes and currencies, the rest on the customer's account.
 * Receipts print on 80 mm and 58 mm receipt printers and on A4, or go to the customer on WhatsApp.
 */
class PosController extends Controller
{
    public function index(): View
    {
        Gate::authorize('transactions.manage');
        $branch = current_branch();
        Accounts::ensureCash($branch);
        $base = Currency::base();
        $stock = ItemStock::where('branch_id', $branch->id)->selectRaw('item_id, SUM(stock) as stock')->groupBy('item_id')->pluck('stock', 'item_id');
        $items = Item::where('is_active', true)->orderBy('name')->get()->map(fn (Item $i) => [
            'id' => $i->id, 'name' => $i->name, 'code' => (string) $i->code, 'category' => (string) $i->category, 'unit' => $i->unit,
            'price' => Num::money($i->sale_price), 'track' => (bool) $i->track_stock, 'stock' => (string) Num::round($stock[$i->id] ?? 0, 3),
            'image' => $i->image ? route('items.image', ['id' => $i->id, 'size' => 'thumb', 'v' => $i->updated_at?->timestamp]) : null,
        ]);
        $groups = AccountGroup::where('type', AccountGroup::PARTY)->pluck('id');
        $customers = Party::whereIn('account_group_id', $groups)->where('is_active', true)->where('is_system', false)->orderBy('name')->get(['id', 'name', 'phone'])
            ->map(fn (Party $p) => ['id' => $p->id, 'name' => $p->name, 'phone' => (string) $p->phone]);
        $money = Account::with(['currency', 'party'])->where('branch_id', $branch->id)->where('is_active', true)->whereIn('account_category_id', \App\Models\AccountCategory::moneyIds())->get()
            ->sortBy(fn (Account $a) => [$a->party?->group?->key === 'cash' ? 0 : 1, $a->currency_id])->values()
            ->map(fn (Account $a) => ['id' => $a->id, 'label' => $a->label(), 'currency' => $a->currency_id]);
        $currencies = Currency::where('is_active', true)->orderBy('sort')->orderBy('id')->get()->map(fn (Currency $c) => [
            'id' => $c->id, 'code' => $c->code, 'base' => (bool) $c->is_base, 'rate' => $c->is_base ? '1' : (Rates::current($branch, $c) ?? null),
        ]);

        return view('pos.index', [
            'data' => ['items' => $items, 'customers' => $customers, 'money' => $money, 'currencies' => $currencies, 'base' => $base->id,
                'warehouses' => Warehouse::where('branch_id', $branch->id)->where('is_active', true)->orderByDesc('is_default')->get(['id', 'name']),
                'business' => setting('company_name') ?: tenant()->name, 'user' => auth()->user()->name,
                'sell' => route('pos.store'), 'today' => today_iso()],
        ]);
    }

    public function store(Request $request): JsonResponse
    {
        Gate::authorize('transactions.manage');
        $data = $request->validate([
            'party_id' => ['nullable', 'integer'], 'currency_id' => ['required', 'integer'], 'discount' => ['nullable', 'numeric', 'min:0'],
            'warehouse_id' => ['nullable', 'integer'], 'note' => ['nullable', 'string', 'max:255'],
            'lines' => ['required', 'array', 'min:1', 'max:300'], 'lines.*.item_id' => ['required', 'integer'], 'lines.*.qty' => ['required', 'numeric', 'gt:0'], 'lines.*.price' => ['required', 'numeric', 'min:0'],
            'payments' => ['nullable', 'array', 'max:10'], 'payments.*.account_id' => ['required', 'integer'], 'payments.*.amount' => ['required', 'numeric', 'min:0'],
        ]);
        try {
            $party = ! empty($data['party_id']) ? Party::findOrFail((int) $data['party_id']) : null;
            $currency = Currency::where('is_active', true)->findOrFail((int) $data['currency_id']);
            $payments = [];
            foreach ($data['payments'] ?? [] as $p) {
                $payments[] = ['account' => Account::with('currency')->findOrFail((int) $p['account_id']), 'amount' => $p['amount']];
            }
            $warehouse = ! empty($data['warehouse_id']) ? Warehouse::where('branch_id', current_branch()->id)->findOrFail((int) $data['warehouse_id']) : null;
            $invoice = Pos::sell($party, $currency, $data['lines'], $data['discount'] ?? 0, $payments, today_iso(), $data['note'] ?? null, $warehouse);
        } catch (UserError $e) {
            return response()->json(['ok' => false, 'message' => $e->getMessage()], 422);
        }

        return response()->json(['ok' => true] + $this->answer($invoice));
    }

    private function answer(Invoice $invoice): array
    {
        $public = URL::temporarySignedRoute('receipt.show', now()->addDays(90), ['id' => $invoice->id]);
        $phone = preg_replace('/\D/', '', (string) $invoice->party?->phone);
        if (str_starts_with($phone, '07')) {
            $phone = '93'.substr($phone, 1);          // Afghan mobile numbers
        }
        $text = (setting('company_name') ?: tenant()->name)."\n".__('Receipt').' '.$invoice->number."\n".__('Total').': '.money($invoice->total, $invoice->currency->code)."\n".$public;

        return [
            'id' => $invoice->id, 'number' => $invoice->number, 'total' => money($invoice->total, $invoice->currency->code),
            'receipt' => ['80' => route('pos.receipt', ['id' => $invoice->id, 'size' => '80']), '58' => route('pos.receipt', ['id' => $invoice->id, 'size' => '58']), 'a4' => route('pos.receipt', ['id' => $invoice->id, 'size' => 'a4'])],
            'whatsapp' => 'https://wa.me/'.($phone ?: '').'?text='.rawurlencode($text),
        ];
    }

    /** A receipt to print: 80 mm, 58 mm or A4. */
    public function receipt(Request $request): View
    {
        Gate::authorize('transactions.view');
        $invoice = Invoice::with(['lines.item', 'party', 'currency', 'creator'])->where('kind', Invoice::SALE)->findOrFail((int) $request->route('id'));

        return $this->paper($invoice, in_array($request->query('size'), ['58', 'a4'], true) ? $request->query('size') : '80', true);
    }

    /** The receipt a customer opens from WhatsApp: a signed link, no sign-in. */
    public function show(Request $request): View
    {
        $invoice = Invoice::with(['lines.item', 'party', 'currency', 'creator'])->where('kind', Invoice::SALE)->findOrFail((int) $request->route('id'));

        return $this->paper($invoice, 'a4', false);
    }

    private function paper(Invoice $invoice, string $size, bool $print): View
    {
        return view('pos.receipt', ['invoice' => $invoice, 'size' => $size, 'print' => $print, 'payments' => Pos::payments($invoice),
            'business' => setting('company_name') ?: tenant()->name, 'phone' => setting('company_phone'), 'address' => setting('company_address')]);
    }
}
