<?php

namespace App\Services;

use DOMDocument;
use DOMElement;
use DOMNode;
use DOMXPath;

/**
 * A page of the website, read for the apps: the same page, its names and its numbers, as plain parts
 * (a header, notices, number cards, filters, tables with their buttons, forms, page numbers) that the
 * Windows program draws with its own controls. A new page of the website reaches the apps this way
 * by itself, with nothing to build twice.
 */
class AppPages
{
    private DOMXPath $x;

    /** @var array<int, array<string, mixed>> */
    private array $blocks = [];

    private string $host = '';

    /** @return array{title: string, blocks: array<int, array<string, mixed>>, messages: array<int, array{tone: string, text: string}>} */
    public function read(string $html, string $host): array
    {
        $this->host = $host;
        $dom = new DOMDocument;
        libxml_use_internal_errors(true);
        $dom->loadHTML('<?xml encoding="utf-8"?>'.$html, LIBXML_NOERROR | LIBXML_NOWARNING | LIBXML_NONET);
        libxml_clear_errors();
        $this->x = new DOMXPath($dom);

        $messages = [];
        foreach ($this->x->query('//*[@data-toast]') as $toast) {
            /** @var DOMElement $toast */
            $messages[] = ['tone' => $toast->getAttribute('data-toast'), 'text' => $this->text($toast)];
        }

        $root = $this->x->query('//*[contains(concat(" ", normalize-space(@class), " "), " content-container ")]')->item(0)
            ?? $this->x->query('//main')->item(0) ?? $this->x->query('//body')->item(0);
        $this->blocks = [];
        if ($root) {
            $this->walk($root);
        }
        $title = '';
        foreach ($this->blocks as $b) {
            if ($b['t'] === 'header') {
                $title = $b['title'];
                break;
            }
        }
        if ($title === '') {
            $title = trim(explode('·', $this->text($this->x->query('//title')->item(0)))[0]);
        }

        return ['title' => $title, 'blocks' => $this->blocks, 'messages' => $messages];
    }

    private function walk(DOMNode $node): void
    {
        foreach ($node->childNodes as $child) {
            if (! $child instanceof DOMElement || $this->skipped($child)) {
                continue;
            }
            $class = ' '.$child->getAttribute('class').' ';
            $tag = strtolower($child->tagName);

            if (str_contains($class, ' page-header ')) {
                $this->header($child);
            } elseif (str_contains($class, ' alert ')) {
                $this->add(['t' => 'note', 'tone' => $this->tone($class), 'text' => $this->text($child)]);
            } elseif (str_contains($class, ' kpi ') || $this->x->query('.//*[contains(concat(" ", normalize-space(@class), " "), " kpi ")]', $child)->length && str_contains($class, ' row ')) {
                $this->kpis($child);
            } elseif ($tag === 'table') {
                $this->table($child);
            } elseif ($tag === 'form') {
                $this->form($child);
            } elseif ($tag === 'nav' && $this->x->query('.//a[@rel="next" or @rel="prev"] | .//span[contains(@class, "disabled")]', $child)->length) {
                $this->pages($child);
            } elseif (in_array($tag, ['h2', 'h3', 'h4', 'h5'], true)) {
                $this->add(['t' => 'heading', 'text' => $this->text($child)]);
            } elseif (str_contains($class, ' empty-state ')) {
                $this->add(['t' => 'note', 'tone' => 'empty', 'text' => $this->text($this->x->query('.//h2|.//h3', $child)->item(0) ?? $child)]);
            } elseif ($tag === 'p' && trim($child->textContent) !== '') {
                $this->add(['t' => 'text', 'text' => $this->text($child)]);
            } elseif ($tag === 'dl') {
                $rows = [];
                foreach ($this->x->query('./dt', $child) as $dt) {
                    $dd = $dt->nextSibling;
                    while ($dd && ! ($dd instanceof DOMElement && strtolower($dd->tagName) === 'dd')) {
                        $dd = $dd->nextSibling;
                    }
                    $rows[] = ['cells' => [['text' => $this->text($dt)], ['text' => $dd ? $this->text($dd) : '']], 'actions' => []];
                }
                $this->add(['t' => 'table', 'head' => [], 'num' => [false, false], 'rows' => $rows, 'foot' => []]);
            } elseif ($tag === 'a' && str_contains($class, ' btn ')) {
                $this->add(['t' => 'actions', 'items' => [$this->link($child)]]);
            } else {
                $this->walk($child);
            }
        }
    }

