<?php

namespace App\Http\Controllers\Api;

use App\Http\Controllers\Controller;
use App\Models\Account;
use App\Models\AccountCategory;
use App\Models\AccountGroup;
use App\Models\AppConflict;
use App\Models\AppDevice;
use App\Models\Currency;
use App\Models\ExchangeRate;
use App\Models\Expense;
use App\Models\Invoice;
use App\Models\Item;
use App\Models\ItemStock;
use App\Models\Party;
use App\Models\Unit;
use App\Models\User;
use App\Models\Voucher;
use App\Models\Warehouse;
use App\Services\Accounts;
use App\Services\AppSync;
use App\Services\Billing;
use App\Support\Num;
use App\Support\Totp;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Carbon;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use Illuminate\Support\Facades\RateLimiter;

/**
 * The door of the phone and computer apps. A device signs in once with the email and password
 * of a user (and the code of the phone when the user has two-step sign-in), keeps the key it is
 * given, and then:
 *
 *   GET  /api/app/pull?since=…   everything that changed since its last pull (the first pull: the
 *                                 lists and the last twelve months of the books)
 *   POST /api/app/push           what it recorded while offline (see App\Services\AppSync)
 *
 * The app keeps a copy in its own database and works from it, with or without internet.
 */
class AppSyncController extends Controller
{
    /** How far back the first pull brings the lines of the books; older ones are summed into an opening. */
    public const MONTHS = 12;

    /** About how many lines of the books the first pull brings. */
    public const LINES = 20000;

    public function login(Request $request): JsonResponse
    {
        $data = $request->validate(['email' => ['required', 'email'], 'password' => ['required', 'string'], 'code' => ['nullable', 'string', 'max:10'],
            'device' => ['nullable', 'string', 'max:120'], 'platform' => ['nullable', 'string', 'max:20']]);
        $key = 'app-login:'.tenant()->id.':'.strtolower($data['email']).'|'.$request->ip();
        if (RateLimiter::tooManyAttempts($key, 6)) {
            return response()->json(['message' => __('auth.throttle', ['seconds' => RateLimiter::availableIn($key)])], 429);
        }
        $user = User::where('email', strtolower(trim($data['email'])))->where('is_active', true)->first();
        if (! $user || ! Hash::check($data['password'], $user->password)) {
            RateLimiter::hit($key, 300);

            return response()->json(['message' => __('auth.failed')], 422);
        }
        if ($user->two_factor_confirmed_at && $user->two_factor_secret) {
            if (! filled($data['code'] ?? null)) {
                return response()->json(['message' => __('Write the code from the authenticator app on your phone.'), 'two_step' => true], 422);
            }
            if (! Totp::verify(Crypt::decryptString($user->two_factor_secret), $data['code'])) {
                RateLimiter::hit($key, 300);

                return response()->json(['message' => __('This code is not right. Look at the app again: the code changes every 30 seconds.'), 'two_step' => true], 422);
            }
        }
        RateLimiter::clear($key);
        [$device, $token] = AppDevice::issue($user, $data['device'] ?? 'Device', $data['platform'] ?? 'app');
        auth()->setUser($user);
        audit('signed in', null, $user->name.' · '.$device->name);

        return response()->json(['token' => $token, 'user' => ['id' => $user->id, 'name' => $user->name, 'email' => $user->email, 'locale' => $user->locale]]);
    }

    public function logout(Request $request): JsonResponse
    {
        $request->attributes->get('app_device')->update(['revoked_at' => now()]);

        return response()->json(['ok' => true]);
    }

    public function push(Request $request): JsonResponse
    {
        $data = $request->validate(['operations' => ['required', 'array', 'max:200']]);

        return response()->json(['results' => AppSync::push($request->attributes->get('app_device'), $data['operations']), 'server_time' => now()->toIso8601String()]);
    }

    public function resolve(Request $request): JsonResponse
    {
        $data = $request->validate(['choice' => ['required', 'in:device,server']]);
        abort_unless($request->user()->isAdmin(), 403, __('Only the owner chooses between two changes.'));
        $conflict = AppConflict::findOrFail((int) $request->route('id'));
        AppSync::resolve($conflict, $data['choice'], $request->user());

        return response()->json($conflict->fresh()->answer());
    }

