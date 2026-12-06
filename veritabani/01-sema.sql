/*
  Havuz Aracı Takip — veritabanı şeması (SQL Server / Azure SQL)

  YAKLAŞIM: DATABASE-FIRST
  Bu betik önce çalıştırılır. C# model sınıfları ve DbContext daha sonra
  bu tablolardan `dotnet ef dbcontext scaffold` ile ÜRETİLİR
  (bkz. README → "Modelleri yeniden üretmek"). Kodda migration yoktur.

  TARİH/SAAT: DATETIME2 sütunları Türkiye saatini (UTC+3) tutar. Uygulama
  sunucusu UTC'de çalışsa da çeviriyi uygulama yapar (Altyapi/Saat.cs).

  SABİT DEĞER LİSTELERİ: Rol ayrı bir tablodur (yetkilendirmenin temeli).
  Yakıt, temizlik, durum gibi küçük ve değişmeyen listeler CHECK kısıtıyla
  sütunda tutulur — her biri için ayrı tablo, şemayı kalabalıklaştırırdı.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

------------------------------------------------------------------------ Rol
-- Kod: yetki kontrolünde kullanılan sabit ad ([Authorize(Roles = "...")]).
-- Ad : ekranda gösterilen Türkçe ad.
CREATE TABLE dbo.Rol (
    Id   TINYINT      NOT NULL CONSTRAINT PK_Rol PRIMARY KEY,
    Kod  VARCHAR(20)  NOT NULL CONSTRAINT UQ_Rol_Kod UNIQUE,
    Ad   NVARCHAR(50) NOT NULL
);

------------------------------------------------------------------ Kullanici
-- SifreHash NULL olabilir: tohum verisiyle eklenen ekip üyelerinin şifresi
-- ilk açılışta yapılandırmadaki başlangıç şifresinden üretilir. Şifre hiçbir
-- zaman düz metin tutulmaz.
--
-- RotasyonSirasi NULL ise kişi rotasyonda değildir (ör. İzleyici). Bu bilgi
-- rolden ayrıdır: izinli bir sürücü de Aktif = 0 olabilir ama hâlâ sürücüdür.
CREATE TABLE dbo.Kullanici (
    Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Kullanici PRIMARY KEY,
    AdSoyad         NVARCHAR(100) NOT NULL,
    Eposta          NVARCHAR(256) NOT NULL CONSTRAINT UQ_Kullanici_Eposta UNIQUE,
    SifreHash       NVARCHAR(256) NULL,
    RolId           TINYINT       NOT NULL CONSTRAINT FK_Kullanici_Rol REFERENCES dbo.Rol(Id),
    RotasyonSirasi  TINYINT       NULL,
    Aktif           BIT           NOT NULL CONSTRAINT DF_Kullanici_Aktif DEFAULT (1),
    KayitTarihi     DATETIME2(0)  NOT NULL,
    SonGirisTarihi  DATETIME2(0)  NULL,
    CONSTRAINT CK_Kullanici_RotasyonSirasi CHECK (RotasyonSirasi IS NULL OR RotasyonSirasi >= 1)
);

----------------------------------------------------------------------- Arac
-- Havuzda aynı anda TEK araç kullanılır; araç değişirse eskisi pasife alınır
-- ve geçmiş tutanaklar eski araca bağlı kalır. "En fazla bir aktif araç"
-- kuralını veritabanı kendisi korur: aşağıdaki filtreli tekil indeks.
CREATE TABLE dbo.Arac (
    Id          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Arac PRIMARY KEY,
    Plaka       NVARCHAR(15)  NOT NULL CONSTRAINT UQ_Arac_Plaka UNIQUE,
    MarkaModel  NVARCHAR(100) NOT NULL,
    ModelYili   SMALLINT      NULL,
    GuncelKm    INT           NOT NULL CONSTRAINT DF_Arac_GuncelKm DEFAULT (0),
    Aktif       BIT           NOT NULL CONSTRAINT DF_Arac_Aktif DEFAULT (1),
    CONSTRAINT CK_Arac_GuncelKm  CHECK (GuncelKm >= 0),
    CONSTRAINT CK_Arac_ModelYili CHECK (ModelYili IS NULL OR ModelYili BETWEEN 1990 AND 2100)
);
CREATE UNIQUE INDEX UX_Arac_TekAktif ON dbo.Arac(Aktif) WHERE Aktif = 1;

---------------------------------------------------------------------- Atama
-- Haftalık rotasyon takvimi. Her hafta Pazartesi 18:00'de başlar.
--
-- PlanlananSurucuId takasla DEĞİŞMEZ: haftanın kimin hakkı olduğunun izidir.
-- FiiliSurucuId aracı gerçekten kullanan kişidir (takasta değişen budur).
-- TakasAtamaId, karşılıklı takasta öbür haftayı gösterir.
CREATE TABLE dbo.Atama (
    Id                 INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Atama PRIMARY KEY,
    HaftaBaslangic     DATETIME2(0)  NOT NULL CONSTRAINT UQ_Atama_HaftaBaslangic UNIQUE,
    HaftaBitis         DATETIME2(0)  NOT NULL,
    PlanlananSurucuId  INT           NOT NULL CONSTRAINT FK_Atama_PlanlananSurucu REFERENCES dbo.Kullanici(Id),
    FiiliSurucuId      INT           NULL     CONSTRAINT FK_Atama_FiiliSurucu     REFERENCES dbo.Kullanici(Id),
    Durum              VARCHAR(15)   NOT NULL CONSTRAINT DF_Atama_Durum DEFAULT ('Planlandi'),
    TakasAtamaId       INT           NULL     CONSTRAINT FK_Atama_TakasAtama      REFERENCES dbo.Atama(Id),
    TakasNedeni        VARCHAR(15)   NULL,
    TakasAciklama      NVARCHAR(500) NULL,
    CONSTRAINT CK_Atama_Tarih  CHECK (HaftaBitis > HaftaBaslangic),
    CONSTRAINT CK_Atama_Durum  CHECK (Durum IN ('Planlandi', 'TakasEdildi', 'Kullanilmadi', 'KayitOncesi')),
    CONSTRAINT CK_Atama_TakasNedeni CHECK (TakasNedeni IS NULL OR TakasNedeni IN ('Izin', 'Seyahat', 'Hastalik', 'Diger'))
);

--------------------------------------------------------------- Musaitsizlik
-- Sürücünün aracı alamayacağı tarih aralığı (izin, seyahat...). Takvim bu
-- kayıtlarla çakışan haftaları uyarı olarak gösterir.
CREATE TABLE dbo.Musaitsizlik (
    Id               INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Musaitsizlik PRIMARY KEY,
    KullaniciId      INT           NOT NULL CONSTRAINT FK_Musaitsizlik_Kullanici REFERENCES dbo.Kullanici(Id),
    BaslangicTarihi  DATE          NOT NULL,
    BitisTarihi      DATE          NOT NULL,
    Neden            VARCHAR(15)   NOT NULL,
    Aciklama         NVARCHAR(500) NULL,
    OlusturmaTarihi  DATETIME2(0)  NOT NULL,
    CONSTRAINT CK_Musaitsizlik_Tarih CHECK (BitisTarihi >= BaslangicTarihi),
    CONSTRAINT CK_Musaitsizlik_Neden CHECK (Neden IN ('Izin', 'Seyahat', 'Hastalik', 'Diger'))
);
CREATE INDEX IX_Musaitsizlik_Kullanici ON dbo.Musaitsizlik(KullaniciId, BaslangicTarihi);

-------------------------------------------------------------------- Tutanak
-- Araç devir teslim kaydı. Aracı DEVREDEN kişi tutanağı açar (fotoğrafları
-- çeker, km'yi yazar), DEVRALAN onaylar. Yaşam döngüsü:
--   OnayBekliyor  → karşı tarafın onayını bekler; bu sürede oluşturan kişi
--                   tutanağı düzenleyebilir veya silebilir
--   Tamamlandi    → artık DEĞİŞTİRİLEMEZ; hata varsa Duzeltme tutanağı açılır
--
-- Tip: Acilis (ilk kayıt, devreden yok), Devir, Duzeltme (filo yöneticisinin
-- açtığı idari kayıt; onay gerektirmez, açıldığı anda tamamdır).
CREATE TABLE dbo.Tutanak (
    Id                   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Tutanak PRIMARY KEY,
    TutanakNo            INT            NOT NULL CONSTRAINT UQ_Tutanak_TutanakNo UNIQUE,
    Tip                  VARCHAR(10)    NOT NULL,
    AracId               INT            NOT NULL CONSTRAINT FK_Tutanak_Arac       REFERENCES dbo.Arac(Id),
    AtamaId              INT            NOT NULL CONSTRAINT FK_Tutanak_Atama      REFERENCES dbo.Atama(Id),
    DevredenId           INT            NULL     CONSTRAINT FK_Tutanak_Devreden   REFERENCES dbo.Kullanici(Id),
    DevralanId           INT            NOT NULL CONSTRAINT FK_Tutanak_Devralan   REFERENCES dbo.Kullanici(Id),
    OlusturanId          INT            NOT NULL CONSTRAINT FK_Tutanak_Olusturan  REFERENCES dbo.Kullanici(Id),
    DevirTarihi          DATETIME2(0)   NOT NULL,
    Km                   INT            NOT NULL,
    YakitSeviyesi        VARCHAR(10)    NOT NULL,
    TemizlikDurumu       VARCHAR(20)    NOT NULL,
    HasarVarMi           BIT            NOT NULL CONSTRAINT DF_Tutanak_HasarVarMi DEFAULT (0),
    HasarAciklama        NVARCHAR(1000) NULL,
    Notlar               NVARCHAR(1000) NULL,
    Durum                VARCHAR(15)    NOT NULL CONSTRAINT DF_Tutanak_Durum DEFAULT ('OnayBekliyor'),
    DevredenOnayTarihi   DATETIME2(0)   NULL,
    DevralanOnayTarihi   DATETIME2(0)   NULL,
    DuzeltilenTutanakId  INT            NULL     CONSTRAINT FK_Tutanak_Duzeltilen REFERENCES dbo.Tutanak(Id),
    DuzeltmeGerekcesi    NVARCHAR(500)  NULL,
    KayitZamani          DATETIME2(0)   NOT NULL,
    CONSTRAINT CK_Tutanak_Km        CHECK (Km >= 0),
    CONSTRAINT CK_Tutanak_Tip       CHECK (Tip IN ('Acilis', 'Devir', 'Duzeltme')),
    CONSTRAINT CK_Tutanak_Yakit     CHECK (YakitSeviyesi IN ('Bos', 'Ceyrek', 'Yarim', 'UcCeyrek', 'Full')),
    CONSTRAINT CK_Tutanak_Temizlik  CHECK (TemizlikDurumu IN ('Temiz', 'Normal', 'KirliYikamaGerekli')),
    CONSTRAINT CK_Tutanak_Durum     CHECK (Durum IN ('OnayBekliyor', 'Tamamlandi')),
    -- Tamamlanan Devir/Açılışta tarafların onayı vardır (Açılışta devreden
    -- olmadığı için yalnızca devralan). Düzeltme onay gerektirmez.
    CONSTRAINT CK_Tutanak_Onaylar   CHECK (Durum <> 'Tamamlandi' OR Tip = 'Duzeltme'
                                           OR (DevralanOnayTarihi IS NOT NULL AND (DevredenId IS NULL OR DevredenOnayTarihi IS NOT NULL))),
    -- Kişi aracı kendine devredemez
    CONSTRAINT CK_Tutanak_Taraflar  CHECK (DevredenId IS NULL OR DevredenId <> DevralanId),
    -- Açılışta devreden yoktur; Devirde mutlaka vardır (Düzeltme, düzelttiği kaydı izler)
    CONSTRAINT CK_Tutanak_Acilis    CHECK (Tip <> 'Acilis' OR DevredenId IS NULL),
    CONSTRAINT CK_Tutanak_Devir     CHECK (Tip <> 'Devir'  OR DevredenId IS NOT NULL),
    -- Düzeltilen tutanak yalnızca Duzeltme tipinde dolu olur
    CONSTRAINT CK_Tutanak_Duzeltme  CHECK ((Tip = 'Duzeltme' AND DuzeltilenTutanakId IS NOT NULL) OR (Tip <> 'Duzeltme' AND DuzeltilenTutanakId IS NULL)),
    -- Hasar işaretlendiyse açıklama zorunlu. IS NOT NULL şart: CHECK, sonucu
    -- "bilinmiyor" (NULL) olan koşulu GEÇİRİR; LEN(NULL) > 0 tek başına yetmez.
    CONSTRAINT CK_Tutanak_Hasar     CHECK (HasarVarMi = 0 OR (HasarAciklama IS NOT NULL AND LEN(HasarAciklama) > 0))
);
CREATE INDEX IX_Tutanak_Atama ON dbo.Tutanak(AtamaId);

------------------------------------------------------------------- Fotograf
-- Tutanak fotoğrafları. Dosya veritabanında (VARBINARY) saklanır: uygulama
-- sunucusunda kalıcı dosya yönetimi gerekmez, yedek tek yerden alınır.
-- Sha256, fotoğrafın sonradan değiştirilmediğini doğrulamak içindir.
-- Tutanak silinirse (yalnızca onay bekleyen silinebilir) fotoğrafları da silinir.
CREATE TABLE dbo.Fotograf (
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Fotograf PRIMARY KEY,
    TutanakId      INT            NOT NULL CONSTRAINT FK_Fotograf_Tutanak REFERENCES dbo.Tutanak(Id) ON DELETE CASCADE,
    Konum          VARCHAR(20)    NOT NULL,
    IcerikTuru     VARCHAR(50)    NOT NULL,
    Icerik         VARBINARY(MAX) NOT NULL,
    Boyut          INT            NOT NULL,
    Sha256         CHAR(64)       NOT NULL,
    YuklemeTarihi  DATETIME2(0)   NOT NULL,
    CONSTRAINT CK_Fotograf_Konum CHECK (Konum IN ('on', 'arka', 'sol', 'sag', 'km-gostergesi', 'yakit-gostergesi', 'hasar')),
    CONSTRAINT CK_Fotograf_Boyut CHECK (Boyut > 0)
);
-- Hasar fotoğrafı birden çok olabilir; diğer konumların her biri tutanakta bir kez.
CREATE UNIQUE INDEX UX_Fotograf_TutanakKonum ON dbo.Fotograf(TutanakId, Konum) WHERE Konum <> 'hasar';

------------------------------------------------------------- SifreSifirlama
-- "Şifremi unuttum": kullanıcıya e-postayla tek kullanımlık bağlantı gider.
-- Bağlantıdaki anahtarın KENDİSİ saklanmaz, yalnızca SHA-256 özeti tutulur:
-- veritabanı ele geçse bile buradan geçerli bir bağlantı üretilemez.
--   SonGecerlilik  → bağlantı bu andan sonra işe yaramaz (30 dakika)
--   KullanimTarihi → dolu ise bağlantı kullanılmıştır, ikinci kez çalışmaz
-- Kullanıcı silinirse sıfırlama kayıtları da silinir.
CREATE TABLE dbo.SifreSifirlama (
    Id               INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SifreSifirlama PRIMARY KEY,
    KullaniciId      INT          NOT NULL CONSTRAINT FK_SifreSifirlama_Kullanici REFERENCES dbo.Kullanici(Id) ON DELETE CASCADE,
    AnahtarOzeti     CHAR(64)     NOT NULL CONSTRAINT UQ_SifreSifirlama_AnahtarOzeti UNIQUE,
    OlusturmaTarihi  DATETIME2(0) NOT NULL,
    SonGecerlilik    DATETIME2(0) NOT NULL,
    KullanimTarihi   DATETIME2(0) NULL,
    CONSTRAINT CK_SifreSifirlama_Sure     CHECK (SonGecerlilik > OlusturmaTarihi),
    CONSTRAINT CK_SifreSifirlama_Kullanim CHECK (KullanimTarihi IS NULL OR KullanimTarihi >= OlusturmaTarihi)
);
-- "Son 15 dakikada kaç istek geldi" sorgusu için
CREATE INDEX IX_SifreSifirlama_Kullanici ON dbo.SifreSifirlama(KullaniciId, OlusturmaTarihi);

COMMIT TRANSACTION;
