# the methods the pages call through window.KasibApp
-keepclassmembers class af.kasib.app.MainActivity$Bridge {
    @android.webkit.JavascriptInterface <methods>;
}
