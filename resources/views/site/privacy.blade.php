{{-- The privacy policy of Kasib, the website and the apps (Google Play and the Microsoft Store ask for it), in the three languages. --}}
@php
    $email = $company['company_email'] ?: 'info@fida.af';
    $texts = [
        'en' => [
            'title' => 'Privacy policy',
            'updated' => 'Last updated: 6 December 2026',
            'intro' => 'Kasib is an accounting system for businesses, made by Fida Technologies (Fida Rahmani Technology Services). This page explains what information Kasib keeps, why, and what you can ask of us. It covers the website kasib.af, the address of every business on it, and the Kasib apps for Android and Windows.',
            'sections' => [
                ['What we keep', [
                    'The details of a business when it registers: the name of the business, the name, phone number and email of its owner, and the address chosen for it.',
                    'The users of each business: name, email, phone if given, role, language, and the password in a form that cannot be read back.',
                    'What each business records in Kasib: customers, suppliers, items, sales, purchases, payments, expenses, attachments and reports. This belongs to the business; we keep it only to run the system for it.',
                    'Security records: when and from which internet address and device a user signed in, the sessions that are open, and a log of important changes in the business.',
                    'Payments for the subscription of a business, and the receipts it sends us.',
                ]],
                ['What we do not do', [
                    'We do not sell or rent information to anybody, and we show no advertising.',
                    'The apps have no tracking or advertising tools. They only open your business on kasib.af; files are uploaded or downloaded only when you choose to.',
                    'We do not look into the records of a business except to help it when it asks us, or when the law requires it.',
                ]],
                ['How we use it', [
                    'To run Kasib for your business: signing in, keeping your records, making reports, sending the messages and emails you set up.',
                    'To keep accounts safe: two-step sign-in, sign-in history, warnings about unusual activity.',
                    'To handle the subscription and to answer your questions.',
                ]],
                ['Where it is kept and who sees it', [
                    'Every business has its own database on our servers, reached only over an encrypted (HTTPS) connection, and backed up regularly.',
                    'Inside a business, the owner decides which user sees what, through roles and permissions.',
                    'Our hosting provider keeps the servers. We share information with nobody else, unless the law requires it.',
                ]],
                ['How long', [
                    'We keep the records of a business while it uses Kasib. When a business stops, we keep them for 90 days so that it can come back or take a backup, and then delete them, except what the law asks us to keep longer.',
                ]],
                ['Your choices', [
                    'The owner of a business can download a backup of all its records at any time (Settings, Backup & Restore) and can change or delete users and records.',
                    'Any user can see their sign-in history and close their sessions in My Profile.',
                    'To delete a user account, or a business with all its records, the owner writes to us at '.$email.' from the email of the account. We confirm and delete it within 30 days.',
                ]],
                ['Children', [
                    'Kasib is made for businesses and is not meant for people under 18.',
                ]],
                ['Changes and contact', [
                    'When this policy changes, we update this page and its date. For any question about your information, write to '.$email.'.',
                ]],
            ],
        ],
        'fa' => [
            'title' => 'پالیسی حریم خصوصی',
            'updated' => 'آخرین تغییر: ۱۵ قوس ۱۴۰۵',
            'intro' => 'کاسب یک سیستم حساب‌داری برای کاروبارهاست که توسط فدا تکنالوژی (Fida Rahmani Technology Services) ساخته شده است. این صفحه می‌گوید کاسب چه معلوماتی را نگه می‌دارد، چرا، و شما چه حقی دارید. این پالیسی ویبسایت kasib.af، آدرس هر کاروبار در آن، و اپ‌های کاسب برای اندروید و ویندوز را در بر می‌گیرد.',
            'sections' => [
                ['چه چیزی را نگه می‌داریم', [
                    'معلومات کاروبار هنگام ثبت: نام کاروبار، نام، شماره تلفن و ایمیل مالک، و آدرسی که برایش انتخاب شده است.',
                    'کاربران هر کاروبار: نام، ایمیل، تلفن اگر داده شود، نقش، زبان، و رمز عبور به شکلی که دوباره خوانده نمی‌شود.',
                    'آنچه هر کاروبار در کاسب ثبت می‌کند: مشتریان، تهیه‌کنندگان، اجناس، فروش، خرید، پرداخت‌ها، مصارف، ضمیمه‌ها و گزارش‌ها. این معلومات مال همان کاروبار است و ما فقط برای اجرای سیستم برایش نگه می‌داریم.',
                    'سوابق امنیتی: کاربر چه وقت و از کدام آدرس انترنتی و دستگاه وارد شده، نشست‌های باز، و لیست تغییرات مهم در کاروبار.',
                    'پرداخت‌های اشتراک کاروبار و رسیدهایی که برای ما می‌فرستد.',
                ]],
                ['چه کاری نمی‌کنیم', [
                    'معلومات را به هیچ کسی نمی‌فروشیم یا کرایه نمی‌دهیم و هیچ اعلانی نشان نمی‌دهیم.',
                    'اپ‌ها هیچ ابزار ردیابی یا اعلان ندارند. فقط کاروبار شما را در kasib.af باز می‌کنند؛ فایل‌ها فقط وقتی شما بخواهید بالا یا پایین می‌شوند.',
                    'به سوابق یک کاروبار نگاه نمی‌کنیم، مگر برای کمک وقتی خودش بخواهد، یا وقتی قانون حکم کند.',
                ]],
                ['چگونه از آن استفاده می‌کنیم', [
                    'برای اجرای کاسب برای کاروبار شما: ورود، نگه‌داری سوابق، ساختن گزارش‌ها، فرستادن پیام‌ها و ایمیل‌هایی که تنظیم کرده‌اید.',
                    'برای امن نگه‌داشتن حساب‌ها: ورود دو مرحله‌ای، تاریخچه ورود، هشدار در مورد فعالیت غیرعادی.',
                    'برای رسیدگی به اشتراک و پاسخ به سوالات شما.',
                ]],
                ['کجا نگه داشته می‌شود و چه کسی می‌بیند', [
                    'هر کاروبار دیتابیس جداگانه خود را در سرورهای ما دارد که فقط از راه اتصال رمزگذاری‌شده (HTTPS) به آن دسترسی است و به طور منظم بکاپ گرفته می‌شود.',
                    'در داخل یک کاروبار، مالک از راه نقش‌ها و صلاحیت‌ها تعیین می‌کند که کدام کاربر چه چیزی را ببیند.',
                    'شرکت میزبانی ما سرورها را نگه می‌دارد. معلومات را با هیچ کس دیگری شریک نمی‌کنیم، مگر قانون حکم کند.',
                ]],
                ['تا چه وقت', [
                    'سوابق یک کاروبار را تا وقتی از کاسب استفاده می‌کند نگه می‌داریم. وقتی کاروبار متوقف شود، ۹۰ روز نگه می‌داریم تا بتواند برگردد یا بکاپ بگیرد، و بعد حذف می‌کنیم، مگر آنچه قانون نگه‌داری طولانی‌تر بخواهد.',
                ]],
                ['اختیارات شما', [
                    'مالک کاروبار هر وقت بخواهد می‌تواند بکاپ همه سوابق را دانلود کند (تنظیمات، بکاپ و بازگردانی) و کاربران و سوابق را تغییر دهد یا حذف کند.',
                    'هر کاربر می‌تواند تاریخچه ورود خود را ببیند و نشست‌هایش را در پروفایل من ببندد.',
                    'برای حذف حساب یک کاربر، یا یک کاروبار با همه سوابقش، مالک از ایمیل همان حساب به '.$email.' بنویسد. ما تایید می‌کنیم و در ظرف ۳۰ روز حذف می‌کنیم.',
                ]],
                ['اطفال', [
                    'کاسب برای کاروبارها ساخته شده و برای افراد کمتر از ۱۸ سال نیست.',
                ]],
                ['تغییرات و تماس', [
                    'وقتی این پالیسی تغییر کند، این صفحه و تاریخ آن را تازه می‌کنیم. برای هر سوال در مورد معلومات خود به '.$email.' بنویسید.',
                ]],
            ],
        ],
        'ps' => [
            'title' => 'د محرمیت تګلاره',
            'updated' => 'وروستی بدلون: د ۱۴۰۵ کال د لیندۍ ۱۵مه',
            'intro' => 'کاسب د سوداګریو لپاره د حساب سیستم دی چې فدا ټکنالوژي (Fida Rahmani Technology Services) جوړ کړی. دا پاڼه وايي چې کاسب کوم معلومات ساتي، ولې یې ساتي، او تاسو کوم حق لرئ. دا تګلاره kasib.af ویبپاڼه، په هغې کې د هرې سوداګرۍ پته، او د اندروید او وینډوز لپاره د کاسب اپونه رانغاړي.',
            'sections' => [
                ['څه ساتو', [
                    'د سوداګرۍ معلومات د ثبت پر وخت: د سوداګرۍ نوم، د مالک نوم، د تلیفون شمېره او برېښنالیک، او هغه پته چې ورته غوره شوې.',
                    'د هرې سوداګرۍ کاروونکي: نوم، برېښنالیک، تلیفون که ورکړل شي، رول، ژبه، او پټنوم په داسې بڼه چې بیا نه لوستل کېږي.',
                    'هغه څه چې هره سوداګري په کاسب کې ثبتوي: پیرودونکي، برابروونکي، جنسونه، پلور، پېر، ورکړې، لګښتونه، ضمیمې او راپورونه. دا د هماغې سوداګرۍ دي او موږ یې یوازې د سیستم چلولو لپاره ساتو.',
                    'امنیتي سوابق: کاروونکی کله او له کومې انټرنیټي پتې او وسیلې ننوتی، پرانیستې ناستې، او په سوداګرۍ کې د مهمو بدلونونو لړلیک.',
                    'د سوداګرۍ د ګډون ورکړې او هغه رسیدونه چې موږ ته یې لېږي.',
                ]],
                ['څه نه کوو', [
                    'معلومات هېچا ته نه پلورو او نه یې په کرایه ورکوو، او هېڅ اعلان نه ښیو.',
                    'اپونه د تعقیب یا اعلان هېڅ وسیله نه لري. یوازې ستاسو سوداګري په kasib.af کې پرانیزي؛ فایلونه یوازې هغه وخت پورته یا ښکته کېږي چې تاسو یې وغواړئ.',
                    'د یوې سوداګرۍ سوابقو ته نه ګورو، مګر د مرستې لپاره کله چې پخپله یې وغواړي، یا کله چې قانون حکم وکړي.',
                ]],
                ['څنګه یې کاروو', [
                    'ستاسو د سوداګرۍ لپاره د کاسب چلولو ته: ننوتل، د سوابقو ساتل، د راپورونو جوړول، د هغو پیغامونو او برېښنالیکونو لېږل چې تاسو برابر کړي.',
                    'د حسابونو د خوندي ساتلو لپاره: دوه پړاوه ننوتل، د ننوتو تاریخچه، د غیر عادي فعالیت خبرتیا.',
                    'د ګډون د چارو او ستاسو د پوښتنو د ځوابولو لپاره.',
                ]],
                ['چېرې ساتل کېږي او څوک یې ګوري', [
                    'هره سوداګري په زموږ سرورونو کې خپل جلا ډیټابیس لري چې یوازې د کوډ شوي (HTTPS) اړیکې له لارې ورته لاسرسی کېږي او په منظم ډول یې بیک اپ اخیستل کېږي.',
                    'د یوې سوداګرۍ دننه، مالک د رولونو او اجازو له لارې ټاکي چې کوم کاروونکی څه وویني.',
                    'زموږ د کوربه توب شرکت سرورونه ساتي. معلومات له بل هېچا سره نه شریکوو، مګر دا چې قانون حکم وکړي.',
                ]],
                ['تر کله', [
                    'د یوې سوداګرۍ سوابق تر هغه وخته ساتو چې کاسب کاروي. کله چې سوداګري ودرېږي، ۹۰ ورځې یې ساتو چې بېرته راشي یا بیک اپ واخلي، بیا یې ړنګوو، مګر هغه څه چې قانون یې اوږده ساتنه غواړي.',
                ]],
                ['ستاسو اختیارونه', [
                    'د سوداګرۍ مالک هر وخت کولی شي د ټولو سوابقو بیک اپ ښکته کړي (امستنې، بیک اپ او بېرته راګرځول) او کاروونکي او سوابق بدل یا ړنګ کړي.',
                    'هر کاروونکی کولی شي د خپلو ننوتو تاریخچه وویني او خپلې ناستې په زما پروفایل کې وتړي.',
                    'د یوه کاروونکي د حساب، یا د یوې سوداګرۍ د ټولو سوابقو سره د ړنګولو لپاره، مالک دې د هماغه حساب له برېښنالیک څخه '.$email.' ته ولیکي. موږ یې تاییدوو او په ۳۰ ورځو کې یې ړنګوو.',
                ]],
                ['ماشومان', [
                    'کاسب د سوداګریو لپاره جوړ شوی او له ۱۸ کلونو کم عمر کسانو لپاره نه دی.',
                ]],
                ['بدلونونه او اړیکه', [
                    'کله چې دا تګلاره بدله شي، دا پاڼه او نېټه یې تازه کوو. د خپلو معلوماتو په اړه د هرې پوښتنې لپاره '.$email.' ته ولیکئ.',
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
        @foreach ($t['sections'] as $i => [$heading, $points])
            <h2 @if ($i === 5) id="delete" @endif>{{ $heading }}</h2>
            <ul>
                @foreach ($points as $point)<li>{{ $point }}</li>@endforeach
            </ul>
        @endforeach
        <p class="mt-4"><strong>{{ $company['company_name'] }}</strong>@if ($company['company_phone']) · <span dir="ltr">{{ $company['company_phone'] }}</span>@endif · <a href="mailto:{{ $email }}">{{ $email }}</a></p>
    </div>
</section>
@endsection
