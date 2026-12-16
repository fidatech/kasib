<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

/**
 * The pages under Accounts drop the word "Accounts": Cash, Banks, Sarafs. A name the
 * business changed itself is kept; only the old names the system gave are replaced.
 */
return new class extends Migration
{
    private const NAMES = [
        'cash' => [['Cash Accounts', 'حسابات نقدی', 'نغدي حسابونه'], ['Cash', 'نقد', 'نغدې']],
        'bank' => [['Bank Accounts', 'حسابات بانکی', 'بانکي حسابونه'], ['Banks', 'بانک‌ها', 'بانکونه']],
        'saraf' => [['Saraf Accounts', 'حسابات صرافان', 'د صرافانو حسابونه'], ['Sarafs', 'صرافان', 'صرافان']],
    ];

    public function up(): void
    {
        $this->rename(0, 1);
    }

    public function down(): void
    {
        $this->rename(1, 0);
    }

    private function rename(int $from, int $to): void
    {
        foreach (self::NAMES as $key => $names) {
            foreach (['name', 'name_fa', 'name_ps'] as $i => $column) {
                DB::table('account_groups')->where('key', $key)->where($column, $names[$from][$i])->update([$column => $names[$to][$i]]);
            }
        }
    }
};
