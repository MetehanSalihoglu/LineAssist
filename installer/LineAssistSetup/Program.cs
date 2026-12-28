using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;

namespace LineAssistSetup;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var form = new SetupWizardForm();

        // Otomatik ekran görüntüsü modu (--screenshot <path>) rapor dokümantasyonu için
        if (args.Length >= 2 && args[0] == "--screenshot")
        {
            string outPath = args[1];
            form.Shown += async (_, _) =>
            {
                await System.Threading.Tasks.Task.Delay(400);
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                bmp.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
                form.Close();
            };
        }

        Application.Run(form);
    }
}

public class SetupWizardForm : Form
{
    private readonly TextBox _txtInstallPath;
    private readonly CheckBox _chkDesktopShortcut;
    private readonly CheckBox _chkLaunchAfter;
    private readonly ProgressBar _progressBar;
    private readonly Label _lblStatus;
    private readonly Button _btnInstall;

    public SetupWizardForm()
    {
        Text = "LINE ASSIST Kurulum Sihirbazı v1.1.2 — lineassist.com.tr";
        Size = new Size(620, 440);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(244, 247, 251);

        // Üst Kurumsal Başlık Bandı
        var headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 96,
            BackColor = Color.FromArgb(10, 54, 90)
        };

        var picLogo = new PictureBox
        {
            Size = new Size(64, 64),
            Location = new Point(22, 16),
            BackColor = Color.White,
            SizeMode = PictureBoxSizeMode.Zoom,
            Padding = new Padding(4)
        };

        using (var logoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LineAssistSetup.logo.png"))
        {
            if (logoStream != null)
                picLogo.Image = Image.FromStream(logoStream);
        }

        var lblTitle = new Label
        {
            Text = "LINE ASSIST v1.1.2 — Kurulum Sihirbazı",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(102, 20)
        };

        var lblSub = new Label
        {
            Text = "7/24 Akıllı Oto Kurtarma ve Filo Yönetim Platformu • https://lineassist.com.tr",
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            AutoSize = true,
            Location = new Point(104, 52)
        };

        headerPanel.Controls.Add(picLogo);
        headerPanel.Controls.Add(lblTitle);
        headerPanel.Controls.Add(lblSub);
        Controls.Add(headerPanel);

        // Kurulum Dizini Seçimi
        var lblDir = new Label
        {
            Text = "Kurulum Klasörü:",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(10, 54, 90),
            AutoSize = true,
            Location = new Point(24, 118)
        };

        string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LineAssist");
        _txtInstallPath = new TextBox
        {
            Text = defaultDir,
            Font = new Font("Segoe UI", 9.5F),
            Size = new Size(445, 27),
            Location = new Point(24, 142)
        };

        var btnBrowse = new Button
        {
            Text = "Gözat...",
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Size = new Size(96, 28),
            Location = new Point(480, 141),
            BackColor = Color.White
        };
        btnBrowse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = _txtInstallPath.Text };
            if (dlg.ShowDialog() == DialogResult.OK)
                _txtInstallPath.Text = Path.Combine(dlg.SelectedPath, "LineAssist");
        };

        _chkDesktopShortcut = new CheckBox
        {
            Text = "Masaüstünde LINE ASSIST kısayolu oluştur",
            Checked = true,
            Font = new Font("Segoe UI", 9.5F),
            AutoSize = true,
            Location = new Point(24, 188)
        };

        _chkLaunchAfter = new CheckBox
        {
            Text = "Kurulum tamamlandığında LINE ASSIST uygulamasını başlat",
            Checked = true,
            Font = new Font("Segoe UI", 9.5F),
            AutoSize = true,
            Location = new Point(24, 218)
        };

        _lblStatus = new Label
        {
            Text = "Kuruluma hazır. ' Şimdi Kur ' butonuna tıklayarak kurulumu başlatabilirsiniz.",
            Font = new Font("Segoe UI", 9F),
            ForeColor = Color.FromArgb(71, 85, 105),
            AutoSize = true,
            Location = new Point(24, 265)
        };

        _progressBar = new ProgressBar
        {
            Location = new Point(24, 290),
            Size = new Size(552, 22),
            Minimum = 0,
            Maximum = 100,
            Value = 0
        };

        _btnInstall = new Button
        {
            Text = "Şimdi Kur (Install)",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            BackColor = Color.FromArgb(234, 88, 12),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Size = new Size(185, 40),
            Location = new Point(275, 336),
            Cursor = Cursors.Hand
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += OnInstallClicked;

        var btnCancel = new Button
        {
            Text = "Kapat",
            Font = new Font("Segoe UI", 9.5F),
            Size = new Size(105, 40),
            Location = new Point(471, 336),
            BackColor = Color.White
        };
        btnCancel.Click += (_, _) => Close();

        Controls.AddRange([lblDir, _txtInstallPath, btnBrowse, _chkDesktopShortcut, _chkLaunchAfter, _lblStatus, _progressBar, _btnInstall, btnCancel]);
    }

    private void OnInstallClicked(object? sender, EventArgs e)
    {
        try
        {
            _btnInstall.Enabled = false;
            string targetDir = _txtInstallPath.Text.Trim();
            Directory.CreateDirectory(targetDir);

            _lblStatus.Text = "Uygulama paketleri ve veritabanı bileşenleri çıkartılıyor...";
            _progressBar.Value = 35;
            Application.DoEvents();

            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LineAssistSetup.payload.zip");
            if (stream == null)
                throw new InvalidOperationException("Kurulum paketi (payload.zip) bulunamadı.");

            string tempZip = Path.Combine(Path.GetTempPath(), $"lineassist_payload_{Guid.NewGuid():N}.zip");
            using (var fs = File.Create(tempZip))
            {
                stream.CopyTo(fs);
            }

            _progressBar.Value = 70;
            Application.DoEvents();

            ZipFile.ExtractToDirectory(tempZip, targetDir, overwriteFiles: true);
            File.Delete(tempZip);

            string exePath = Path.Combine(targetDir, "LineAssist.exe");
            if (_chkDesktopShortcut.Checked && File.Exists(exePath))
            {
                CreateWindowsShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "LINE ASSIST.lnk"),
                    exePath,
                    targetDir);
            }

            _progressBar.Value = 100;
            _lblStatus.Text = "Kurulum başarıyla tamamlandı!";
            MessageBox.Show("LINE ASSIST bilgisayarınıza başarıyla kuruldu!", "Kurulum Tamamlandı", MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (_chkLaunchAfter.Checked && File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
            }

            Close();
        }
        catch (Exception ex)
        {
            _btnInstall.Enabled = true;
            MessageBox.Show("Kurulum sırasında hata oluştu: " + ex.Message, "Kurulum Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void CreateWindowsShortcut(string shortcutPath, string targetExe, string workingDir)
    {
        string psCommand = $"$ws = New-Object -ComObject WScript.Shell; $s = $ws.CreateShortcut('{shortcutPath.Replace("'", "''")}'); $s.TargetPath = '{targetExe.Replace("'", "''")}'; $s.WorkingDirectory = '{workingDir.Replace("'", "''")}'; $s.Description = 'LINE ASSIST Oto Kurtarma Platformu'; $s.Save()";
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{psCommand}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        })?.WaitForExit(4000);
    }
}
