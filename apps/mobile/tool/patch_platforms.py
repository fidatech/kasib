"""After `flutter create`, give the generated Android and Windows projects the settings of Kasib."""
import pathlib
import re
import sys

root = pathlib.Path(__file__).resolve().parent.parent


def edit(path, changes, must=True):
    p = root / path
    if not p.exists():
        if must:
            sys.exit(f'missing {path}')
        return
    s = p.read_text(encoding='utf-8')
    for old, new in changes:
        if isinstance(old, re.Pattern):
            s, n = old.subn(new, s)
        else:
            n = s.count(old)
            s = s.replace(old, new)
        if n == 0 and must:
            print(f'warning: {path}: nothing matched {old!r}')
    p.write_text(s, encoding='utf-8')


# Android: the same app as on Google Play (af.kasib.app), from Android 7
gradle = 'android/app/build.gradle.kts' if (root / 'android/app/build.gradle.kts').exists() else 'android/app/build.gradle'
edit(gradle, [
    (re.compile(r'applicationId\s*=?\s*"[^"]+"'), 'applicationId = "af.kasib.app"' if gradle.endswith('kts') else 'applicationId "af.kasib.app"'),
    (re.compile(r'minSdk\s*=?\s*flutter\.minSdkVersion'), 'minSdk = 24' if gradle.endswith('kts') else 'minSdkVersion 24'),
])
g = root / gradle
text = g.read_text(encoding='utf-8')
if 'useLegacyPackaging' not in text:
    block = '\n    packaging {\n        jniLibs {\n            useLegacyPackaging = true\n        }\n    }\n' if gradle.endswith('kts') else '\n    packagingOptions {\n        jniLibs {\n            useLegacyPackaging true\n        }\n    }\n'
    text = re.sub(r'(android\s*\{)', lambda m: m.group(1) + block, text, count=1)
    g.write_text(text, encoding='utf-8')

edit('android/app/src/main/AndroidManifest.xml', [
    ('<application', '<uses-permission android:name="android.permission.INTERNET"/>\n    <uses-permission android:name="android.permission.CAMERA"/>\n    <uses-feature android:name="android.hardware.camera" android:required="false"/>\n    <application'),
    (re.compile(r'android:label="[^"]*"'), 'android:label="Kasib"'),
])

# Windows: the name on the window and in the file properties
edit('windows/runner/main.cpp', [
    (re.compile(r'L"kasib"'), 'L"Kasib"'),
    (re.compile(r'Win32Window::Size size\(\d+, \d+\)'), 'Win32Window::Size size(1280, 820)'),
])
edit('windows/runner/Runner.rc', [
    (re.compile(r'"CompanyName", "[^"]*"'), '"CompanyName", "Fida Technologies"'),
    (re.compile(r'"FileDescription", "[^"]*"'), '"FileDescription", "Kasib"'),
    (re.compile(r'"ProductName", "[^"]*"'), '"ProductName", "Kasib"'),
    (re.compile(r'"LegalCopyright", "[^"]*"'), '"LegalCopyright", "Fida Technologies"'),
], must=False)

# the sample test flutter create writes does not fit this app
sample = root / 'test/widget_test.dart'
if sample.exists() and 'MyApp' in sample.read_text(encoding='utf-8'):
    sample.unlink()
print('patched')
