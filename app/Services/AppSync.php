<?php

namespace App\Services;

use App\Exceptions\UserError;
use App\Models\Account;
use App\Models\AccountCategory;
use App\Models\AccountGroup;
use App\Models\Alert;
use App\Models\AppConflict;
use App\Models\AppDevice;
use App\Models\AppOperation;
use App\Models\Branch;
use App\Models\Currency;
use App\Models\Expense;
use App\Models\Invoice;
use App\Models\Item;
use App\Models\Notice;
use App\Models\Party;
use App\Models\User;
use App\Models\Voucher;
use App\Models\Warehouse;
use App\Support\Num;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Validator;
use Illuminate\Validation\ValidationException;

/**
 * What the phone and computer apps recorded while they had no internet, applied to the books in
 * the order it was recorded. Every operation carries the id the device gave it: one that arrives
 * twice is answered from the first time. The papers go through the same services as the screens
 * of the website, so the same rules apply (rates, closed days, stock, limits, permissions).
 *
 * A device refers to a customer or an item it made itself before it had a number from the server
 * as {"op": "<id of the operation that made it>"}; one that already has a number as {"id": 12}.
 *
 * A change to a customer or an item carries the values the device saw before ("before") and the
 * new ones ("after"). A field that nobody else changed takes the new value; a field that someone
 * else changed differently is a conflict: the books keep the other change, the device's version is
 * kept beside it, and the owner chooses later. Nothing is lost.
 */
class AppSync
{
    public const TYPES = ['party.save', 'item.save', 'money_in', 'money_out', 'transfer', 'exchange', 'expense', 'income', 'sale', 'purchase', 'sale_return', 'purchase_return', 'pos_sale', 'cancel', 'rate'];

    /** Party and item fields a device may change. */
    private const PARTY_FIELDS = ['name', 'phone', 'address', 'notes', 'credit_limit', 'group', 'is_active'];

    private const ITEM_FIELDS = ['name', 'code', 'unit', 'sale_price', 'cost_price', 'reorder_level', 'track_stock', 'is_active'];

    /** @param  array<int, array<string, mixed>>  $operations
     *  @return array<int, array<string, mixed>> */
    public static function push(AppDevice $device, array $operations): array
    {
        $answers = [];
        foreach (array_slice($operations, 0, 200) as $op) {
            $answers[] = self::one($device, is_array($op) ? $op : []);
        }

        return $answers;
    }

    private static function one(AppDevice $device, array $op): array
    {
        $uuid = (string) ($op['id'] ?? '');
        $type = (string) ($op['type'] ?? '');
        if (! preg_match('/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i', $uuid)) {
            return ['id' => $uuid, 'status' => 'error', 'message' => 'An operation needs a uuid as its id.'];
        }
        $old = AppOperation::where('uuid', $uuid)->first();
        if ($old && $old->status !== 'error') {
            return $old->answer() + ['repeated' => true];
        }
        if (! in_array($type, self::TYPES, true)) {
            return self::save($device, $uuid, $type, 'error', null, null, null, 'Unknown kind of operation.', $old);
        }
        $data = is_array($op['data'] ?? null) ? $op['data'] : [];

        try {
            [$status, $subjectType, $subjectId, $number, $message] = DB::transaction(fn () => self::apply($device, $uuid, $type, $data));
        } catch (ValidationException $e) {
            return self::save($device, $uuid, $type, 'error', null, null, null, implode(' ', $e->validator->errors()->all()), $old);
        } catch (UserError $e) {
            return self::save($device, $uuid, $type, 'error', null, null, null, $e->getMessage(), $old);
        } catch (\Illuminate\Auth\Access\AuthorizationException) {
            return self::save($device, $uuid, $type, 'error', null, null, null, __('You may not do this.'), $old);
        } catch (\Illuminate\Database\Eloquent\ModelNotFoundException) {
            return self::save($device, $uuid, $type, 'error', null, null, null, __('It was not found. It may have been removed.'), $old);
        }

        return self::save($device, $uuid, $type, $status, $subjectType, $subjectId, $number, $message, $old);
    }

