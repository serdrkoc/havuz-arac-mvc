using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Data;

/// <summary>
/// Üretilen <see cref="HavuzAracContext"/>'e elle eklenen ayarlar.
///
/// HavuzAracContext.cs veritabanından ÜRETİLİR ve yeniden üretimde üzerine
/// yazılır; bu yüzden ek davranış bu "partial" dosyada durur.
/// </summary>
public partial class HavuzAracContext
{
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        // TUZAK: Aktif sütununun veritabanı varsayılanı 1 (true). EF, bool'un
        // C# varsayılanı olan false'u "değer verilmedi" sayar ve INSERT'e
        // hiç koymaz — sonuç olarak "pasif" eklenen kayıt veritabanında
        // AKTİF olur. ValueGeneratedNever ile EF değeri her zaman gönderir.
        modelBuilder.Entity<Models.Varliklar.Arac>().Property(e => e.Aktif).ValueGeneratedNever();
        modelBuilder.Entity<Models.Varliklar.Kullanici>().Property(e => e.Aktif).ValueGeneratedNever();
    }
}
