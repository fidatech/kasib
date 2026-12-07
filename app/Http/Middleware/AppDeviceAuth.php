<?php

namespace App\Http\Middleware;

use App\Models\AppDevice;
use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Symfony\Component\HttpFoundation\Response;

/** The door of the apps: a device shows its key in "Authorization: Bearer" and works as the user who signed in on it. */
class AppDeviceAuth
{
    public function handle(Request $request, Closure $next): Response
    {
        $request->headers->set('Accept', 'application/json');
        if (! tenant()) {
            return response()->json(['message' => 'Use the address of the business.'], 404);
        }
        $device = AppDevice::with('user')->where('revoked_at', null)->find(AppDevice::match($request->bearerToken())?->id);
        if (! $device || ! $device->user || ! $device->user->is_active) {
            return response()->json(['message' => __('Sign in again.'), 'signed_out' => true], 401);
        }
        Auth::guard('web')->setUser($device->user);
        if (in_array($lang = $request->headers->get('X-Kasib-Lang'), array_keys(config('app.locales')), true)) {
            app()->setLocale($lang);
        }
        $request->setUserResolver(fn () => $device->user);
        $request->attributes->set('app_device', $device);

        return $next($request);
    }
}
