using System.Security.Claims;

namespace HavuzArac.Altyapi;

/// <summary>Oturumdaki kullanıcının kimlik bilgilerine kısa yollar.</summary>
public static class KullaniciUzantilari
{
    public static int KullaniciId(this ClaimsPrincipal kullanici) =>
        int.Parse(kullanici.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? throw new InvalidOperationException("Oturumda kullanıcı kimliği yok."));

    public static int? KullaniciIdVeyaBos(this ClaimsPrincipal? kullanici) =>
        int.TryParse(kullanici?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool YoneticiMi(this ClaimsPrincipal kullanici) =>
        kullanici.IsInRole(Roller.FiloYoneticisi);

    /// <summary>Tutanak açabilir / onaylayabilir mi? (İzleyici değil)</summary>
    public static bool IslemYapabilir(this ClaimsPrincipal kullanici) =>
        kullanici.IsInRole(Roller.Surucu) || kullanici.IsInRole(Roller.FiloYoneticisi);
}
