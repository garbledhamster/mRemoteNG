using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using mRemoteNG.App;
using mRemoteNG.Messages;
using mRemoteNG.Resources.Language;
using mRemoteNG.Tools;
using mRemoteNG.UI.Tabs;

namespace mRemoteNG.Connection.Protocol.Http
{
    [SupportedOSPlatform("windows")]
    public class HTTPBase : ProtocolBase
    {
        private static readonly string BrowserDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "mRemoteNG", "WebView2");

        private readonly SessionWebView _browser = new() { Dock = DockStyle.Fill };
        private readonly Label _status = new()
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(8),
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText,
            Visible = false,
        };

        private string _tabTitle;
        private bool _connected;
        private bool _secureNavigation;
        private WebCertificatePin _certificatePin;
        private int _closing;

        protected HTTPBase()
        {
            // Both saved legacy and Edge connections use the system's serviced WebView2 runtime.
            var container = new Panel();
            container.Controls.Add(_browser);
            container.Controls.Add(_status);
            Control = container;
        }

        public override bool Initialize()
        {
            if (!base.Initialize())
                return false;

            _tabTitle = (InterfaceControl.Parent as ConnectionTab)?.TabText;
            return true;
        }

        public override bool Connect()
        {
            var connection = InterfaceControl.Info;
            if (!WebConnectionAddress.TryCreate(connection.Hostname, connection.Protocol, connection.Port, out var address))
            {
                ShowError(Language.HttpFailedUrlBuild);
                return true;
            }

            _secureNavigation = address.Scheme == Uri.UriSchemeHttps;
            try
            {
                var fingerprint = WebCertificatePinStore.Get(InterfaceControl.OriginalInfo ?? connection);
                if (fingerprint.Length > 0)
                {
                    if (InterfaceControl.SSHTunnelInfo != null)
                    {
                        ShowError(Language.HttpCertificatePinNeedsDirectConnection);
                        return true;
                    }

                    _certificatePin = new WebCertificatePin(address, fingerprint);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.HttpCertificatePinInvalid, ex);
                ShowError(Language.HttpCertificatePinInvalid);
                return true;
            }

            _ = InitializeAndNavigateAsync(address);
            return true;
        }

        private async Task InitializeAndNavigateAsync(Uri address)
        {
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: BrowserDataFolder);
                if (IsClosing)
                    return;

                var profile = environment.CreateCoreWebView2ControllerOptions();
                profile.ProfileName = "session-" + Guid.NewGuid().ToString("N");
                profile.IsInPrivateModeEnabled = true;
                await _browser.EnsureCoreWebView2Async(environment, profile);
                if (IsClosing)
                    return;

                _browser.AllowExternalDrop = false;
                var webView = _browser.CoreWebView2;
                webView.Settings.AreHostObjectsAllowed = false;
                webView.Settings.IsWebMessageEnabled = false;
                webView.Settings.IsPasswordAutosaveEnabled = false;
                webView.Settings.IsGeneralAutofillEnabled = false;
                webView.NewWindowRequested += (_, e) => e.Handled = true;
                webView.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
                webView.NavigationStarting += OnNavigationStarting;
                webView.NavigationCompleted += OnNavigationCompleted;
                webView.DocumentTitleChanged += OnDocumentTitleChanged;
                webView.ServerCertificateErrorDetected += OnServerCertificateError;
                webView.ProcessFailed += OnProcessFailed;
                if (_certificatePin != null)
                {
                    // WebView2 caches an allowed certificate by host. Keep all requests from
                    // this private profile within the approved HTTPS origin (including its port).
                    webView.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                    webView.WebResourceRequested += (_, e) =>
                    {
                        if (!_certificatePin.AllowsUri(e.Request.Uri))
                            e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", string.Empty);
                    };
                }
                webView.Navigate(address.AbsoluteUri);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                ShowError(Language.HttpWebView2RuntimeMissing);
            }
            catch (Exception ex) when (IsClosing)
            {
                // Closing the tab cancels pending WebView2 initialization.
                System.Diagnostics.Debug.WriteLine(ex);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.HttpWebView2StartupFailed, ex);
                ShowError(Language.HttpWebView2StartupFailed);
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var address) ||
                (address.Scheme != Uri.UriSchemeHttps && (address.Scheme != Uri.UriSchemeHttp || _secureNavigation)) ||
                !string.IsNullOrEmpty(address.UserInfo) || (_certificatePin != null && !_certificatePin.AllowsUri(e.Uri)))
            {
                e.Cancel = true;
                ShowError(Language.HttpNavigationBlocked);
                return;
            }

            _status.Visible = false;
        }

        private void OnServerCertificateError(object sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
        {
            e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            if (_certificatePin == null || e.ErrorStatus != CoreWebView2WebErrorStatus.CertificateIsInvalid || IsClosing)
                return;

            try
            {
                using var certificate = e.ServerCertificate.ToX509Certificate2();
                if (_certificatePin.Matches(certificate, e.RequestUri, DateTimeOffset.UtcNow))
                    e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
            }
            catch (System.Security.Cryptography.CryptographicException ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.HttpCertificatePinInvalid, ex);
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (IsClosing)
                return;

            if (!e.IsSuccess)
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    ShowError($"{Language.HttpConnectFailed} ({e.WebErrorStatus})");
                return;
            }

            if (!_connected)
            {
                _connected = true;
                base.Connect();
            }
            _status.Visible = false;
        }

        private void OnDocumentTitleChanged(object sender, object e)
        {
            if (IsClosing || InterfaceControl.Parent is not ConnectionTab tab ||
                string.IsNullOrWhiteSpace(_browser.CoreWebView2.DocumentTitle))
                return;

            var title = _browser.CoreWebView2.DocumentTitle;
            if (title.Length > 80)
                title = title[..79] + "…";
            tab.TabText = string.IsNullOrEmpty(_tabTitle) ? title : $"{_tabTitle} - {title}";
        }

        private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                ShowError(Language.HttpWebView2StartupFailed);
        }

        private bool IsClosing => Volatile.Read(ref _closing) != 0 || Control.IsDisposed || _browser.IsDisposed;

        private void ShowError(string message)
        {
            if (IsClosing)
                return;

            _status.Text = message;
            _status.Visible = true;
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, message);
        }

        public override void Close()
        {
            if (Interlocked.Exchange(ref _closing, 1) == 0)
                base.Close();
        }

        private sealed class SessionWebView : WebView2
        {
            protected override void Dispose(bool disposing)
            {
                if (disposing && !IsDisposed)
                {
                    try
                    {
                        CoreWebView2?.Profile.Delete();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }

                base.Dispose(disposing);
            }
        }

        public enum RenderingEngine
        {
            // Retain the serialized value for files created with older versions.
            [Browsable(false)]
            [LocalizedAttributes.LocalizedDescription(nameof(Language.HttpCEF))]
            IE = 1,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.HttpCEF))]
            EdgeChromium = 2
        }
    }
}