    private static function save(AppDevice $device, string $uuid, string $type, string $status, ?string $subjectType, ?int $subjectId, ?string $number, ?string $message, ?AppOperation $old): array
    {
        $values = ['app_device_id' => $device->id, 'user_id' => $device->user_id, 'type' => mb_substr($type, 0, 30) ?: '?', 'status' => $status,
            'subject_type' => $subjectType, 'subject_id' => $subjectId, 'number' => $number, 'message' => $message !== null ? mb_substr($message, 0, 1000) : null];
        $row = $old ? tap($old)->update($values) : AppOperation::create(['uuid' => $uuid] + $values);

        return $row->answer();
    }

    /** @return array{0: string, 1: ?string, 2: ?int, 3: ?string, 4: ?string} status, subject, server id, number, message */
    private static function apply(AppDevice $device, string $uuid, string $type, array $d): array
    {
        $user = $device->user;
        $date = self::date($d['date'] ?? null);
        $note = isset($d['note']) ? mb_substr((string) $d['note'], 0, 500) : null;

        switch ($type) {
            case 'party.save':
                return self::party($device, $uuid, $d);
            case 'item.save':
                return self::item($device, $uuid, $d);

            case 'money_in':
            case 'money_out':
                self::may('transactions.manage');
                $party = self::partyRef($d['party'] ?? null);
                $money = self::money($d['money'] ?? null);
                $amount = self::amount($d['amount'] ?? null);
                $voucher = $type === 'money_in'
                    ? Vouchers::moneyIn($party, $money, $date, $amount, self::optionalDate($d['due'] ?? null), $note)
                    : Vouchers::moneyOut($party, $money, $date, $amount, $note);

                return self::paper($voucher, $uuid);

            case 'transfer':
                self::may('transactions.manage');
                $voucher = Vouchers::transfer(self::money($d['from'] ?? null), self::money($d['to'] ?? null), $date, self::amount($d['amount'] ?? null), Num::money($d['fee'] ?? 0), $note);

                return self::paper($voucher, $uuid);

            case 'exchange':
                self::may('transactions.manage');
                $voucher = Vouchers::exchange(self::money($d['from'] ?? null), self::money($d['to'] ?? null), $date, self::amount($d['given'] ?? null), self::amount($d['received'] ?? null), $note);

                return self::paper($voucher, $uuid);

            case 'income':
                self::may('transactions.manage');
                $category = AccountCategory::where('nature', 'income')->findOrFail((int) ($d['category'] ?? 0));
                $voucher = Vouchers::income($category, self::money($d['money'] ?? null), $date, self::amount($d['amount'] ?? null), $note);

                return self::paper($voucher, $uuid);

            case 'expense':
                self::may('expenses.manage');
                $category = AccountCategory::where('nature', 'expense')->findOrFail((int) ($d['category'] ?? 0));
                $expense = ExpenseService::record(current_branch(), $category, $date, self::amount($d['amount'] ?? null), self::money($d['money'] ?? null), $note);

                return ['done', 'expense', $expense->id, null, null];

            case 'sale':
            case 'purchase':
            case 'sale_return':
            case 'purchase_return':
                self::may('transactions.manage');
                if (Billing::plan(tenant()) !== 'pro') {
                    throw new UserError(__('Sales and purchases belong to the Pro plan.'));
                }
                $party = filled($d['party'] ?? null) ? self::partyRef($d['party']) : Trade::walkIn();
                $currency = Currency::where('is_active', true)->findOrFail((int) ($d['currency'] ?? 0));
                $lines = [];
                foreach ((array) ($d['lines'] ?? []) as $line) {
                    $lines[] = ['item_id' => self::itemRef($line['item'] ?? null)->id, 'qty' => (string) ($line['qty'] ?? 0), 'price' => (string) ($line['price'] ?? 0), 'description' => isset($line['description']) ? mb_substr((string) $line['description'], 0, 255) : null];
                }
                $paid = Num::money($d['paid'] ?? 0);
                $money = Num::isPositive($paid) ? self::money($d['money'] ?? null) : null;
                $warehouse = filled($d['warehouse'] ?? null) ? Warehouse::where('branch_id', current_branch()->id)->findOrFail((int) $d['warehouse']) : null;
                $invoice = Trade::record($type, $party, $currency, $date, $lines, Num::money($d['discount'] ?? 0), $paid, $money, self::optionalDate($d['due'] ?? null), $note, [], $warehouse);

                return ['done', 'invoice', $invoice->id, $invoice->number, null];

            // a sale at the till of the apps: paid from one or more boxes, in any currency, the rest on the account
            case 'pos_sale':
                self::may('transactions.manage');
                if (Billing::plan(tenant()) !== 'pro') {
                    throw new UserError(__('Sales and purchases belong to the Pro plan.'));
                }
                $party = filled($d['party'] ?? null) ? self::partyRef($d['party']) : null;
                $currency = Currency::where('is_active', true)->findOrFail((int) ($d['currency'] ?? 0));
                $lines = [];
                foreach ((array) ($d['lines'] ?? []) as $line) {
                    $lines[] = ['item_id' => self::itemRef($line['item'] ?? null)->id, 'qty' => (string) ($line['qty'] ?? 0), 'price' => (string) ($line['price'] ?? 0)];
                }
                if (! $lines) {
                    throw new UserError(__('Add at least one line.'));
                }
                $payments = [];
                foreach ((array) ($d['payments'] ?? []) as $pay) {
                    $payments[] = ['account' => self::money($pay['money'] ?? null), 'amount' => Num::money($pay['amount'] ?? 0)];
                }
                $warehouse = filled($d['warehouse'] ?? null) ? Warehouse::where('branch_id', current_branch()->id)->findOrFail((int) $d['warehouse']) : null;
                $invoice = \App\Services\Pos::sell($party, $currency, $lines, Num::money($d['discount'] ?? 0), $payments, $date, $note, $warehouse);

                return ['done', 'invoice', $invoice->id, $invoice->number, null];

            case 'cancel':
                return self::cancel($d);

            case 'rate':
                self::may('days.manage');
                $currency = Currency::where('is_active', true)->where('is_base', false)->findOrFail((int) ($d['currency'] ?? 0));
                $rate = Rates::set(current_branch(), $currency, self::amount($d['rate'] ?? null));

                return ['done', 'rate', $rate->id, null, null];
        }

        throw new UserError('Unknown kind of operation.');
    }

