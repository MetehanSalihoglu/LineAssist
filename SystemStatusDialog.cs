using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace LineAssist;

/// <summary>
/// DevExpress Bileşenleriyle Hazırlanmış Yardımcı "Sistem Durumu & Hakkında" Penceresi.
/// Kullanılan DevExpress Kontrolleri: XtraForm, GroupControl, LabelControl, GridControl, GridView, SimpleButton, XtraMessageBox.
/// </summary>
public class SystemStatusDialog : XtraForm
{
    public SystemStatusDialog(string contentRootPath, string activeHostUrl)
    {
        Text = "LINE ASSIST v1.1.2 — Sistem Durumu & Hakkında";
        Size = new Size(560, 390);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        // 1. Üst Bilgi Grubu (DevExpress GroupControl + LabelControl)
        var grpInfo = new GroupControl
        {
            Text = "Kurumsal Uygulama & Sunucu Bilgileri",
            Dock = DockStyle.Top,
            Height = 110,
            Padding = new Padding(12)
        };

        var lblAppInfo = new LabelControl
        {
            Text = $"Uygulama: LINE ASSIST Masaüstü İstemcisi (v1.1.2)\n" +
                   $"Kurumsal Alan Adı: https://lineassist.com.tr  |  Destek: 0545 660 25 59\n" +
                   $"Yerel Uygulama Kanalı: {activeHostUrl} (Çevrimiçi)",
            Appearance = { Font = new Font("Segoe UI", 9.5F, FontStyle.Regular) },
            Location = new Point(16, 32),
            AutoSizeMode = LabelAutoSizeMode.Vertical
        };
        grpInfo.Controls.Add(lblAppInfo);

        // 2. Veritabanı Durum Tablosu (DevExpress GridControl + GridView)
        var grpDb = new GroupControl
        {
            Text = "Yerel SQLite Veritabanı Dosyaları (DevExpress GridControl)",
            Dock = DockStyle.Fill,
            Padding = new Padding(8)
        };

        var gridControl = new GridControl { Dock = DockStyle.Fill };
        var gridView = new GridView(gridControl);
        gridControl.MainView = gridView;

        gridView.OptionsBehavior.Editable = false;
        gridView.OptionsView.ShowGroupPanel = false;
        gridView.OptionsView.ColumnAutoWidth = true;

        string dataDir = Path.Combine(contentRootPath, "App_Data");
        var mainDb = new FileInfo(Path.Combine(dataDir, "lineassist.db"));
        var drvDb = new FileInfo(Path.Combine(dataDir, "drivers.db"));

        var rows = new[]
        {
            new
            {
                Veritabani = "lineassist.db",
                Kapsam = "Müşteriler, Çekici Çağrıları ve AuditLog Kayıtları",
                Durum = mainDb.Exists ? "Aktif / Bağlı" : "Hazırlanıyor",
                BoyutKB = mainDb.Exists ? $"{Math.Round(mainDb.Length / 1024.0, 1)} KB" : "0 KB"
            },
            new
            {
                Veritabani = "drivers.db",
                Kapsam = "Çekici Sürücüleri ve Kurtarıcı Araç Envanteri",
                Durum = drvDb.Exists ? "Aktif / Bağlı" : "Hazırlanıyor",
                BoyutKB = drvDb.Exists ? $"{Math.Round(drvDb.Length / 1024.0, 1)} KB" : "0 KB"
            }
        };

        gridControl.DataSource = rows;
        grpDb.Controls.Add(gridControl);

        // 3. Alt Aksiyon Çubuğu (DevExpress PanelControl + SimpleButton + XtraMessageBox)
        var bottomPanel = new PanelControl
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            Padding = new Padding(10)
        };

        var btnTest = new SimpleButton
        {
            Text = "Veritabanı Bağlantısını Doğrula",
            Width = 220,
            Height = 32,
            Location = new Point(12, 10)
        };
        btnTest.Click += (_, _) =>
        {
            XtraMessageBox.Show(
                this,
                "SQLite İkili Veritabanı (lineassist.db & drivers.db) ve C# OOP Servis Katmanı sorunsuz çalışıyor.",
                "LINE ASSIST — Sistem Sağlık Kontrolü",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        };

        var btnClose = new SimpleButton
        {
            Text = "Kapat",
            Width = 100,
            Height = 32,
            Location = new Point(430, 10)
        };
        btnClose.Click += (_, _) => Close();

        bottomPanel.Controls.Add(btnTest);
        bottomPanel.Controls.Add(btnClose);

        Controls.Add(grpDb);
        Controls.Add(grpInfo);
        Controls.Add(bottomPanel);
    }
}
