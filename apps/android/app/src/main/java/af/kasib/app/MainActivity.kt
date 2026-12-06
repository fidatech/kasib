package af.kasib.app

import android.annotation.SuppressLint
import android.app.DownloadManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.print.PrintAttributes
import android.print.PrintManager
import android.webkit.CookieManager
import android.webkit.JavascriptInterface
import android.webkit.URLUtil
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.core.splashscreen.SplashScreen.Companion.installSplashScreen
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.swiperefreshlayout.widget.SwipeRefreshLayout
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature

/**
 * Kasib for Android: the live system of the business in a full-screen window.
 *
 * - The first time it opens kasib.af/app, where the user types the address of the business; after that it opens
 *   that business directly ("Another business" on the sign-in page goes back to the first screen).
 * - Pages of kasib.af stay in the app; WhatsApp, phone, email and other sites open in their own apps.
 * - Files: pictures and documents can be attached, Excel files are downloaded, PDF pages print or save as PDF.
 * - The page adds "KasibApp/<version> (Android)" to the browser name, so the system knows it is inside the app.
 */
class MainActivity : AppCompatActivity() {

    private lateinit var web: WebView
    private lateinit var swipe: SwipeRefreshLayout
    private var fileCallback: ValueCallback<Array<Uri>>? = null
    private var failedUrl: String? = null
    private val base = BuildConfig.BASE_DOMAIN
    private val prefs by lazy { getSharedPreferences("kasib", Context.MODE_PRIVATE) }