    public function pull(Request $request): JsonResponse
    {
        $request->validate(['since' => ['nullable', 'date'], 'line' => ['nullable', 'integer', 'min:0']]);
        $user = $request->user();
        $branch = current_branch();
        $now = now();
        $since = $request->filled('since') ? Carbon::parse($request->input('since'))->setTimezone(config('app.timezone'))->subSeconds(5) : null;
        $full = $since === null;
        $from = $now->copy()->subMonthsNoOverflow(self::MONTHS)->startOfMonth()->toDateString();
        $lastLine = (int) $request->input('line', 0);
        $changed = fn ($query, string $column = 'updated_at') => $full ? $query : $query->where($column, '>=', $since);
        $plan = Billing::plan(tenant());
        Accounts::ensureCash($branch);

        // the accounts of this branch the app works with: the money accounts and those of customers and suppliers
        $categories = AccountCategory::moneyIds();
        $accounts = $changed(Account::where('branch_id', $branch->id)->where(fn ($q) => $q->whereNotNull('party_id')->orWhereIn('account_category_id', $categories)))->get();
        $accountIds = Account::where('branch_id', $branch->id)->where(fn ($q) => $q->whereNotNull('party_id')->orWhereIn('account_category_id', $categories))->pluck('id');

        $balances = DB::table('account_balances')->whereIn('account_id', $accountIds)->when(! $full, fn ($q) => $q->where('updated_at', '>=', $since))->get(['account_id', 'balance']);

        // the first pull brings the latest stretch of the books (at most twelve months and about
        // twenty thousand lines); what is older is summed into an opening balance per account
        if ($full) {
            $cut = DB::table('journal_lines')->whereIn('account_id', $accountIds)->where('is_void', false)
                ->orderByDesc('date')->orderByDesc('id')->skip(self::LINES)->value('date');
            if ($cut && substr((string) $cut, 0, 10) > $from) {
                $from = substr((string) $cut, 0, 10);
            }
        }

        $lineQuery = DB::table('journal_lines')->join('journal_entries as e', 'e.id', '=', 'journal_lines.journal_entry_id')
            ->whereIn('journal_lines.account_id', $accountIds)
            ->select(['journal_lines.id', 'journal_lines.account_id', 'journal_lines.date', 'journal_lines.debit', 'journal_lines.credit', 'journal_lines.memo', 'journal_lines.is_void',
                'e.number', 'e.type', 'e.description', 'e.source_type', 'e.source_id']);
        if ($full) {
            $lineQuery->where('journal_lines.date', '>=', $from);
        } else {
            $lineQuery->where(fn ($q) => $q->where('journal_lines.id', '>', $lastLine)->orWhere('e.created_at', '>=', $since)->orWhere('e.updated_at', '>=', $since));
        }
        $lines = $lineQuery->orderByDesc('journal_lines.id')->limit(self::LINES * 2)->get()->reverse()->values();

        $openings = [];
        if ($full) {
            foreach (DB::table('journal_lines')->whereIn('account_id', $accountIds)->where('is_void', false)->where('date', '<', $from)
                ->groupBy('account_id')->selectRaw('account_id, SUM(debit) - SUM(credit) AS balance')->get() as $row) {
                if (! Num::isZero((string) $row->balance)) {
                    $openings[] = ['account_id' => (int) $row->account_id, 'balance' => Num::money((string) $row->balance)];
                }
            }
        }

        // the papers of the day book
        $paperFrom = $full ? $from : null;
        $vouchers = Voucher::where('branch_id', $branch->id)->when($paperFrom, fn ($q) => $q->where('date', '>=', $paperFrom))->when(! $full, fn ($q) => $q->where('updated_at', '>=', $since))
            ->with('creator:id,name')->orderByDesc('id')->limit(self::LINES)->get()->reverse();
        $invoices = $plan === 'pro' ? Invoice::where('branch_id', $branch->id)->when($paperFrom, fn ($q) => $q->where('date', '>=', $paperFrom))->when(! $full, fn ($q) => $q->where('updated_at', '>=', $since))
            ->with(['lines', 'creator:id,name'])->orderByDesc('id')->limit(5000)->get()->reverse() : collect();
        $expenses = Expense::where('branch_id', $branch->id)->when($paperFrom, fn ($q) => $q->where('date', '>=', $paperFrom))->when(! $full, fn ($q) => $q->where('updated_at', '>=', $since))
            ->orderByDesc('id')->limit(5000)->get()->reverse();

        $rates = [];
        foreach (Currency::where('is_active', true)->where('is_base', false)->get() as $currency) {
            $rate = ExchangeRate::where('branch_id', $branch->id)->where('currency_id', $currency->id)->orderByDesc('id')->first();
            if ($rate) {
                $rates[] = ['currency_id' => $currency->id, 'rate' => (string) $rate->rate, 'buy' => $rate->buy_rate !== null ? (string) $rate->buy_rate : null, 'sell' => $rate->sell_rate !== null ? (string) $rate->sell_rate : null, 'at' => $rate->created_at?->toIso8601String()];
            }
        }

        $abilities = [];
        foreach (['transactions', 'expenses', 'accounts', 'reports', 'days', 'currencies'] as $area) {
            $abilities[$area] = ['view' => $user->can($area.'.view'), 'manage' => $user->can($area.'.manage')];
        }
        foreach (AccountGroup::all() as $group) {
            $abilities['group-'.$group->key] = ['view' => $user->can('group-'.$group->key.'.view'), 'manage' => $user->can('group-'.$group->key.'.manage')];
        }

        $request->attributes->get('app_device')->forceFill(['last_seen_at' => $now])->saveQuietly();

        return response()->json([
            'server_time' => $now->toIso8601String(),
            'full' => $full,
            'window_from' => $full ? $from : null,
            'line' => max($lastLine, (int) ($lines->max('id') ?? 0)),
            'business' => [
                'name' => (string) (setting('company_name') ?: tenant()->name), 'plan' => $plan, 'date' => today_iso(),
                'branch' => ['id' => $branch->id, 'name' => $branch->name, 'name_local' => $branch->name_local],
                'base_currency_id' => Currency::base()->id, 'address' => request()->getHost(),
                'licence_days' => tenant()->daysLeft(),
                // the last day the apps may record without hearing from the server again (the end of the licence and its days of grace)
                'licence_until' => $this->licenceUntil(),
            ],
            'user' => ['id' => $user->id, 'name' => $user->name, 'email' => $user->email, 'locale' => $user->locale, 'calendar' => $user->calendar, 'is_owner' => $user->isAdmin(),
                'transaction_limit' => $user->transaction_limit !== null ? (string) $user->transaction_limit : null, 'can' => $abilities],
            'currencies' => Currency::orderBy('sort')->orderBy('id')->get(['id', 'code', 'name', 'name_local', 'symbol', 'quote_unit', 'is_base', 'is_active', 'sort']),
            'rates' => $rates,
            'groups' => AccountGroup::orderBy('sort')->orderBy('id')->get(['id', 'key', 'name', 'name_fa', 'name_ps', 'type', 'is_active', 'sort']),
            'categories' => AccountCategory::whereIn('nature', ['income', 'expense'])->whereNotIn('key', ['cost_of_goods', 'sales_income', 'depreciation', 'cash_shortage', 'cash_excess', 'exchange_income', 'trade_loss', 'trade_income'])
                ->orderBy('sort')->orderBy('id')->get(['id', 'key', 'name', 'name_local', 'nature']),
            'warehouses' => $plan === 'pro' ? Warehouse::where('branch_id', $branch->id)->orderByDesc('is_default')->orderBy('id')->get(['id', 'name', 'is_default', 'is_active']) : [],
            'units' => $plan === 'pro' ? Unit::orderBy('id')->get(['id', 'name', 'name_local']) : [],
            'parties' => $changed(Party::query())->orderBy('id')->get(['id', 'account_group_id', 'name', 'phone', 'address', 'notes', 'credit_limit', 'is_system', 'is_active', 'user_id', 'updated_at']),
            'accounts' => $accounts->map(fn (Account $a) => ['id' => $a->id, 'party_id' => $a->party_id, 'currency_id' => $a->currency_id, 'category_id' => $a->account_category_id,
                'name' => $a->name, 'name_local' => $a->name_local, 'system_key' => $a->system_key, 'is_active' => (bool) $a->is_active, 'money' => in_array((int) $a->account_category_id, $categories, true)])->values(),
            'balances' => $balances->map(fn ($b) => ['account_id' => (int) $b->account_id, 'balance' => Num::money($b->balance)])->values(),
            'openings' => $openings,
            'lines' => $lines->map(fn ($l) => ['id' => $l->id, 'account_id' => $l->account_id, 'date' => substr((string) $l->date, 0, 10), 'debit' => Num::money($l->debit), 'credit' => Num::money($l->credit),
                'memo' => $l->memo ?: $l->description, 'number' => $l->number, 'type' => $l->type, 'void' => (bool) $l->is_void, 'source' => $this->source($l->source_type), 'source_id' => $l->source_id])->values(),
            'items' => $plan === 'pro' ? $changed(Item::query())->orderBy('id')->get(['id', 'name', 'code', 'unit', 'category', 'image', 'sale_price', 'cost_price', 'track_stock', 'reorder_level', 'is_active', 'notes', 'updated_at']) : [],
            'stocks' => $plan === 'pro' ? ItemStock::where('branch_id', $branch->id)->get(['item_id', 'warehouse_id', 'stock', 'avg_cost']) : [],
            'vouchers' => $vouchers->map(fn (Voucher $v) => ['id' => $v->id, 'number' => $v->number, 'kind' => $v->kind, 'date' => $v->date?->toDateString(), 'party_id' => $v->party_id,
                'account_id' => $v->account_id, 'other_account_id' => $v->other_account_id, 'currency_id' => $v->currency_id, 'amount' => Num::money($v->amount),
                'other_currency_id' => $v->other_currency_id, 'other_amount' => $v->other_amount !== null ? Num::money($v->other_amount) : null, 'fee' => $v->fee !== null ? Num::money($v->fee) : null,
                'profit' => $v->profit !== null ? Num::money($v->profit) : null, 'due' => $v->due_date?->toDateString(), 'note' => $v->description, 'by' => $v->creator?->name,
                'cancelled' => $v->cancelled_at !== null, 'op' => str_starts_with((string) $v->reference, 'app:') ? substr($v->reference, 4) : null, 'at' => $v->created_at?->toIso8601String()])->values(),
            'invoices' => $invoices->map(fn (Invoice $i) => ['id' => $i->id, 'number' => $i->number, 'kind' => $i->kind, 'date' => $i->date?->toDateString(), 'party_id' => $i->party_id, 'currency_id' => $i->currency_id,
                'subtotal' => Num::money($i->subtotal), 'discount' => Num::money($i->discount), 'total' => Num::money($i->total), 'paid' => Num::money($i->paid), 'due' => $i->due_date?->toDateString(),
                'note' => $i->note, 'warehouse_id' => $i->warehouse_id, 'by' => $i->creator?->name, 'cancelled' => $i->cancelled_at !== null, 'at' => $i->created_at?->toIso8601String(),
                'lines' => $i->lines->map(fn ($l) => ['item_id' => $l->item_id, 'description' => $l->description, 'qty' => (string) Num::round($l->qty, 3), 'price' => Num::money($l->price), 'amount' => Num::money($l->amount)])->values()])->values(),
            'expenses' => $expenses->map(fn (Expense $e) => ['id' => $e->id, 'date' => substr((string) $e->date, 0, 10), 'category_id' => $e->account_category_id, 'account_id' => $e->paid_account_id, 'currency_id' => $e->currency_id,
                'amount' => Num::money($e->amount), 'note' => $e->description, 'cancelled' => $e->cancelled_at !== null, 'at' => $e->created_at?->toIso8601String()])->values(),
            'conflicts' => AppConflict::whereNull('resolved_at')->when(! $user->isAdmin(), fn ($q) => $q->where('user_id', $user->id))->orderBy('id')->limit(200)->get()->map->answer()->values(),
        ]);
    }