    private static function paper(Voucher $voucher, string $uuid): array
    {
        $voucher->forceFill(['reference' => 'app:'.$uuid])->saveQuietly();

        return ['done', 'voucher', $voucher->id, $voucher->number, null];
    }

    private static function cancel(array $d): array
    {
        $reason = mb_substr((string) ($d['reason'] ?? ''), 0, 255) ?: null;
        [$subject, $id] = self::subjectRef($d['paper'] ?? null);
        switch ($subject) {
            case 'voucher':
                self::may('transactions.manage');
                $voucher = Voucher::where('branch_id', current_branch()->id)->findOrFail($id);
                if (! $voucher->cancelled_at) {
                    Vouchers::cancel($voucher, $reason);
                }

                return ['done', 'voucher', $voucher->id, $voucher->number, null];
            case 'invoice':
                self::may('transactions.manage');
                $invoice = Invoice::where('branch_id', current_branch()->id)->findOrFail($id);
                if (! $invoice->cancelled_at) {
                    Trade::cancel($invoice, $reason);
                }

                return ['done', 'invoice', $invoice->id, $invoice->number, null];
            case 'expense':
                self::may('expenses.manage');
                $expense = Expense::where('branch_id', current_branch()->id)->findOrFail($id);
                if (! $expense->cancelled_at) {
                    ExpenseService::cancel($expense, $reason);
                }

                return ['done', 'expense', $expense->id, null, null];
        }

        throw new UserError(__('Choose what to cancel.'));
    }