    private val pickFiles = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        val callback = fileCallback ?: return@registerForActivityResult
        fileCallback = null
        callback.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(result.resultCode, result.data))
    }

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        installSplashScreen()
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        // Android 15 and later draw the app under the status and navigation bars: the page keeps clear of them,
        // the bars show the green of Kasib with light icons, and the keyboard pushes the page up
        val root = findViewById<android.view.View>(R.id.root)
        ViewCompat.setOnApplyWindowInsetsListener(root) { view, insets ->
            val bars = insets.getInsets(WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.ime())
            view.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            WindowInsetsCompat.CONSUMED
        }
        WindowCompat.getInsetsController(window, root).apply {
            isAppearanceLightStatusBars = false
            isAppearanceLightNavigationBars = false
        }

        web = findViewById(R.id.web)
        swipe = findViewById(R.id.swipe)
        swipe.setColorSchemeColors(Color.parseColor("#0F4C3A"), Color.parseColor("#F2A516"))
        swipe.setOnRefreshListener { web.reload() }
        // pull to refresh only from the top of the page
        swipe.setOnChildScrollUpCallback { _, _ -> web.scrollY > 0 }

        web.settings.apply {
            javaScriptEnabled = true
            domStorageEnabled = true
            loadWithOverviewMode = true
            useWideViewPort = true
            setSupportZoom(false)
            builtInZoomControls = false
            allowFileAccess = false
            allowContentAccess = false
            mediaPlaybackRequiresUserGesture = true
            userAgentString = "$userAgentString KasibApp/${BuildConfig.VERSION_NAME} (Android)"
        }
        CookieManager.getInstance().apply {
            setAcceptCookie(true)
            setAcceptThirdPartyCookies(web, false)
        }
        web.addJavascriptInterface(Bridge(), "KasibApp")

        // window.print() of the pages (receipts, PDF papers) goes to the printer service of Android, which can also save a PDF
        val printScript = "window.print = function () { if (window.KasibApp) KasibApp.print(document.title || 'Kasib'); };"
        val printAtStart = WebViewFeature.isFeatureSupported(WebViewFeature.DOCUMENT_START_SCRIPT)
        if (printAtStart) {
            WebViewCompat.addDocumentStartJavaScript(web, printScript, setOf("https://$base", "https://*.$base"))
        }

        web.webViewClient = object : WebViewClient() {
            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean = handle(request.url)

            override fun onPageFinished(view: WebView, url: String) {
                swipe.isRefreshing = false
                remember(url)
                if (!printAtStart && isOurs(Uri.parse(url))) view.evaluateJavascript(printScript, null)
                CookieManager.getInstance().flush()
            }

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                if (request.isForMainFrame) {
                    failedUrl = request.url.toString()
                    swipe.isRefreshing = false
                    view.loadUrl("file:///android_asset/offline.html")
                }
            }
        }

        web.webChromeClient = object : WebChromeClient() {
            override fun onShowFileChooser(view: WebView, callback: ValueCallback<Array<Uri>>, params: FileChooserParams): Boolean {
                fileCallback?.onReceiveValue(null)
                fileCallback = callback
                return try {
                    pickFiles.launch(params.createIntent())
                    true
                } catch (e: ActivityNotFoundException) {
                    fileCallback = null
                    false
                }
            }
        }

        web.setDownloadListener { url, userAgent, disposition, mime, _ -> download(url, userAgent, disposition, mime) }

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                if (web.canGoBack()) web.goBack() else finish()
            }
        })

        if (savedInstanceState != null) {
            web.restoreState(savedInstanceState)
        } else {
            web.loadUrl(startUrl(intent?.data))
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        intent.data?.let { web.loadUrl(startUrl(it)) }
    }

    override fun onSaveInstanceState(outState: Bundle) {
        super.onSaveInstanceState(outState)
        web.saveState(outState)
    }

    override fun onPause() {
        super.onPause()
        CookieManager.getInstance().flush()
    }

    /** Where to open: a link that brought us here, the business of last time, or the first screen. */
    private fun startUrl(link: Uri?): String {
        if (link != null && isOurs(link)) return link.toString()
        val host = prefs.getString("host", null)
        return if (host != null) "https://$host/" else "https://$base/app"
    }

    private fun isOurs(uri: Uri): Boolean {
        val host = uri.host ?: return false
        return uri.scheme == "https" && (host == base || host.endsWith(".$base"))
    }

    /** Remembers the business that was reached, so the app opens it next time. */
    private fun remember(url: String) {
        val uri = Uri.parse(url)
        val host = uri.host ?: return
        if (uri.scheme == "https" && host.endsWith(".$base") && host != "www.$base") {
            prefs.edit().putString("host", host).apply()
        }
    }

    /** true: we took care of the link outside the page; false: the page goes on to it. */
    private fun handle(uri: Uri): Boolean {
        if (isOurs(uri)) {
            if (uri.host == base) {
                val path = uri.path ?: "/"
                if (path.startsWith("/app") && uri.getQueryParameter("switch") != null) {
                    prefs.edit().remove("host").apply()
                }
                // the first screen and the jump to a business stay here; the rest of the website opens in the browser
                if (path.startsWith("/app") || path.startsWith("/open") || path.startsWith("/language")) return false
                openOutside(uri)
                return true
            }
            return false
        }
        if (uri.scheme == "intent") {
            try {
                val intent = Intent.parseUri(uri.toString(), Intent.URI_INTENT_SCHEME)
                startActivity(intent)
            } catch (e: Exception) {
                // nothing that can open it
            }
            return true
        }
        openOutside(uri)
        return true
    }

    private fun openOutside(uri: Uri) {
        val intent = when (uri.scheme) {
            "tel" -> Intent(Intent.ACTION_DIAL, uri)
            "mailto" -> Intent(Intent.ACTION_SENDTO, uri)
            else -> Intent(Intent.ACTION_VIEW, uri)
        }
        try {
            startActivity(intent)
        } catch (e: ActivityNotFoundException) {
            Toast.makeText(this, R.string.no_app, Toast.LENGTH_SHORT).show()
        }
    }

    /** Excel and other files of the system, downloaded with the sign-in of the page into Downloads. */
    private fun download(url: String, userAgent: String, disposition: String?, mime: String?) {
        val uri = Uri.parse(url)
        if (!isOurs(uri)) {
            openOutside(uri)
            return
        }
        val name = URLUtil.guessFileName(url, disposition, mime)
        val request = DownloadManager.Request(uri).apply {
            setMimeType(mime)
            addRequestHeader("Cookie", CookieManager.getInstance().getCookie(url) ?: "")
            addRequestHeader("User-Agent", userAgent)
            setTitle(name)
            setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
            setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, name)
        }
        (getSystemService(Context.DOWNLOAD_SERVICE) as DownloadManager).enqueue(request)
        Toast.makeText(this, getString(R.string.downloading, name), Toast.LENGTH_SHORT).show()
    }

    /** What the pages may ask of the app. */
    inner class Bridge {
        @JavascriptInterface
        fun print(title: String) {
            runOnUiThread {
                val manager = getSystemService(Context.PRINT_SERVICE) as PrintManager
                val job = title.ifBlank { "Kasib" }
                manager.print(job, web.createPrintDocumentAdapter(job), PrintAttributes.Builder().build())
            }
        }

        @JavascriptInterface
        fun retry() {
            runOnUiThread { web.loadUrl(failedUrl ?: startUrl(null)) }
        }

        @JavascriptInterface
        fun version(): String = BuildConfig.VERSION_NAME
    }
}
