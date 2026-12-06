using System.Globalization;
using System.Threading.RateLimiting;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ------------------------------------------------------------- veritabanı
// Bağlantı dizesinde ŞİFRE YOK: yerelde `az login` kimliği, Azure'da
// uygulamanın yönetilen kimliği (Managed Identity) kullanılır.
builder.Services.AddDbContext<HavuzAracContext>(secenek =>
    secenek.UseSqlServer(
        builder.Configuration.GetConnectionString("HavuzArac"),
        // Sunucusuz veritabanı 1 saat boşta kalınca uyur; uyanması bir
        // dakikayı bulabilir. EF bu sürede artan aralıklarla (1, 3, 7, 15,
        // 20... sn; toplam ~2 dk) yeniden dener, kullanıcı hata görmez.
        sql => sql.EnableRetryOnFailure(maxRetryCount: 8, maxRetryDelay: TimeSpan.FromSeconds(20), errorNumbersToAdd: null)));

// ------------------------------------------------------- uygulama servisleri
builder.Services.AddSingleton<SifreServisi>();
builder.Services.AddScoped<RotasyonServisi>();
builder.Services.AddScoped<TutanakServisi>();
builder.Services.AddScoped<PanelServisi>();
builder.Services.AddScoped<SifreSifirlamaServisi>();

// E-posta: istek kuyruğa bırakır, arka plan servisi gönderir (Servisler/EpostaServisi.cs)
builder.Services.AddSingleton<EpostaKuyrugu>();
builder.Services.AddHostedService<EpostaGondericisi>();

// "Şifremi unuttum" formları kötüye kullanılmasın: aynı IP'den 15 dakikada en fazla 10 istek
builder.Services.AddRateLimiter(secenek =>
{
    secenek.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    secenek.AddPolicy(HavuzArac.Controllers.HesapController.SifirlamaSiniri, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "bilinmiyor",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));
});

// ---------------------------------------- kimlik doğrulama (authentication)
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(secenek =>
    {
        secenek.LoginPath = "/Hesap/Giris";
        secenek.LogoutPath = "/Hesap/Cikis";
        secenek.AccessDeniedPath = "/Hesap/ErisimReddedildi";
        secenek.Cookie.Name = "HavuzArac.Oturum";
        secenek.Cookie.HttpOnly = true;                       // JavaScript çereze erişemez
        secenek.Cookie.SameSite = SameSiteMode.Lax;
        secenek.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;                      // canlıda yalnızca HTTPS
        secenek.ExpireTimeSpan = TimeSpan.FromHours(8);
        secenek.SlidingExpiration = true;

        // Her istekte kullanıcının hâlâ aktif ve rolünün aynı olduğunu doğrula
        secenek.Events.OnValidatePrincipal = OturumServisi.OturumuDogrulaAsync;

        // AJAX isteğinde giriş sayfasına yönlendirmek anlamsız: 401/403 dön
        secenek.Events.OnRedirectToLogin = baglam => AjaxIseDurumKodu(baglam.HttpContext, baglam.RedirectUri, 401);
        secenek.Events.OnRedirectToAccessDenied = baglam => AjaxIseDurumKodu(baglam.HttpContext, baglam.RedirectUri, 403);
    });

static Task AjaxIseDurumKodu(HttpContext http, string yonlendirme, int kod)
{
    if (http.Request.Headers.XRequestedWith == "XMLHttpRequest")
        http.Response.StatusCode = kod;
    else
        http.Response.Redirect(yonlendirme);
    return Task.CompletedTask;
}

// AJAX istekleri CSRF anahtarını bu başlıkta gönderir (wwwroot/js/site.js)
builder.Services.AddAntiforgery(secenek => secenek.HeaderName = "RequestVerificationToken");

builder.Services.AddControllersWithViews(secenek =>
{
    // YETKİLENDİRME VARSAYILANI: bütün controller'lar giriş ister. Giriş
    // gerektirmeyen birkaç eylem [AllowAnonymous] ile açıkça işaretlenir.
    // Yeni eklenen bir sayfa "unutularak" herkese açık kalamaz.
    secenek.Filters.Add(new AuthorizeFilter());

    // Her POST/PUT/DELETE isteğinde CSRF anahtarı doğrulanır
    secenek.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

// Razor varsayılan olarak ASCII dışı harfleri kodlar (ı → &#x131;). Türkçe
// harfler sayfa kaynağında okunur kalsın; <, >, &, " yine kodlanır (XSS koruması sürer).
builder.Services.Configure<WebEncoderOptions>(secenek =>
    secenek.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var app = builder.Build();

// Yalnızca geliştirmede: devir akışını denemek için saat ileri alınabilir (bkz. Altyapi/Saat.cs)
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<double>("Gelistirme:SaatKaydirmaSaat") is var kaydirma and not 0)
{
    Saat.Kaydirma = TimeSpan.FromHours(kaydirma);
    app.Logger.LogWarning("GELİŞTİRME: saat {Kaydirma} saat kaydırıldı, uygulamanın saati {Simdi}", kaydirma, Saat.Simdi);
}

// ------------------------------------------------------------ istek hattı
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Hata");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Hata/{0}");

app.UseHttpsRedirection();

// Tarih ve sayılar Türkçe biçimde (05.12.2026, 28.000 km)
var turkce = new CultureInfo("tr-TR");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(turkce),
    SupportedCultures = [turkce],
    SupportedUICultures = [turkce],
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Panel}/{action=Index}/{id?}")
    .WithStaticAssets();

await TohumServisi.BaslangicSifreleriniAtaAsync(app.Services);

app.Run();