    private function skipped(DOMElement $el): bool
    {
        $tag = strtolower($el->tagName);
        $class = ' '.$el->getAttribute('class').' ';

        return in_array($tag, ['script', 'style', 'template', 'svg', 'noscript', 'dialog', 'button'], true)
            || $el->hasAttribute('hidden') || $el->hasAttribute('data-toast')
            || str_contains($class, ' modal ') || str_contains($class, ' d-none ') || str_contains($class, ' only-print ')
            || str_contains($class, ' crumbs ') || $el->getAttribute('aria-hidden') === 'true';
    }

    private function add(array $block): void
    {
        if (($block['t'] === 'note' || $block['t'] === 'text' || $block['t'] === 'heading') && $block['text'] === '') {
            return;
        }
        $this->blocks[] = $block;
    }

    private function header(DOMElement $el): void
    {
        $h1 = $this->x->query('.//h1', $el)->item(0);
        $sub = $this->x->query('.//*[contains(@class, "page-header-sub")]', $el)->item(0);
        $actions = [];
        foreach ($this->x->query('.//*[contains(@class, "page-header-actions")]//a | .//*[contains(@class, "page-header-actions")]//form', $el) as $a) {
            /** @var DOMElement $a */
            if ($this->skippedUp($a)) {
                continue;
            }
            $actions[] = strtolower($a->tagName) === 'a' ? $this->link($a) : $this->postButton($a);
        }
        $this->add(['t' => 'header', 'title' => $h1 ? $this->text($h1) : '', 'sub' => $sub ? $this->text($sub) : '', 'actions' => array_values(array_filter($actions))]);
    }

    private function skippedUp(DOMElement $el): bool
    {
        for ($n = $el; $n instanceof DOMElement; $n = $n->parentNode) {
            if ($this->skipped($n) && strtolower($n->tagName) !== 'button') {
                return true;
            }
        }

        return false;
    }

    private function kpis(DOMElement $el): void
    {
        $items = [];
        $list = str_contains(' '.$el->getAttribute('class').' ', ' kpi ') ? [$el] : $this->x->query('.//*[contains(concat(" ", normalize-space(@class), " "), " kpi ")]', $el);
        foreach ($list as $k) {
            $label = $this->x->query('.//*[contains(@class, "kpi-label")]', $k)->item(0);
            $value = $this->x->query('.//*[contains(@class, "kpi-value")]', $k)->item(0);
            $note = $this->x->query('.//*[contains(@class, "kpi-note")]', $k)->item(0);
            $tone = str_contains($value?->getAttribute('class') ?? '', 'amt-out') ? 'out' : (str_contains($value?->getAttribute('class') ?? '', 'amt-in') ? 'in' : '');
            $items[] = ['label' => $label ? $this->text($label) : '', 'value' => $value ? $this->text($value) : $this->text($k), 'note' => $note ? $this->text($note) : '', 'tone' => $tone,
                'url' => strtolower($k->tagName) === 'a' ? $this->path($k->getAttribute('href')) : null];
        }
        if ($items) {
            $this->add(['t' => 'kpis', 'items' => $items]);
        }
    }

    private function table(DOMElement $table): void
    {
        $head = [];
        $num = [];
        $actionsAt = null;
        $headRow = $this->x->query('./thead/tr', $table)->item(0);
        if ($headRow) {
            foreach ($this->x->query('./th|./td', $headRow) as $i => $th) {
                /** @var DOMElement $th */
                $c = $th->getAttribute('class');
                if (str_contains($c, 'no-print') || $this->text($th) === __('Actions')) {
                    $actionsAt = $i;

                    continue;
                }
                $head[] = $this->text($th);
                $num[] = str_contains($c, 'text-end');
            }
        }
        $rows = [];
        foreach ($this->x->query('./tbody/tr | ./tr', $table) as $tr) {
            $rows[] = $this->row($tr, $actionsAt);
        }
        $foot = [];
        foreach ($this->x->query('./tfoot/tr', $table) as $tr) {
            $foot[] = $this->row($tr, $actionsAt);
        }
        if (! $head && $rows) {
            $num = array_map(fn ($c) => $c['num'] ?? false, $rows[0]['cells']);
        }
        foreach ($rows as $r) {
            foreach ($r['cells'] as $i => $c) {
                if (! empty($c['num'])) {
                    $num[$i] = true;
                }
            }
        }
        $this->add(['t' => 'table', 'head' => $head, 'num' => $num, 'rows' => $rows, 'foot' => $foot]);
    }

