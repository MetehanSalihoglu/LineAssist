using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LineAssist;

/// <summary>
/// LINE ASSIST Gerçek Windows Masaüstü Uygulama Penceresi.
/// DevExpress XtraForm temel sınıfı, alt durum çubuğu (PanelControl, LabelControl, SimpleButton) ve gömülü WebView2 içerir.
/// </summary>
public class DesktopMainWindow : XtraForm
{
    private readonly string _appHostUrl;
    private readonly string _contentRootPath;
    private readonly WebView2 _webView;
    private readonly PanelControl _splashPanel;
    private readonly LabelControl _statusLabel;

    public DesktopMainWindow(string appHostUrl, string contentRootPath)
    {
        _appHostUrl = appHostUrl;
        _contentRootPath = contentRootPath;

        // Modern DevExpress Tema Ayarı
        UserLookAndFeel.Default.SetSkinStyle(SkinStyle.WXI);

        Text = "LINE ASSIST v1.1.2 — 7/24 Akıllı Oto Kurtarma & Çekici Yönetim Sistemi (lineassist.com.tr)";
        Size = new Size(1440, 900);
        MinimumSize = new Size(1024, 680);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;

        try
        {
            using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LineAssist.app_icon.ico");
            if (iconStream != null)
                Icon = new Icon(iconStream);
        }
        catch { }

        // Alt İnce DevExpress Durum & Yardımcı Araç Çubuğu (Ufak, ana akışı etkilemeyen yardımcı bar)
        var bottomBar = new PanelControl
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            Padding = new Padding(10, 4, 10, 4)
        };

        _statusLabel = new LabelControl
        {
            Text = "🟢 LINE ASSIST Masaüstü Uygulaması Aktif  |  lineassist.com.tr  |  Sürüm v1.1.2",
            AutoSizeMode = LabelAutoSizeMode.None,
            Dock = DockStyle.Fill,
            Appearance = { TextOptions = { VAlignment = DevExpress.Utils.VertAlignment.Center } }
        };

        var btnAbout = new SimpleButton
        {
            Text = "Sistem Durumu & Hakkında",
            Dock = DockStyle.Right,
            Width = 175
        };
        btnAbout.Click += (_, _) =>
        {
            using var dlg = new SystemStatusDialog(_contentRootPath, _appHostUrl);
            dlg.ShowDialog(this);
        };

        var spacer = new Panel { Dock = DockStyle.Right, Width = 8 };

        var btnReload = new SimpleButton
        {
            Text = "Ekranı Yenile",
            Dock = DockStyle.Right,
            Width = 105
        };
        btnReload.Click += (_, _) =>
        {
            if (_webView.CoreWebView2 != null)
                _webView.Reload();
        };

        bottomBar.Controls.Add(_statusLabel);
        bottomBar.Controls.Add(spacer);
        bottomBar.Controls.Add(btnReload);
        bottomBar.Controls.Add(btnAbout);

        // Açılış Yükleme Ekranı (DevExpress PanelControl + ProgressBarControl)
        _splashPanel = new PanelControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
        };
        var lblLoading = new LabelControl
        {
            Text = "LINE ASSIST v1.1.2 Masaüstü Uygulaması Başlatılıyor...",
            AutoSizeMode = LabelAutoSizeMode.None,
            Dock = DockStyle.Fill,
            Appearance =
            {
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                TextOptions =
                {
                    HAlignment = DevExpress.Utils.HorzAlignment.Center,
                    VAlignment = DevExpress.Utils.VertAlignment.Center
                }
            }
        };
        _splashPanel.Controls.Add(lblLoading);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(241, 245, 249),
            Visible = false
        };

        Controls.Add(_webView);
        Controls.Add(_splashPanel);
        Controls.Add(bottomBar);

        Load += async (_, _) => await InitializeDesktopWebViewAsync();
    }

    private async Task InitializeDesktopWebViewAsync()
    {
        try
        {
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LineAssist",
                "DesktopRuntime");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            _webView.CoreWebView2.Settings.IsZoomControlEnabled = true;

            _webView.CoreWebView2.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind == CoreWebView2PermissionKind.Geolocation)
                    args.State = CoreWebView2PermissionState.Allow;
            };

            _webView.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (args.Uri.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ||
                    args.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = args.Uri, UseShellExecute = true });
                    }
                    catch { }
                }
            };

            _webView.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                if (_splashPanel.Visible)
                {
                    _splashPanel.Visible = false;
                    _webView.Visible = true;
                }
            };

            _webView.CoreWebView2.Navigate(_appHostUrl);
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show(
                this,
                "Masaüstü arayüz bileşeni başlatılamadı:\n" + ex.Message,
                "LINE ASSIST Başlatma Hatası",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
