namespace HavuzArac.Altyapi;

/// <summary>
/// Rol kodları — veritabanındaki <c>Rol.Kod</c> değerleriyle birebir aynıdır
/// ve <c>[Authorize(Roles = ...)]</c> içinde kullanılır.
///
///   FiloYoneticisi : her şeyi yönetir (araç, kullanıcı, takvim, düzeltme)
///   Surucu         : rotasyondadır; tutanak açar/onaylar, müsaitsizlik girer
///   Izleyici       : yalnızca görür. Kayıt olan herkes izleyici başlar;
///                    yönetici sürücü yapana kadar hiçbir şeyi değiştiremez.
/// </summary>
public static class Roller
{
    public const string FiloYoneticisi = "FiloYoneticisi";
    public const string Surucu = "Surucu";
    public const string Izleyici = "Izleyici";

    /// <summary>Tutanak ve müsaitsizlik işlemleri yapabilenler.</summary>
    public const string SurucuVeYonetici = Surucu + "," + FiloYoneticisi;

    // Rol tablosundaki Id değerleri (02-tohum.sql)
    public const byte FiloYoneticisiId = 1;
    public const byte SurucuId = 2;
    public const byte IzleyiciId = 3;
}