    private function row(DOMElement $tr, ?int $actionsAt): array
    {
        $cells = [];
        $actions = [];
        $i = 0;
        foreach ($this->x->query('./td|./th', $tr) as $td) {
            /** @var DOMElement $td */
            $c = $td->getAttribute('class');
            $isActions = $i === $actionsAt || (str_contains($c, 'no-print') && $this->x->query('.//a|.//form', $td)->length);
            $i++;
            if ($isActions) {
                foreach ($this->x->query('.//a|.//form', $td) as $a) {
                    /** @var DOMElement $a */
                    if (strtolower($a->tagName) === 'a') {
                        $actions[] = $this->link($a);
                    } elseif (strtoupper($a->getAttribute('method')) === 'POST') {
                        $actions[] = $this->postButton($a);
                    }
                }

                continue;
            }
            $a = $this->x->query('.//a[@href]', $td)->item(0);
            $cell = ['text' => $this->text($td)];
            if ($a instanceof DOMElement && $this->text($a) === $cell['text'] && ($p = $this->path($a->getAttribute('href')))) {
                $cell['url'] = $p;
            }
            if (str_contains($c, 'text-end') || str_contains($c, 'money') || str_contains($c, 'num')) {
                $cell['num'] = true;
            }
            if (str_contains($c, 'amt-out') || $this->x->query('.//*[contains(@class, "amt-out")]', $td)->length) {
                $cell['tone'] = 'out';
            } elseif (str_contains($c, 'amt-in') || $this->x->query('.//*[contains(@class, "amt-in")]', $td)->length) {
                $cell['tone'] = 'in';
            }
            if (($span = (int) $td->getAttribute('colspan')) > 1) {
                $cell['span'] = $span;
            }
            $cells[] = $cell;
        }

        return ['cells' => $cells, 'actions' => array_values(array_filter($actions)), 'bold' => str_contains($tr->getAttribute('class'), 'fw-') || $tr->parentNode?->nodeName === 'tfoot'];
    }

    private function link(DOMElement $a): ?array
    {
        $path = $this->path($a->getAttribute('href'));
        $label = $this->label($a);
        if ($path === null || $label === '') {
            return null;
        }

        return ['label' => $label, 'url' => $path, 'kind' => $this->kind($a, $label), 'file' => $a->hasAttribute('download') || (bool) preg_match('/[?&](export|format|download)=|\.(pdf|xlsx|csv)(\?|$)/', $path)];
    }

    private function postButton(DOMElement $form): ?array
    {
        $label = $this->label($this->x->query('.//button', $form)->item(0) ?? $form);
        $path = $this->path($form->getAttribute('action'));
        if ($path === null) {
            return null;
        }
        $fields = [];
        foreach ($this->x->query('.//input[@type="hidden"]', $form) as $in) {
            /** @var DOMElement $in */
            if ($in->getAttribute('name') !== '_token') {
                $fields[$in->getAttribute('name')] = $in->getAttribute('value');
            }
        }
        $button = $this->x->query('.//button', $form)->item(0);

        return ['label' => $label, 'url' => $path, 'kind' => $this->kind($button instanceof DOMElement ? $button : $form, $label), 'post' => true, 'fields' => (object) $fields,
            'confirm' => $form->getAttribute('data-confirm') ?: null];
    }

    /** edit, delete, cancel, view, receipt, add, whatsapp, print: the buttons the program draws with their own colour */
    private function kind(DOMElement $el, string $label): string
    {
        $c = $el->getAttribute('class').' '.$el->getAttribute('href');
        foreach (['is-amber' => 'edit', 'is-red' => str_contains(mb_strtolower($label), mb_strtolower(__('Cancel'))) ? 'cancel' : 'delete', 'is-blue' => 'view', 'is-teal' => 'receipt', 'wa.me' => 'whatsapp', 'whatsapp' => 'whatsapp', 'print=' => 'print', 'btn-primary' => 'add'] as $mark => $kind) {
            if (str_contains($c, $mark)) {
                return $kind;
            }
        }

        return 'link';
    }

