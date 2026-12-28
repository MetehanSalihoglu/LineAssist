using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;
using LineAssist;
using LineAssist.Data;
using LineAssist.Services;
using LineAssist.Services.Notifications;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool headlessServerMode = args.Any(a =>
            a.Equals("--headless-server", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--no-browser", StringComparison.OrdinalIgnoreCase));

        string contentRoot = AppContext.BaseDirectory;
        string webRoot = Path.Combine(contentRoot, "wwwroot");
        if (!Directory.Exists(webRoot))
        {
            string devRoot = Directory.GetCurrentDirectory();
            if (Directory.Exists(Path.Combine(devRoot, "wwwroot")))
            {
                contentRoot = devRoot;
                webRoot = Path.Combine(devRoot, "wwwroot");
            }
        }

        // Masaüstü uygulama modunda dış ağa kapalı rastgele dinamik loopback portu seçilir; headless test modunda 5155 kullanılır
        string listenUrl = headlessServerMode
            ? "http://127.0.0.1:5155"
            : $"http://127.0.0.1:{GetFreeLoopbackPort()}";

        int urlArgIdx = Array.FindIndex(args, a => a.Equals("--urls", StringComparison.OrdinalIgnoreCase));
        if (urlArgIdx >= 0 && urlArgIdx + 1 < args.Length)
            listenUrl = args[urlArgIdx + 1];

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = contentRoot,
            WebRootPath = webRoot
        });

        builder.WebHost.UseUrls(listenUrl);
        builder.Logging.ClearProviders();

        builder.Services.AddControllers();
        builder.Services.AddSingleton<LineAssistSqliteRepository>();
        builder.Services.AddSingleton<InAppNotificationCenter>();
        builder.Services.AddSingleton<LineAssistDispatchService>();

        var app = builder.Build();

        // Güvenlik HTTP Başlıkları (Clickjacking, MIME Sniffing ve Referrer Koruması)
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
            ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            ctx.Response.Headers["X-XSS-Protection"] = "1; mode=block";
            await next();
        });

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();

        if (headlessServerMode)
        {
            app.Run();
            return;
        }

        // Arka planda gömülü uygulama motorunu başlat ve doğrudan gerçek Windows Masaüstü Uygulamasını aç
        app.StartAsync().GetAwaiter().GetResult();
        try
        {
            ApplicationConfiguration.Initialize();
            using var mainWindow = new DesktopMainWindow(listenUrl, contentRoot);
            Application.Run(mainWindow);
        }
        finally
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                app.StopAsync(cts.Token).GetAwaiter().GetResult();
            }
            catch { }
        }
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
