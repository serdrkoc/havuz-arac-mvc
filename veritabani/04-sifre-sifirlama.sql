/*
  Mevcut veritabanına "Şifremi unuttum" tablosunu ekler.

  Yeni kurulumda gerekmez: aynı tablo 01-sema.sql'de de vardır. Bu betik,
  01-sema.sql'i daha önce çalıştırmış bir veritabanını güncellemek içindir
  ve tekrar çalıştırılırsa bir şey yapmaz.

  Sonra modeller yeniden üretilir: veritabani/modelleri-uret.ps1
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.SifreSifirlama', N'U') IS NULL
BEGIN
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
    CREATE INDEX IX_SifreSifirlama_Kullanici ON dbo.SifreSifirlama(KullaniciId, OlusturmaTarihi);
END;

COMMIT TRANSACTION;
