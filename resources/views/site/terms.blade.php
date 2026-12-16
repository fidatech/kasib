{{-- The terms of service of Kasib, the website and the apps (Google Play shows the link), in the three languages. --}}
@php
    $email = $company['company_email'] ?: 'info@fida.af';
    $texts = [
        'en' => [
            'title' => 'Terms of service',
            'updated' => 'Last updated: 6 December 2026',
            'intro' => 'These terms apply when a business uses Kasib, the accounting system of Fida Technologies (Fida Rahmani Technology Services), on kasib.af or through the Kasib apps for Android and Windows. By registering a business or signing in, you accept them.',
            'sections' => [
                ['The service', [
                    'Kasib keeps the accounts of a business: sales, purchases, stock, money, expenses and reports. Each business has its own address on kasib.af and its own database.',
                    'We keep improving Kasib and may add, change or remove features. Important changes are announced in the system.',
                ]],
                ['Accounts and users', [
                    'The person who registers a business is its owner and is responsible for its users, their roles and what they do in the system.',
                    'Keep passwords secret, use two-step sign-in where you can, and tell us at once if you think an account was misused.',
                    'Users must be at least 18 years old and act for a real business.',
                ]],
                ['Subscription and payment', [
                    'A new business may get a free trial. After it, the business keeps using Kasib by paying the subscription of its plan, shown on kasib.af.',
                    'The owner renews the subscription with Fida Technologies. The apps themselves are free to download.',
                    'If a subscription is not renewed, the business is paused: its records are kept but cannot be changed. After 90 days unpaid, the records may be deleted, as the privacy policy explains.',
                    'Payments are not refunded for a period that has started, unless the law requires it.',
                ]],
                ['Your records', [
                    'The records a business enters belong to that business. We use them only to run Kasib for it, as the privacy policy explains.',
                    'The business is responsible for the accuracy of its records and for its own tax, legal and accounting decisions. Kasib is a tool and does not give financial, tax or legal advice.',
                    'The owner can download a backup at any time and should keep one.',
                ]],
                ['Acceptable use', [
                    'Do not use Kasib for anything unlawful, to record funds or trade that the law forbids, or to harm other people.',
                    'Do not try to reach the data of another business, break the security of the system, or overload it.',
                    'We may suspend a business that breaks these rules, after a warning where possible.',
                ]],
                ['Availability and liability', [
                    'We work to keep Kasib available and safe and back it up regularly, but we cannot promise it will never stop or never have errors.',
                    'As far as the law allows, Fida Technologies is not liable for indirect losses, lost profit or lost data, and our total liability is limited to what the business paid for Kasib in the last 12 months.',
                ]],
                ['Ending', [
                    'The owner can stop using Kasib at any time and ask us to delete the business (see the privacy policy).',
                ]],
                ['Changes and contact', [
                    'When these terms change, we update this page and its date; continuing to use Kasib means accepting the new terms. For any question, write to '.$email.'.',
                ]],
            ],
        ],
        'fa' => [
            'title' => 'شرایط استفاده',
            'updated' => 'آخرین تغییر: ۱۵ قوس ۱۴۰۵',
            'intro' => 'این شرایط زمانی تطبیق می‌شود که یک کاروبار از کاسب، سیستم حساب‌داری فدا تکنالوژی (Fida Rahmani Technology Services)، در kasib.af یا از راه اپ‌های کاسب برای اندروید و ویندوز استفاده می‌کند. با ثبت کاروبار یا ورود به سیستم، شما این شرایط را می‌پذیرید.',
            'sections' => [
                ['خدمت', [
                    'کاسب حساب‌های یک کاروبار را نگه می‌دارد: فروش، خرید، موجودی، پول، مصارف و گزارش‌ها. هر کاروبار آدرس و دیتابیس جداگانه خود را در kasib.af دارد.',
                    'ما کاسب را همیشه بهتر می‌سازیم و ممکن است ویژگی‌هایی را اضافه، تغییر یا حذف کنیم. تغییرات مهم در سیستم اعلان می‌شود.',
                ]],
                ['حساب‌ها و کاربران', [
                    'کسی که کاروبار را ثبت می‌کند مالک آن است و مسئول کاربران، نقش‌های آن‌ها و کارهایی است که در سیستم انجام می‌دهند.',
                    'رمزها را پنهان نگه دارید، تا جای ممکن از ورود دو مرحله‌ای استفاده کنید، و اگر فکر می‌کنید از حسابی سوءاستفاده شده، فوراً به ما خبر دهید.',
                    'کاربران باید حداقل ۱۸ ساله باشند و برای یک کاروبار واقعی کار کنند.',
                ]],
                ['اشتراک و پرداخت', [
                    'یک کاروبار جدید ممکن است دوره آزمایشی رایگان داشته باشد. بعد از آن، کاروبار با پرداخت اشتراک پلان خود که در kasib.af نشان داده شده، از کاسب استفاده می‌کند.',
                    'مالک اشتراک را با فدا تکنالوژی تمدید می‌کند. دانلود خود اپ‌ها رایگان است.',
                    'اگر اشتراک تمدید نشود، کاروبار متوقف می‌شود: سوابق نگه داشته می‌شود اما تغییر داده نمی‌شود. بعد از ۹۰ روز بدون پرداخت، سوابق ممکن است حذف شود، چنانکه در پالیسی حریم خصوصی آمده است.',
                    'پرداخت برای دوره‌ای که شروع شده، پس داده نمی‌شود، مگر قانون آن را بخواهد.',
                ]],
                ['سوابق شما', [
                    'سوابقی که یک کاروبار وارد می‌کند مال همان کاروبار است. ما فقط برای اجرای کاسب برای آن از آن‌ها استفاده می‌کنیم، چنانکه در پالیسی حریم خصوصی آمده است.',
                    'کاروبار مسئول درستی سوابق خود و تصمیم‌های مالیاتی، حقوقی و حساب‌داری خود است. کاسب یک ابزار است و مشوره مالی، مالیاتی یا حقوقی نمی‌دهد.',
                    'مالک هر وقت بخواهد می‌تواند بکاپ دانلود کند و باید یک بکاپ نگه دارد.',
                ]],
                ['استفاده مجاز', [
                    'از کاسب برای کار غیرقانونی، ثبت پول یا تجارتی که قانون منع کرده، یا آسیب رساندن به دیگران استفاده نکنید.',
                    'تلاش نکنید به معلومات کاروبار دیگری دسترسی پیدا کنید، امنیت سیستم را بشکنید یا بر آن فشار بیش از حد وارد کنید.',
                    'ممکن است کاروباری را که این قواعد را بشکند، تا جای ممکن بعد از هشدار، متوقف کنیم.',
                ]],
                ['دسترسی و مسئولیت', [
                    'ما تلاش می‌کنیم کاسب در دسترس و امن باشد و به طور منظم بکاپ می‌گیریم، اما نمی‌توانیم وعده بدهیم که هرگز متوقف نشود یا هیچ اشتباهی نداشته باشد.',
                    'تا جایی که قانون اجازه می‌دهد، فدا تکنالوژی مسئول ضررهای غیرمستقیم، مفاد از دست رفته یا معلومات از دست رفته نیست، و مجموع مسئولیت ما محدود به مبلغی است که کاروبار در ۱۲ ماه گذشته برای کاسب پرداخته است.',
                ]],
                ['پایان', [
                    'مالک هر وقت بخواهد می‌تواند استفاده از کاسب را متوقف کند و از ما بخواهد کاروبار را حذف کنیم (پالیسی حریم خصوصی را ببینید).',
                ]],
                ['تغییرات و تماس', [
                    'وقتی این شرایط تغییر کند، این صفحه و تاریخ آن را تازه می‌کنیم؛ ادامه استفاده از کاسب به معنای پذیرفتن شرایط جدید است. برای هر سوال به '.$email.' بنویسید.',
                ]],
            ],
        ],
        'ps' => [
            'title' => 'د کارونې شرایط',
            'updated' => 'وروستی بدلون: د ۱۴۰۵ کال د لیندۍ ۱۵مه',
            'intro' => 'دا شرایط هغه وخت پلي کېږي چې یوه سوداګري کاسب، د فدا ټکنالوژۍ (Fida Rahmani Technology Services) د حساب سیستم، په kasib.af کې یا د اندروید او وینډوز د کاسب اپونو له لارې کاروي. د سوداګرۍ په ثبتولو یا سیستم ته په ننوتلو، تاسو دا شرایط منئ.',
            'sections' => [
                ['خدمت', [
                    'کاسب د یوې سوداګرۍ حسابونه ساتي: پلور، پېر، موجودي، پیسې، لګښتونه او راپورونه. هره سوداګري په kasib.af کې خپله جلا پته او ډیټابیس لري.',
                    'موږ کاسب تل ښه کوو او کېدای شي ځینې ځانګړنې زیاتې، بدلې یا لرې کړو. مهم بدلونونه په سیستم کې اعلانېږي.',
                ]],
                ['حسابونه او کاروونکي', [
                    'هغه څوک چې سوداګري ثبتوي د هغې مالک دی او د کاروونکو، د هغوی د رولونو او په سیستم کې د هغوی د کارونو مسؤل دی.',
                    'پټنومونه پټ وساتئ، تر وسې دوه پړاوه ننوتل وکاروئ، او که فکر کوئ له کوم حساب څخه ناوړه ګټه اخیستل شوې، سمدلاسه موږ ته خبر راکړئ.',
                    'کاروونکي باید لږ تر لږه ۱۸ کلن وي او د یوې ریښتینې سوداګرۍ لپاره کار وکړي.',
                ]],
                ['ګډون او ورکړه', [
                    'یوه نوې سوداګري کېدای شي وړیا ازمېښتي موده ولري. له هغې وروسته، سوداګري د خپل پلان د ګډون په ورکولو کاسب کاروي، چې په kasib.af کې ښودل شوی.',
                    'مالک ګډون له فدا ټکنالوژۍ سره نوی کوي. د اپونو ښکته کول وړیا دي.',
                    'که ګډون نوی نه شي، سوداګري درېږي: سوابق ساتل کېږي خو بدلېدای نه شي. له ۹۰ ورځو بې ورکړې وروسته، سوابق کېدای شي ړنګ شي، لکه څنګه چې د محرمیت په تګلاره کې راغلي.',
                    'د هغې مودې ورکړه چې پیل شوې بېرته نه ورکول کېږي، مګر دا چې قانون یې وغواړي.',
                ]],
                ['ستاسو سوابق', [
                    'هغه سوابق چې یوه سوداګري یې ثبتوي د هماغې سوداګرۍ دي. موږ یې یوازې د هغې لپاره د کاسب چلولو ته کاروو، لکه څنګه چې د محرمیت په تګلاره کې راغلي.',
                    'سوداګري د خپلو سوابقو د سموالي او د خپلو مالیاتي، حقوقي او حسابي پرېکړو مسؤله ده. کاسب یوه وسیله ده او مالي، مالیاتي یا حقوقي مشوره نه ورکوي.',
                    'مالک هر وخت کولی شي بیک اپ ښکته کړي او باید یو بیک اپ وساتي.',
                ]],
                ['روا کارونه', [
                    'کاسب د ناقانونه کار، د هغو پیسو یا سوداګرۍ د ثبت لپاره چې قانون منع کړې، یا نورو ته د زیان رسولو لپاره مه کاروئ.',
                    'هڅه مه کوئ چې د بلې سوداګرۍ معلوماتو ته لاسرسی ومومئ، د سیستم امنیت مات کړئ یا پرې زیات بار واچوئ.',
                    'کېدای شي هغه سوداګري چې دا قواعد ماتوي، تر وسې د خبرتیا وروسته، ودروو.',
                ]],
                ['لاسرسی او مسؤلیت', [
                    'موږ هڅه کوو چې کاسب د لاسرسي وړ او خوندي وي او په منظم ډول بیک اپ اخلو، خو ژمنه نه شو کولی چې هېڅکله به ونه درېږي یا به هېڅ تېروتنه ونه لري.',
                    'تر هغه ځایه چې قانون اجازه ورکوي، فدا ټکنالوژي د نامستقیمو زیانونو، له لاسه وتلې ګټې یا له لاسه وتلو معلوماتو مسؤله نه ده، او زموږ ټول مسؤلیت هغه اندازې ته محدود دی چې سوداګرۍ په تېرو ۱۲ میاشتو کې د کاسب لپاره ورکړې.',
                ]],
                ['پای', [
                    'مالک هر وخت کولی شي د کاسب کارول ودروي او له موږ وغواړي چې سوداګري ړنګه کړو (د محرمیت تګلاره وګورئ).',
                ]],
                ['بدلونونه او اړیکه', [
                    'کله چې دا شرایط بدل شي، دا پاڼه او نېټه یې تازه کوو؛ د کاسب کارول جاري ساتل د نویو شرایطو منل دي. د هرې پوښتنې لپاره '.$email.' ته ولیکئ.',
                ]],
            ],
        ],
    ];
    $t = $texts[app()->getLocale()] ?? $texts['en'];
@endphp
@extends('layouts.site', ['title' => $t['title'].' · '.config('app.name')])

@section('content')
<section class="site-section">
    <div class="site-wrap site-narrow ks-privacy">
        <h1 class="site-title">{{ $t['title'] }}</h1>
        <p class="text-muted">{{ $t['updated'] }}</p>
        <p class="site-lead">{{ $t['intro'] }}</p>
        @foreach ($t['sections'] as [$heading, $points])
            <h2>{{ $heading }}</h2>
            <ul>
                @foreach ($points as $point)<li>{{ $point }}</li>@endforeach
            </ul>
        @endforeach
        <p class="mt-4"><a href="{{ route('site.privacy') }}">{{ __('Privacy policy') }}</a> · <strong>{{ $company['company_name'] }}</strong> · <a href="mailto:{{ $email }}">{{ $email }}</a></p>
    </div>
</section>
@endsection
