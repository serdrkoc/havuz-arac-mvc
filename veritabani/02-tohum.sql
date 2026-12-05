/*
  Havuz Aracı Takip — başlangıç verisi

  01-sema.sql'den SONRA, boş veritabanında bir kez çalıştırılır.

  Şifreler burada YOK: SifreHash NULL bırakılır. Uygulama ilk açılışta,
  şifresi olmayan kullanıcılar için yapılandırmadaki başlangıç şifresinden
  (Tohum:BaslangicSifresi — depoda değil, kullanıcı sırlarında / Azure uygulama
  ayarında) özet üretir. Böylece depoda ne şifre ne de şifre özeti bulunur.

  Haftalık takvim (Atama) burada üretilmez: rotasyon sırasından uygulama
  üretir (Servisler/RotasyonServisi.cs).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO dbo.Rol (Id, Kod, Ad) VALUES
    (1, 'FiloYoneticisi', N'Filo Yöneticisi'),
    (2, 'Surucu',         N'Sürücü'),
    (3, 'Izleyici',       N'İzleyici');

-- Rotasyon (devir zinciri): Muhammet → Bekir → Serdar → Seydi → (Muhammet)
-- Barış izleyicidir: uygulamayı görür, aracı kullanmaz, rotasyonda değildir.
INSERT INTO dbo.Kullanici (AdSoyad, Eposta, RolId, RotasyonSirasi, Aktif, KayitTarihi) VALUES
    (N'Muhammet Düzenli', N'muhammet.duzenli@dtechcloud.com', 2, 1,    1, '2026-08-25T13:00:00'),
    (N'Bekir Bilgin',     N'bekir.bilgin@dtechcloud.com',     2, 2,    1, '2026-08-25T13:00:00'),
    (N'Serdar Koç',       N'serdar.koc@dtechcloud.com',       1, 3,    1, '2026-08-25T13:00:00'),
    (N'Seydi Çıplak',     N'seydi.ciplak@dtechcloud.com',     2, 4,    1, '2026-08-25T13:00:00'),
    (N'Barış Öztürk',     N'baris.ozturk@dtechcloud.com',     3, NULL, 1, '2026-09-02T10:00:00');

INSERT INTO dbo.Arac (Plaka, MarkaModel, GuncelKm, Aktif) VALUES
    (N'34 NTB 648', N'Opel Corsa', 0, 1);

COMMIT TRANSACTION;
