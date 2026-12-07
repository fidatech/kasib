<?php

namespace App\Http\Controllers\Api;

use App\Http\Controllers\Controller;
use App\Services\AppPages;
use App\Support\Menu;
use Illuminate\Foundation\Http\Middleware\PreventRequestForgery;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Str;
use Symfony\Component\HttpFoundation\BinaryFileResponse;
use Symfony\Component\HttpFoundation\Response;
use Symfony\Component\HttpFoundation\StreamedResponse;

/**
 * The pages of the website for the apps. The menu comes as the sidebar has it, for this user and plan;
 * a page is opened as the user of the device and handed back as plain parts (see AppPages), so the
 * Windows program shows every page of the website, with the same names, drawn with its own controls.
 */
class AppPageController extends Controller
{
    /** what the apps never open through here: their own doors, signing out, the website of Kasib */
    private const CLOSED = ['#^/api(/|$)#', '#^/logout#', '#^/two-step#', '#^/login#', '#^/admin#', '#^/sessions/apps#'];

    public function menu(Request $request): JsonResponse
    {
        $user = $request->user();
        $entry = fn (array $item) => ['label' => __($item['label']), 'icon' => $item['icon'] ?? null, 'url' => $this->local(Menu::url($item)), 'external' => isset($item['url'])];
        $menu = [];
        foreach (Menu::for($user) as $item) {
            if (isset($item['heading'])) {
                $menu[] = ['heading' => __($item['heading'])];
            } elseif (isset($item['children'])) {
                $menu[] = ['label' => __($item['label']), 'icon' => $item['icon'] ?? null, 'children' => array_map($entry, $item['children'])];
            } else {
                $menu[] = $entry($item);
            }
        }
        $bar = array_map($entry, Menu::bar($user));

        return response()->json(['menu' => $menu, 'bar' => $bar, 'locale' => app()->getLocale()]);
    }

    public function page(Request $request): JsonResponse
    {
        $data = $request->validate([
            'path' => ['required', 'string', 'max:2000', 'starts_with:/'],
            'method' => ['nullable', 'in:GET,POST,PUT,PATCH,DELETE'],
            'fields' => ['nullable', 'array'],
            'body' => ['nullable', 'string', 'max:2000000'],
            'files' => ['nullable', 'array'],
            'from' => ['nullable', 'string', 'max:2000', 'starts_with:/'],
        ]);
        $path = $data['path'];
        foreach (self::CLOSED as $closed) {
            if (preg_match($closed, $path)) {
                return response()->json(['message' => __('This page is opened on the website.')], 403);
            }
        }
        $method = $data['method'] ?? 'GET';
        $fields = $data['fields'] ?? [];
        // a form as a browser sends it ("a=1&lines[0][qty]=2"): lists and lines keep their shape
        if (isset($data['body'])) {
            parse_str($data['body'], $parsed);
            $fields = $parsed + $fields;
        }
        // pictures and files of a form come as base64: {name: {name, data}}
        $files = [];
        foreach ($data['files'] ?? [] as $name => $file) {
            if (is_array($file) && isset($file['data'], $file['name'])) {
                $tmp = tempnam(sys_get_temp_dir(), 'kapp');
                file_put_contents($tmp, base64_decode((string) $file['data']));
                $files[$name] = new UploadedFile($tmp, basename((string) $file['name']), null, null, true);
            }
        }

        $cookies = [];
        $response = $this->open($request, $path, $method, $fields, $files, $cookies, $data['from'] ?? null);
        // a saved form goes on to the page it leads to, as a browser would
        for ($hops = 0; $response->isRedirection() && $hops < 4; $hops++) {
            $to = $this->local((string) $response->headers->get('Location'));
            if (! str_starts_with($to, '/')) {
                return response()->json(['kind' => 'away', 'url' => $to]);
            }
            foreach (self::CLOSED as $closed) {
                if (preg_match($closed, $to)) {
                    return response()->json(['kind' => 'away', 'url' => $to]);
                }
            }
            $path = $to;
            $response = $this->open($request, $path, 'GET', [], [], $cookies);
        }

        return $this->answer($request, $response, $path);
    }

    private function open(Request $outer, string $path, string $method, array $fields, array $files, array &$cookies, ?string $from = null): Response
    {
        $server = ['HTTP_HOST' => $outer->getHttpHost(), 'HTTPS' => $outer->isSecure() ? 'on' : 'off', 'REMOTE_ADDR' => $outer->ip(),
            'HTTP_ACCEPT' => 'text/html', 'HTTP_USER_AGENT' => 'KasibApp/'.$outer->userAgent(), 'HTTP_X_KASIB_APP' => '1', 'HTTP_X_KASIB_LANG' => app()->getLocale(),
            'HTTP_ACCEPT_LANGUAGE' => $outer->header('Accept-Language', ''), 'HTTP_REFERER' => $outer->getSchemeAndHttpHost().($from ?? $path)];
        $real = in_array($method, ['PUT', 'PATCH', 'DELETE'], true) ? 'POST' : $method;
        if ($real !== $method) {
            $fields['_method'] = $method;
        }
        $inner = Request::create($path, $real, $fields, $cookies, $files, $server);
        $inner->setUserResolver($outer->getUserResolver());

        // the device has already shown its key: the form needs no token of a browser
        $app = app();
        $app->instance(PreventRequestForgery::class, new class($app, $app['encrypter']) extends PreventRequestForgery
        {
            public function handle($request, \Closure $next)
            {
                return $next($request);
            }
        });
        try {
            $response = $app->handle($inner);
        } finally {
            $app->forgetInstance(PreventRequestForgery::class);
        }
        foreach ($response->headers->getCookies() as $cookie) {
            $cookies[$cookie->getName()] = $cookie->getValue();
        }

        return $response;
    }