    /** A new customer or supplier, or a change to one. */
    private static function party(AppDevice $device, string $uuid, array $d): array
    {
        $after = (array) ($d['after'] ?? $d);
        $after = array_intersect_key($after, array_flip(self::PARTY_FIELDS));
        if (array_key_exists('group', $after)) {
            $group = AccountGroup::active()->where(fn ($q) => $q->where('id', (int) $after['group'])->orWhere('key', (string) $after['group']))->first();
            if (! $group) {
                throw new UserError(__('Choose a group.'));
            }
            $after['group'] = $group->id;
        }
        Validator::make($after, ['name' => ['sometimes', 'required', 'string', 'max:150'], 'phone' => ['nullable', 'string', 'max:50'], 'address' => ['nullable', 'string', 'max:255'],
            'notes' => ['nullable', 'string', 'max:2000'], 'credit_limit' => ['nullable', 'numeric', 'gte:0'], 'is_active' => ['sometimes', 'boolean']])->validate();

        if (! filled($d['party'] ?? null)) {
            $group = AccountGroup::find($after['group'] ?? 0) ?? AccountGroup::active()->where('type', AccountGroup::PARTY)->orderBy('sort')->orderBy('id')->first();
            self::mayGroup($group);
            if (! filled($after['name'] ?? null)) {
                throw new UserError(__('Write the name.'));
            }
            $party = Party::create(['account_group_id' => $group->id, 'name' => $after['name'], 'phone' => $after['phone'] ?? null, 'address' => $after['address'] ?? null,
                'notes' => $after['notes'] ?? null, 'credit_limit' => filled($after['credit_limit'] ?? null) ? Num::money($after['credit_limit']) : null]);
            if ($group->isMoney()) {
                Accounts::ensureCash(current_branch());
            }

            return ['done', 'party', $party->id, null, null];
        }

        $party = self::partyRef($d['party'], true);
        self::mayGroup($party->group);
        $current = ['name' => $party->name, 'phone' => $party->phone, 'address' => $party->address, 'notes' => $party->notes,
            'credit_limit' => $party->credit_limit !== null ? Num::money($party->credit_limit) : null, 'group' => $party->account_group_id, 'is_active' => (bool) $party->is_active];
        [$apply, $clash] = self::merge($current, (array) ($d['before'] ?? []), $after, ['credit_limit']);
        if (isset($apply['group'])) {
            $apply['account_group_id'] = $apply['group'];
            unset($apply['group']);
        }
        if ($apply) {
            $party->update($apply);
        }

        return self::conflictOr($device, $uuid, 'party', $party->id, $clash, $party->name);
    }

