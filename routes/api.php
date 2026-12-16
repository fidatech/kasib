<?php

use App\Http\Controllers\Api\ConnectionApiController as Api;
use App\Http\Middleware\ApiAuth;
use Illuminate\Support\Facades\Route;

/*
| The connection of a business with another system (SarafBook). Called at the address of the
| business: https://<business>/api/v1/..., with one of its keys in "Authorization: Bearer".
*/
Route::prefix('v1')->middleware([ApiAuth::class, 'throttle:120,1'])->group(function () {
    Route::get('business', [Api::class, 'business']);
    Route::get('rates', [Api::class, 'rates']);
    Route::get('accounts', [Api::class, 'accounts']);
    Route::post('accounts', [Api::class, 'storeAccount']);
    Route::get('accounts/{id}', [Api::class, 'account'])->whereNumber('id');
    Route::get('accounts/{id}/statement', [Api::class, 'statement'])->whereNumber('id');
    Route::post('money-in', [Api::class, 'moneyIn']);
    Route::post('money-out', [Api::class, 'moneyOut']);
    Route::get('papers/{reference}', [Api::class, 'paper'])->where('reference', '[^/]+');
    Route::post('papers/{reference}/cancel', [Api::class, 'cancel'])->where('reference', '[^/]+');
});

/*
| The phone and computer apps: they sign in once, keep a copy of the books, and sync.
*/
Route::prefix('app')->group(function () {
    Route::post('login', [\App\Http\Controllers\Api\AppSyncController::class, 'login'])->middleware('throttle:20,1');
    // the newest version of each app, for its updates: on every address, without signing in
    Route::get('version', [\App\Http\Controllers\SiteController::class, 'versions'])->middleware('throttle:30,1');
    Route::middleware([\App\Http\Middleware\CompressResponse::class, \App\Http\Middleware\AppDeviceAuth::class, 'throttle:60,1'])->group(function () {
        Route::get('pull', [\App\Http\Controllers\Api\AppSyncController::class, 'pull']);
        Route::post('push', [\App\Http\Controllers\Api\AppSyncController::class, 'push']);
        Route::post('logout', [\App\Http\Controllers\Api\AppSyncController::class, 'logout']);
        Route::get('items/{id}/image', [\App\Http\Controllers\Api\AppSyncController::class, 'image'])->whereNumber('id')->withoutMiddleware('throttle:60,1')->middleware('throttle:600,1');
        Route::get('menu', [\App\Http\Controllers\Api\AppPageController::class, 'menu'])->withoutMiddleware('throttle:60,1')->middleware('throttle:240,1');
        Route::post('page', [\App\Http\Controllers\Api\AppPageController::class, 'page'])->withoutMiddleware('throttle:60,1')->middleware('throttle:240,1');
        Route::post('conflicts/{id}', [\App\Http\Controllers\Api\AppSyncController::class, 'resolve'])->whereNumber('id');
    });
});
