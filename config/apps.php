<?php

/*
 * The Kasib apps: Android (Google Play and a direct download) and the desktop (Microsoft Store, .exe and .msi).
 * The files for direct download are put in storage/app/downloads by the build of the apps (.github/workflows/apps.yml).
 * A store link shows on the website once its listing is live: set the address here when the store has published it.
 */
return [
    'android_package' => 'af.kasib.app',
    'play' => env('KASIB_PLAY_URL'),          // https://play.google.com/store/apps/details?id=af.kasib.app
    'microsoft_store' => env('KASIB_MS_STORE_URL'),  // https://apps.microsoft.com/detail/<store id>

    // file name on the website => what it is
    'files' => [
        'kasib.apk' => ['label' => 'Android', 'type' => 'application/vnd.android.package-archive'],
        'kasib-setup.exe' => ['label' => 'Windows', 'type' => 'application/vnd.microsoft.portable-executable'],
        'kasib.msi' => ['label' => 'Windows (MSI)', 'type' => 'application/x-msi'],
    ],
];
