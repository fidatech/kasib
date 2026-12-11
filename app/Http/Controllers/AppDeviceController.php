<?php

namespace App\Http\Controllers;

use App\Models\AppConflict;
use App\Models\AppDevice;
use App\Services\AppSync;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\View\View;

/**
 * The phones and computers with the Kasib app, and the changes from them that met another
 * change: each user sees his own devices; the owner sees all of them and chooses between two changes.
 */
class AppDeviceController extends Controller
{
    public function index(Request $request): View
    {
        $owner = $request->user()->isAdmin();

        return view('sessions.apps', [
            'owner' => $owner,
            'devices' => AppDevice::with('user')->whereNull('revoked_at')->when(! $owner, fn ($q) => $q->where('user_id', $request->user()->id))->orderByDesc('last_seen_at')->get(),
            'conflicts' => AppConflict::with(['user', 'device'])->whereNull('resolved_at')->when(! $owner, fn ($q) => $q->where('user_id', $request->user()->id))->orderBy('id')->get(),
        ]);
    }

    public function destroy(Request $request): RedirectResponse
    {
        $device = AppDevice::whereNull('revoked_at')->findOrFail((int) $request->route('id'));
        abort_unless($request->user()->isAdmin() || (int) $device->user_id === (int) $request->user()->id, 403);
        $device->update(['revoked_at' => now()]);

        return back()->with('success', __('The app on :name is signed out.', ['name' => $device->name]));
    }

    public function resolve(Request $request): RedirectResponse
    {
        abort_unless($request->user()->isAdmin(), 403);
        $data = $request->validate(['choice' => ['required', 'in:device,server']]);
        AppSync::resolve(AppConflict::findOrFail((int) $request->route('id')), $data['choice'], $request->user());

        return back()->with('success', __('Saved.'));
    }
}