    private function form(DOMElement $form): void
    {
        $method = strtoupper($form->getAttribute('method') ?: 'GET');
        $override = $this->x->query('.//input[@name="_method"]', $form)->item(0);
        if ($override instanceof DOMElement) {
            $method = strtoupper($override->getAttribute('value'));
        }
        $fields = [];
        $seen = [];
        foreach ($this->x->query('.//input|.//select|.//textarea', $form) as $in) {
            /** @var DOMElement $in */
            $name = $in->getAttribute('name');
            $type = strtolower($in->tagName) === 'input' ? strtolower($in->getAttribute('type') ?: 'text') : strtolower($in->tagName);
            if ($name === '' || $name === '_token' || $name === '_method' || in_array($type, ['submit', 'button', 'reset', 'image'], true) || $this->skippedUp($in) && $type !== 'hidden') {
                continue;
            }
            if ($type === 'radio' && isset($seen[$name])) {
                $f = &$fields[$seen[$name]];
                $f['options'][] = [$in->getAttribute('value'), $this->labelFor($in)];
                if ($in->hasAttribute('checked')) {
                    $f['value'] = $in->getAttribute('value');
                }
                unset($f);

                continue;
            }
            $field = ['name' => $name, 'type' => $type, 'label' => $this->labelFor($in), 'value' => '', 'required' => $in->hasAttribute('required'),
                'readonly' => $in->hasAttribute('readonly') || $in->hasAttribute('disabled')];
            if ($type === 'select') {
                $field['options'] = [];
                $field['multiple'] = $in->hasAttribute('multiple');
                foreach ($this->x->query('.//option', $in) as $o) {
                    /** @var DOMElement $o */
                    $field['options'][] = [$o->getAttribute('value'), $this->text($o)];
                    if ($o->hasAttribute('selected')) {
                        $field['value'] = $o->getAttribute('value');
                    }
                }
                if (! $in->hasAttribute('multiple') && $field['value'] === '' && $field['options'] && ! $this->x->query('.//option[@selected]', $in)->length) {
                    $field['value'] = $field['options'][0][0];
                }
            } elseif ($type === 'textarea') {
                $field['value'] = $in->textContent;
            } elseif ($type === 'checkbox') {
                $field['value'] = $in->getAttribute('value') ?: '1';
                $field['checked'] = $in->hasAttribute('checked');
            } elseif ($type === 'radio') {
                $field['options'] = [[$in->getAttribute('value'), $this->labelFor($in)]];
                $field['value'] = $in->hasAttribute('checked') ? $in->getAttribute('value') : '';
                $field['label'] = $this->groupLabel($in);
            } else {
                $field['value'] = $in->getAttribute('value');
                if ($in->getAttribute('inputmode') === 'decimal') {
                    $field['type'] = 'decimal';
                }
                if ($in->hasAttribute('data-shamsi-date')) {
                    $field['type'] = 'date';
                    $field['calendar'] = 'shamsi';
                } elseif ($type === 'date') {
                    $field['calendar'] = 'gregorian';
                }
            }
            if ($in->getAttribute('placeholder') !== '') {
                $field['placeholder'] = $in->getAttribute('placeholder');
            }
            $error = $this->x->query('following-sibling::*[contains(@class, "invalid-feedback")][1] | ../*[contains(@class, "invalid-feedback")]', $in)->item(0);
            if (str_contains($in->getAttribute('class'), 'is-invalid') && $error) {
                $field['error'] = $this->text($error);
            }
            $help = $this->x->query('../*[contains(@class, "form-text")]', $in)->item(0);
            if ($help) {
                $field['help'] = $this->text($help);
            }
            $seen[$name] = count($fields);
            $fields[] = $field;
        }
        $buttons = [];
        foreach ($this->x->query('.//button[not(@type="button")]', $form) as $b) {
            /** @var DOMElement $b */
            if (($t = $this->label($b)) !== '') {
                $buttons[] = ['label' => $t, 'name' => $b->getAttribute('name') ?: null, 'value' => $b->getAttribute('value') ?: null];
            }
        }
        $visible = array_filter($fields, fn ($f) => $f['type'] !== 'hidden');
        if (! $visible && $method !== 'GET') {
            // a lone button (Approve, Cancel ...)
            if ($b = $this->postButton($form)) {
                $this->add(['t' => 'actions', 'items' => [$b]]);
            }

            return;
        }
        if (! $visible) {
            return;
        }
        $this->add(['t' => $method === 'GET' ? 'filters' : 'form', 'action' => $this->path($form->getAttribute('action')) ?? '', 'method' => $method, 'fields' => $fields, 'buttons' => $buttons,
            'files' => strtolower($form->getAttribute('enctype')) === 'multipart/form-data', 'confirm' => $form->getAttribute('data-confirm') ?: null]);
        // what sits inside the form beside its boxes: a table of lines, notes
        foreach ($this->x->query('.//table', $form) as $t) {
            $this->table($t);
        }
    }