    /** A new item, or a change to one (the Pro plan). */
    private static function item(AppDevice $device, string $uuid, array $d): array
    {
        self::may('transactions.manage');
        if (Billing::plan(tenant()) !== 'pro') {
            throw new UserError(__('Sales and purchases belong to the Pro plan.'));
        }
        $after = array_intersect_key((array) ($d['after'] ?? $d), array_flip(self::ITEM_FIELDS));
        $existing = filled($d['item'] ?? null) ? self::itemRef($d['item'], true) : null;
        Validator::make($after, ['name' => ['sometimes', 'required', 'string', 'max:150'],
            'code' => ['nullable', 'string', 'max:60', \Illuminate\Validation\Rule::unique('items', 'code')->ignore($existing?->id)],
            'unit' => ['sometimes', 'required', 'string', 'max:30', \Illuminate\Validation\Rule::exists('units', 'name')],
            'sale_price' => ['sometimes', 'numeric', 'min:0'], 'cost_price' => ['sometimes', 'numeric', 'min:0'], 'reorder_level' => ['nullable', 'numeric', 'min:0'],
            'track_stock' => ['sometimes', 'boolean'], 'is_active' => ['sometimes', 'boolean']])->validate();

        if (! $existing) {
            if (! filled($after['name'] ?? null)) {
                throw new UserError(__('Write the name.'));
            }
            $item = Item::create(['name' => $after['name'], 'code' => $after['code'] ?? null, 'unit' => $after['unit'] ?? 'pcs', 'sale_price' => Num::money($after['sale_price'] ?? 0),
                'cost_price' => Num::money($after['cost_price'] ?? 0), 'reorder_level' => $after['reorder_level'] ?? null, 'track_stock' => (bool) ($after['track_stock'] ?? true), 'is_active' => true]);

            return ['done', 'item', $item->id, null, null];
        }

        $current = ['name' => $existing->name, 'code' => $existing->code, 'unit' => $existing->unit, 'sale_price' => Num::money($existing->sale_price), 'cost_price' => Num::money($existing->cost_price),
            'reorder_level' => $existing->reorder_level !== null ? Num::round($existing->reorder_level, 3) : null, 'track_stock' => (bool) $existing->track_stock, 'is_active' => (bool) $existing->is_active];
        [$apply, $clash] = self::merge($current, (array) ($d['before'] ?? []), $after, ['sale_price', 'cost_price', 'reorder_level']);
        if ($apply) {
            $existing->update($apply);
        }

        return self::conflictOr($device, $uuid, 'item', $existing->id, $clash, $existing->name);
    }

    /**
     * @param  array<string, mixed>  $current  as the books hold it now
     * @param  array<string, mixed>  $before  as the device saw it
     * @param  array<string, mixed>  $after  as the device wants it
     * @return array{0: array<string, mixed>, 1: array<string, array{server: mixed, device: mixed}>}
     */
    private static function merge(array $current, array $before, array $after, array $numbers): array
    {
        $same = function (string $field, mixed $a, mixed $b) use ($numbers): bool {
            if ($a === null || $a === '' || $b === null || $b === '') {
                return ($a === null || $a === '') && ($b === null || $b === '');
            }
            if (in_array($field, $numbers, true)) {
                return Num::cmp((string) $a, (string) $b) === 0;
            }
            if (is_bool($a) || is_bool($b)) {
                return (bool) $a === (bool) $b;
            }

            return trim((string) $a) === trim((string) $b);
        };
        $apply = [];
        $clash = [];
        foreach ($after as $field => $value) {
            if (! array_key_exists($field, $current)) {
                continue;
            }
            $was = array_key_exists($field, $before) ? $before[$field] : $current[$field];
            if ($same($field, $value, $current[$field])) {
                continue;                                   // already so
            }
            if ($same($field, $was, $current[$field])) {
                $apply[$field] = $value === '' ? null : $value;   // nobody else touched it
            } elseif (! $same($field, $value, $was)) {
                $clash[$field] = ['server' => $current[$field], 'device' => $value];
            }
        }

        return [$apply, $clash];
    }

    private static function conflictOr(AppDevice $device, string $uuid, string $type, int $id, array $clash, string $name): array
    {
        if (! $clash) {
            return ['done', $type, $id, null, null];
        }
        $conflict = AppConflict::create(['app_device_id' => $device->id, 'user_id' => $device->user_id, 'operation_uuid' => $uuid, 'subject_type' => $type, 'subject_id' => $id, 'fields' => $clash]);
        $text = __('Two changes to :name met: both are kept until you choose.', ['name' => $name]);
        foreach (User::role(User::ADMIN_ROLE)->where('is_active', true)->pluck('id') as $owner) {
            Notice::send((int) $owner, $text, $device->user?->name, route('sync-conflicts.index', [], false));
        }

        return ['conflict', $type, $id, null, $text.' #'.$conflict->id];
    }

