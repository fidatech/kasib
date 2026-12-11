{{-- While the system is being updated (artisan down during a deploy): a calm page in the three languages that tries again by itself, in the browser and in the apps. --}}
<!DOCTYPE html>
<html lang="fa" dir="rtl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="robots" content="noindex, nofollow">
<meta http-equiv="refresh" content="15">
<meta name="theme-color" content="#0f4c3a">
<title>Kasib · کاسب</title>
<style>
    body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#f7f1e3;color:#24322c;font-family:Tahoma,system-ui,-apple-system,'Segoe UI',Roboto,sans-serif}
    main{max-width:420px;margin:24px;padding:34px 28px;background:#fff;border-radius:24px;box-shadow:0 20px 50px rgba(15,76,58,.12);text-align:center}
    .mark{width:64px;height:64px;margin:0 auto 18px;border-radius:18px;background:#0f4c3a;display:grid;place-items:center}
    .spin{width:28px;height:28px;border:4px solid rgba(255,255,255,.25);border-top-color:#f2a516;border-radius:50%;animation:s 1s linear infinite}
    @keyframes s{to{transform:rotate(360deg)}}
    h1{margin:0 0 6px;font-size:21px;color:#0f4c3a}
    p{margin:0 0 16px;line-height:1.8;color:#55635c}
    .en{direction:ltr}
    hr{border:0;border-top:1px solid #eee5d0;margin:16px 0}
    button{min-height:46px;padding:0 26px;border:0;border-radius:14px;background:#0f4c3a;color:#fff;font:inherit;font-weight:700;cursor:pointer}
    @media (prefers-reduced-motion:reduce){.spin{animation:none}}
</style>
</head>
<body>
<main>
    <div class="mark"><div class="spin"></div></div>
    <h1>کاسب در حال تازه شدن است</h1>
    <p>چند لحظه صبر کنید؛ صفحه خودش دوباره باز می‌شود. معلومات شما مصئون است.</p>
    <hr>
    <h1>کاسب تازه کېږي</h1>
    <p>یو څو شېبې صبر وکړئ؛ پاڼه پخپله بیا پرانیستل کېږي. ستاسو معلومات خوندي دي.</p>
    <hr>
    <div class="en">
        <h1>Kasib is being updated</h1>
        <p>Give it a moment; this page opens again by itself. Your records are safe.</p>
    </div>
    <button type="button" onclick="location.reload()">دوباره · بیا · Try again</button>
</main>
</body>
</html>