    private function licenceUntil(): ?string
    {
        $tenant = tenant();
        if (\App\Services\Demo::is($tenant) || ! $tenant->licence_expires_on) {
            return null;
        }

        return $tenant->licence_expires_on->copy()->addDays(\App\Services\Licence::rules()['grace_days'])->toDateString();
    }

    private function source(?string $type): ?string
    {
        return match ($type) {
            null => null,
            (new Voucher)->getMorphClass() => 'voucher',
            (new Invoice)->getMorphClass() => 'invoice',
            (new Expense)->getMorphClass() => 'expense',
            default => 'other',
        };
    }

    /** The picture of a product for the till of the apps (?size=thumb: the small one). */
    public function image(Request $request): \Symfony\Component\HttpFoundation\Response
    {
        abort_unless(\App\Services\Billing::plan(tenant()) === 'pro', 404);
        $item = \App\Models\Item::findOrFail((int) $request->route('id'));
        $path = $item->image ? ($request->query('size') === 'thumb' ? \App\Services\ItemPhotos::thumbPath($item->image) : $item->image) : null;
        abort_unless($path && \Illuminate\Support\Facades\Storage::disk('local')->exists($path), 404);

        return response(\Illuminate\Support\Facades\Storage::disk('local')->get($path), 200, ['Content-Type' => 'image/jpeg', 'Cache-Control' => 'private, max-age=604800']);
    }
}
