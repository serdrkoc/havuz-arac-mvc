namespace HavuzArac.Altyapi;

/// <summary>
/// Uygulamanın tek saat kaynağı: Türkiye saati.
///
/// NEDEN: Azure App Service sunucusu UTC'de çalışır. <c>DateTime.Now</c>
/// orada 3 saat geri döner ve "devir Pazartesi 18:00'de" kuralı 15:00'e
/// kayar. Veritabanı da Türkiye saatini tuttuğu için (bkz. 01-sema.sql)
/// her yer bu sınıfı kullanır, <c>DateTime.Now</c> kullanılmaz.
/// </summary>
public static class Saat
{
    private static readonly TimeZoneInfo Turkiye =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /// <summary>
    /// Yalnızca GELİŞTİRME ortamında, devir akışını Pazartesi'yi beklemeden
    /// denemek için saat ileri alınabilir (Program.cs, Gelistirme:SaatKaydirmaSaat).
    /// Canlı ortamda her zaman sıfırdır.
    /// </summary>
    internal static TimeSpan Kaydirma { get; set; } = TimeSpan.Zero;

    public static DateTime Simdi =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Turkiye) + Kaydirma;

    public static DateOnly Bugun => DateOnly.FromDateTime(Simdi);
}