    private function pages(DOMElement $nav): void
    {
        $prev = $this->x->query('.//a[@rel="prev"]', $nav)->item(0);
        $next = $this->x->query('.//a[@rel="next"]', $nav)->item(0);
        $info = $this->x->query('.//span[contains(@class, "text-muted")]', $nav)->item(0);
        $this->add(['t' => 'pages', 'text' => $info ? $this->text($info) : '', 'prev' => $prev instanceof DOMElement ? $this->path($prev->getAttribute('href')) : null, 'next' => $next instanceof DOMElement ? $this->path($next->getAttribute('href')) : null]);
    }

    private function labelFor(DOMElement $in): string
    {
        $id = $in->getAttribute('id');
        if ($id !== '' && ($l = $this->x->query('//label[@for="'.addslashes($id).'"]')->item(0))) {
            return $this->text($l);
        }
        for ($n = $in->parentNode; $n instanceof DOMElement; $n = $n->parentNode) {
            if (strtolower($n->tagName) === 'label') {
                return $this->text($n);
            }
            if (strtolower($n->tagName) === 'form') {
                break;
            }
            $l = $this->x->query('./label|./*[contains(@class, "form-label")]', $n)->item(0);
            if ($l) {
                return $this->text($l);
            }
        }

        return $in->getAttribute('aria-label') ?: $in->getAttribute('placeholder') ?: '';
    }

    private function groupLabel(DOMElement $in): string
    {
        for ($n = $in->parentNode; $n instanceof DOMElement && strtolower($n->tagName) !== 'form'; $n = $n->parentNode) {
            $l = $this->x->query('./legend|./*[contains(@class, "form-label")]', $n)->item(0);
            if ($l) {
                return $this->text($l);
            }
        }

        return '';
    }

    private function label(?DOMNode $el): string
    {
        if (! $el instanceof DOMElement) {
            return '';
        }
        $t = $this->text($el);

        return $t !== '' ? $t : ($el->getAttribute('title') ?: $el->getAttribute('aria-label'));
    }

    private function tone(string $class): string
    {
        foreach (['danger', 'warning', 'success', 'info'] as $tone) {
            if (str_contains($class, 'alert-'.$tone)) {
                return $tone;
            }
        }

        return 'info';
    }

    /** an address of this business, kept as its path; other sites (wa.me, maps) are kept whole */
    private function path(string $href): ?string
    {
        $href = trim($href);
        if ($href === '' || $href[0] === '#' || str_starts_with($href, 'javascript:') || str_starts_with($href, 'mailto:') || str_starts_with($href, 'tel:')) {
            return null;
        }
        $parts = parse_url($href);
        if (isset($parts['host']) && strcasecmp($parts['host'], $this->host) !== 0) {
            return $href;
        }

        return ($parts['path'] ?? '/').(isset($parts['query']) ? '?'.$parts['query'] : '');
    }

    private function text(?DOMNode $node): string
    {
        if (! $node) {
            return '';
        }
        $parts = [];
        $collect = function (DOMNode $n) use (&$collect, &$parts) {
            foreach ($n->childNodes as $c) {
                if ($c instanceof DOMElement) {
                    if ($this->skipped($c) && strtolower($c->tagName) !== 'button' || strtolower($c->tagName) === 'svg') {
                        continue;
                    }
                    if (in_array(strtolower($c->tagName), ['br', 'div', 'p', 'li'], true)) {
                        $parts[] = ' ';
                    }
                    $collect($c);
                } elseif ($c->nodeType === XML_TEXT_NODE) {
                    $parts[] = $c->nodeValue;
                }
            }
        };
        $collect($node);

        return trim(preg_replace('/\s+/u', ' ', implode('', $parts)));
    }
}