    private function answer(Request $request, Response $response, string $path): JsonResponse
    {
        $type = (string) $response->headers->get('Content-Type');
        $disposition = (string) $response->headers->get('Content-Disposition');
        if ($response instanceof BinaryFileResponse || $response instanceof StreamedResponse || str_contains($disposition, 'attachment') || ! str_contains($type, 'html') && ! str_contains($type, 'json')) {
            if ($response instanceof BinaryFileResponse) {
                $body = file_get_contents($response->getFile()->getPathname());
            } else {
                ob_start();
                $response->sendContent();
                $body = $response instanceof StreamedResponse ? ob_get_clean() : (ob_get_clean() ?: $response->getContent());
            }
            preg_match('/filename\*?=(?:UTF-8\'\')?"?([^";]+)/i', $disposition, $m);

            return response()->json(['kind' => 'file', 'status' => $response->getStatusCode(), 'name' => urldecode($m[1] ?? 'kasib-'.Str::slug(basename(parse_url($path, PHP_URL_PATH) ?: 'file'))), 'type' => $type, 'data' => base64_encode((string) $body)]);
        }
        if (str_contains($type, 'json')) {
            return response()->json(['kind' => 'json', 'status' => $response->getStatusCode(), 'data' => json_decode((string) $response->getContent(), true)]);
        }
        $page = (new AppPages)->read((string) $response->getContent(), $request->getHost());
        $view = $response->original ?? null;
        if ($view instanceof \Illuminate\View\View && $view->name() === 'dashboard') {
            $page['dashboard'] = $this->dashboard($view->getData());
        }
        if ($response->getStatusCode() >= 400 && ! $page['blocks']) {
            $page['blocks'][] = ['t' => 'note', 'tone' => 'danger', 'text' => $response->getStatusCode() === 403 ? __('You may not open this page.') : __('This page could not be opened.')];
        }

        return response()->json(['kind' => 'page', 'status' => $response->getStatusCode(), 'path' => $path, 'at' => now()->toIso8601String()] + $page);
    }

    /** the numbers of the dashboard for real graphs in the program, the subscription and the day */
    private function dashboard(array $d): array
    {
        $tenant = tenant();
        $until = $tenant->licence_expires_on;
        $insight = $d['insight'] ?? null;

        return [
            'base' => $d['base'] ?? '',
            'today' => ['iso' => today_iso(), 'text' => fmt_date(today_iso()), 'gregorian' => now()->translatedFormat('l, j F Y'), 'calendar' => calendar(),
                'shamsi' => \App\Support\Shamsi::format(today_iso())],
            'licence' => ['plan' => \App\Services\Billing::plan($tenant), 'demo' => \App\Services\Demo::is($tenant), 'until' => $until?->toDateString(), 'until_text' => $until ? fmt_date($until->toDateString()) : null,
                'days_left' => $until ? (int) now()->startOfDay()->diffInDays($until->copy()->startOfDay(), false) : null, 'renew' => '/service/licence'],
            'money' => array_map(fn ($r) => ['code' => $r['currency']->code, 'balance' => (string) $r['balance'], 'base' => (string) $r['base']], $d['money'] ?? []),
            'worth' => (string) ($d['worth'] ?? '0'),
            'papers_today' => $d['today'] ?? null,
            'flow' => $insight ? array_map(fn ($r) => ['label' => (string) (int) substr($r['date'], 8, 2), 'date' => fmt_date($r['date']), 'in' => $r['in'], 'out' => $r['out']], $insight['flow']) : [],
            'months' => $insight ? array_map(fn ($r) => ['label' => substr($r['month'], 5, 2).'/'.substr($r['month'], 2, 2), 'income' => $r['income'], 'expense' => $r['expense'], 'profit' => $r['profit']], $insight['months']) : [],
            'owe' => $insight ? array_map(fn ($r) => ['name' => $r['name'], 'amount' => $r['amount'], 'url' => '/accounts/'.$r['section'].'/'.$r['id'].'/statement'], $insight['parties']['owe']) : [],
            'owed' => $insight ? array_map(fn ($r) => ['name' => $r['name'], 'amount' => $r['amount'], 'url' => '/accounts/'.$r['section'].'/'.$r['id'].'/statement'], $insight['parties']['owed']) : [],
            'low_stock' => $insight['low_stock'] ?? null,
            'reminders' => $d['reminders'] ?? 0,
        ];
    }

    private function local(string $url): string
    {
        $parts = parse_url($url);
        if (isset($parts['host']) && strcasecmp($parts['host'], request()->getHost()) !== 0) {
            return $url;
        }

        return ($parts['path'] ?? '/').(isset($parts['query']) ? '?'.$parts['query'] : '');
    }
}