    /** Settle a conflict: "device" writes the device's version, "server" keeps what the books hold. */
    public static function resolve(AppConflict $conflict, string $choice, User $by): void
    {
        if ($conflict->resolved_at) {
            return;
        }
        DB::transaction(function () use ($conflict, $choice, $by) {
            if ($choice === 'device' && ($subject = $conflict->subject())) {
                $values = [];
                foreach ($conflict->fields as $field => $pair) {
                    $values[$field === 'group' ? 'account_group_id' : $field] = $pair['device'];
                }
                $subject->update($values);
            }
            $conflict->update(['resolution' => $choice === 'device' ? 'device' : 'server', 'resolved_by' => $by->id, 'resolved_at' => now()]);
        });
    }

    // ---------------------------------------------------------------- references

    private static function partyRef(mixed $ref, bool $inactiveToo = false): Party
    {
        [, $id] = self::subjectRef($ref, 'party');
        $party = Party::with('group')->findOrFail($id);
        if (! $inactiveToo && ! $party->is_active) {
            throw new UserError(__(':name is switched off.', ['name' => $party->name]));
        }

        return $party;
    }

    private static function itemRef(mixed $ref, bool $inactiveToo = false): Item
    {
        [, $id] = self::subjectRef($ref, 'item');

        return Item::findOrFail($id);
    }

    /**
     * {"id": 12, "type": "voucher"} or {"op": "<uuid>"}; an operation that failed makes the one that leans on it fail too.
     *
     * @return array{0: string, 1: int}
     */
    private static function subjectRef(mixed $ref, ?string $expect = null): array
    {
        if (is_numeric($ref)) {
            return [(string) $expect, (int) $ref];
        }
        if (! is_array($ref)) {
            throw new UserError(__('Choose an account.'));
        }
        if (filled($ref['op'] ?? null)) {
            $op = AppOperation::where('uuid', (string) $ref['op'])->first();
            if (! $op || ! $op->subject_id) {
                throw new UserError(__('This leans on an earlier record that was not saved.'));
            }

            return [(string) $op->subject_type, (int) $op->subject_id];
        }

        return [(string) ($ref['type'] ?? $expect), (int) ($ref['id'] ?? 0)];
    }

    /** A money account of the branch: a box, a bank or a saraf in one currency. */
    private static function money(mixed $id): Account
    {
        $account = Account::with(['currency', 'category'])->where('branch_id', current_branch()->id)->whereIn('account_category_id', AccountCategory::moneyIds())->find((int) $id);
        if (! $account || ! $account->is_active) {
            throw new UserError(__('Choose a cash box, a bank or a saraf of this branch.'));
        }

        return $account;
    }

    private static function amount(mixed $value): string
    {
        if (! is_numeric($value) || ! Num::isPositive((string) $value) || Num::cmp((string) $value, '999999999999') === 1) {
            throw new UserError(__('app.errors.negative_amount'));
        }

        return (string) $value;
    }

    /** The day the paper was written on the device; the future is not accepted. */
    private static function date(mixed $value): string
    {
        $date = self::optionalDate($value) ?? today_iso();
        if ($date > today_iso()) {
            throw new UserError(__('The date cannot be in the future.'));
        }

        return $date;
    }

    private static function optionalDate(mixed $value): ?string
    {
        if (! filled($value)) {
            return null;
        }
        if (! is_string($value) || ! preg_match('/^\d{4}-\d{2}-\d{2}$/', $value) || ! strtotime($value)) {
            throw new UserError(__('The date is not right.'));
        }

        return $value;
    }

    private static function may(string $ability): void
    {
        if (! auth()->user()?->can($ability)) {
            throw new \Illuminate\Auth\Access\AuthorizationException;
        }
    }

    private static function mayGroup(?AccountGroup $group): void
    {
        $user = auth()->user();
        if (! $group || ! $user || ! ($user->can('accounts.manage') || $user->can('group-'.$group->key.'.manage'))) {
            throw new \Illuminate\Auth\Access\AuthorizationException;
        }
    }
}
