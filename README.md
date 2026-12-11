# Havuz Aracı Takip

Dört kişilik bir ekibin ortak kullandığı şirket aracının (havuz aracı) haftalık
rotasyonunu ve araç devir teslim tutanaklarını yöneten web uygulaması.

**BLM5227 Web Programlama** dönem projesi: ASP.NET Core MVC, veritabanı-önce
(Database-First) Entity Framework Core, Azure SQL, Tabler (Bootstrap 5) şablonu, jQuery ve AJAX.

## Ne yapar?

- **Takvim:** her hafta Pazartesi 18:00'de araç sıradaki sürücüye geçer. Filo
  yöneticisi iki haftanın sürücülerini takas edebilir ve takvimi uzatabilir.
- **Devir tutanağı:** aracı devreden kişi km, yakıt, temizlik, hasar ve altı
  zorunlu fotoğrafla (ön, arka, sol, sağ, km göstergesi, yakıt göstergesi)
  tutanak açar; devralan kişi onaylar. Onaylanan tutanak değiştirilemez, hata
  varsa yönetici **düzeltme tutanağı** açar.
- **Müsaitsizlik:** sürücüler izin/seyahat gibi tarih aralıklarını girer;
  takvim çakışan haftaları uyarı olarak gösterir.
- **Panel:** aracın kimde olduğu, sıradaki devir, bekleyen onaylar, geciken
  devirler ve sürücüler arasındaki kullanım dengesi.
- **Yönetim:** araç ve kullanıcı CRUD (yalnızca filo yöneticisi).
- **Şifremi unuttum:** kullanıcı e-postasına gelen 30 dakika geçerli, tek
  kullanımlık bağlantıyla şifresini kendisi sıfırlar.

## Teknoloji

| Katman | Kullanılan |
|---|---|
| Uygulama çatısı | ASP.NET Core MVC, .NET 10 |
| Veri erişimi | Entity Framework Core 10 — **Database-First** (`dotnet ef dbcontext scaffold`) |
| Veritabanı | Azure SQL Database (SQL Server) |
| Arayüz | Razor görünümleri, [Tabler](https://github.com/tabler/tabler) 1.8 yönetim paneli şablonu (Bootstrap 5 tabanlı, MIT) üzerine lacivert/mavi tema: lacivert yan menü, görsel zeminli panel bandı ve giriş sayfaları, kartlar; ikonlar [Tabler Icons](https://tabler.io/icons) (MIT) satır içi SVG |
| İstemci | jQuery, AJAX, DOM işlemleri, `<canvas>` ile fotoğraf küçültme |
| Kimlik doğrulama | Çerez (cookie) tabanlı; şifreler `PasswordHasher` (PBKDF2) ile özetlenir |
| E-posta | Azure Communication Services (şifre sıfırlama bağlantısı) |
| Yayın | Azure App Service (Linux), Managed Identity ile veritabanı ve e-posta bağlantısı |

## Klasör yapısı (MVC)

```
HavuzArac/
├── Controllers/          C — istekleri karşılar, yetkiyi denetler, modeli görünüme verir
│   ├── HesapController       giriş, kayıt, çıkış, şifre değiştirme, şifremi unuttum
│   ├── PanelController       ana sayfa (+ AJAX uyarılar)
│   ├── TakvimController      rotasyon takvimi, takas, uzatma (+ AJAX hafta yükleme)
│   ├── TutanakController     tutanak CRUD, onay (AJAX), düzeltme, fotoğraf
│   ├── MusaitsizlikController müsaitsizlik CRUD (ekle/sil AJAX)
│   ├── AracController        araç CRUD (yönetici)
│   └── KullaniciController   kullanıcı CRUD (yönetici)
├── Models/               M
│   ├── Varliklar/            veritabanından ÜRETİLEN varlık sınıfları (elle yazılmadı)
│   ├── Formlar/              form modelleri (ViewModel) ve doğrulama kuralları
│   └── Gorunum/              sayfaya özel görünüm modelleri
├── Views/                V — Razor (.cshtml) görünümleri; _Layout ortak şablon
├── Data/                 HavuzAracContext (üretilen) + HavuzAracContext.Ek.cs (elle eklenen ayar)
├── Servisler/            iş kuralları: rotasyon, tutanak, panel, oturum, şifre, şifre sıfırlama, e-posta
├── Altyapi/              Türkiye saati, roller, etiketler, yardımcılar
└── wwwroot/js/           sayfa betikleri (jQuery + AJAX)
veritabani/               şema, tohum verisi, model üretme ve veri aktarma betikleri
testler/                  uçtan uca HTTP testleri
```

## Veritabanı (önce tasarım, sonra model)

Kodda **migration yoktur**. Sıra:

1. `veritabani/01-sema.sql` — tablolar, ilişkiler, CHECK kısıtları, indeksler
2. `veritabani/02-tohum.sql` — roller, ekip üyeleri, araç
3. `veritabani/modelleri-uret.ps1` — `dotnet ef dbcontext scaffold` ile
   `Models/Varliklar/*.cs` ve `Data/HavuzAracContext.cs` veritabanından üretilir
4. (isteğe bağlı) `veritabani/03-gercek-veri-aktar.ps1` — canlı uygulamanın
   yedeğindeki takvim, tutanak ve fotoğrafları aktarır. Canlıda sonradan olan
   devirler `-Esitle` ile getirilir: yalnızca eksik tutanaklar eklenir, değişen
   haftalar güncellenir, hiçbir şey silinmez (`-Dene` önce ne değişeceğini gösterir)
5. `veritabani/04-sifre-sifirlama.sql` — 01'i daha önce çalıştırmış bir
   veritabanına sonradan eklenen `SifreSifirlama` tablosunu ekler (sonra 3. adım tekrarlanır)

```mermaid
erDiagram
    Rol ||--o{ Kullanici : "rol"
    Kullanici ||--o{ Atama : "planlanan sürücü"
    Kullanici |o--o{ Atama : "fiili sürücü"
    Atama |o--o| Atama : "takas"
    Kullanici ||--o{ Musaitsizlik : "müsait değil"
    Arac ||--o{ Tutanak : "araç"
    Atama ||--o{ Tutanak : "hafta"
    Kullanici |o--o{ Tutanak : "devreden"
    Kullanici ||--o{ Tutanak : "devralan"
    Kullanici ||--o{ Tutanak : "oluşturan"
    Tutanak |o--o{ Tutanak : "düzeltir"
    Tutanak ||--o{ Fotograf : "fotoğraf"
    Kullanici ||--o{ SifreSifirlama : "sıfırlama bağlantısı"

    Rol { tinyint Id PK
          varchar Kod UK
          nvarchar Ad }
    Kullanici { int Id PK
                nvarchar AdSoyad
                nvarchar Eposta UK
                nvarchar SifreHash
                tinyint RolId FK
                tinyint RotasyonSirasi
                bit Aktif }
    Arac { int Id PK
           nvarchar Plaka UK
           nvarchar MarkaModel
           int GuncelKm
           bit Aktif }
    Atama { int Id PK
            datetime2 HaftaBaslangic UK
            datetime2 HaftaBitis
            int PlanlananSurucuId FK
            int FiiliSurucuId FK
            varchar Durum
            int TakasAtamaId FK }
    Musaitsizlik { int Id PK
                   int KullaniciId FK
                   date BaslangicTarihi
                   date BitisTarihi
                   varchar Neden }
    Tutanak { int Id PK
              int TutanakNo UK
              varchar Tip
              int AtamaId FK
              int DevredenId FK
              int DevralanId FK
              int Km
              varchar Durum
              int DuzeltilenTutanakId FK }
    Fotograf { int Id PK
               int TutanakId FK
               varchar Konum
               varbinary Icerik
               char Sha256 }
    SifreSifirlama { int Id PK
                     int KullaniciId FK
                     char AnahtarOzeti UK
                     datetime2 SonGecerlilik
                     datetime2 KullanimTarihi }
```

İş kurallarının bir kısmını veritabanı kendisi korur: en fazla bir aktif araç
(filtreli tekil indeks), tamamlanmış tutanakta iki tarafın onayı, hasar
işaretliyse açıklama zorunluluğu, kişinin aracı kendine devredememesi vb.

## Roller ve yetkiler

Bütün sayfalar varsayılan olarak giriş ister (`AuthorizeFilter` genel filtre);
giriş/kayıt gibi birkaç eylem `[AllowAnonymous]` ile açıkça işaretlidir. Yetki
yalnızca menüde gizlenmez, **sunucuda** denetlenir: adres çubuğuna yazılan
yetkisiz bir adres "Erişim reddedildi" sayfasına, AJAX isteği 403'e düşer.

| | Filo yöneticisi | Sürücü | İzleyici |
|---|:-:|:-:|:-:|
| Panel, takvim, tutanakları görme | ✓ | ✓ | ✓ |
| Tutanak açma / düzenleme / onaylama | ✓ | kendi devri | – |
| Müsaitsizlik | herkesinki | kendisininki | – |
| Takas, takvimi uzatma, düzeltme tutanağı | ✓ | – | – |
| Araç ve kullanıcı yönetimi | ✓ | – | – |

Kayıt olan her yeni kullanıcı **İzleyici** başlar; sürücü yetkisini filo
yöneticisi verir. Her istekte kullanıcı veritabanından yeniden okunur: pasife
alınan kişinin açık oturumu bir sonraki tıklamada düşer, rolü değişenin yetkisi
hemen güncellenir. Şifre değişince (şifre değiştirme ya da sıfırlama) o hesabın
başka cihazlarda açık kalmış oturumları da kapanır. Bütün POST istekleri CSRF
jetonu ister (AJAX dahil).

**Şifremi unuttum:** bağlantıdaki anahtar 256 bit rastgeledir; veritabanında
yalnızca SHA-256 özeti tutulur. Bağlantı 30 dakika geçerlidir ve bir kez
kullanılabilir. Kayıtlı ve kayıtsız e-posta için aynı cevap verilir (hangi
adreslerin kayıtlı olduğu öğrenilemez); aynı IP'den 15 dakikada en fazla 10,
aynı kullanıcıya en fazla 3 istek kabul edilir.

## JavaScript, jQuery ve AJAX senaryoları

| Sayfa | Senaryo |
|---|---|
| Kayıt ol, şifre sıfırla/değiştir | E-posta yazılırken AJAX ile "kayıtlı mı" denetimi (kayıt); şifre gücü göstergesi (DOM) |
| Panel | Uyarılar 2 dakikada bir AJAX ile yenilenir (sekme görünürken) |
| Takvim | "Önceki / sonraki 8 hafta" AJAX ile tabloya eklenir; takas formunda aynı hafta iki kez seçilemez, seçim özeti yazılır (DOM) |
| Tutanak formu | Hafta seçilince devreden/devralan/son km AJAX ile gelir; km farkı anlık hesaplanır; hasar alanı aç/kapa; fotoğraflar yüklemeden önce `<canvas>` ile küçültülür |
| Tutanak detay | "Onayla" AJAX ile; sayfa yenilenmeden durum rozeti ve onay bilgisi güncellenir |
| Tutanak listesi | Yazılan metne ve "yalnızca onay bekleyenler" anahtarına göre sunucuya gitmeden süzme (DOM) |
| Müsaitsizlik | Ekleme ve silme AJAX ile; sunucunun döndürdüğü satır tabloya eklenir, gün sayısı anlık hesaplanır |
| Kullanıcı formu | Rol İzleyici seçilince rotasyon sırası alanı gizlenir |

## Yerelde çalıştırma

Gerekenler: .NET 10 SDK, Azure CLI (`az login`), veritabanında yetkili bir Entra hesabı.

```powershell
cd HavuzArac
dotnet user-secrets set "Tohum:BaslangicSifresi" "<ekip üyelerinin ilk şifresi>"
$env:AZURE_TENANT_ID = "<Entra kiracı kimliği>"
dotnet run
```

Bağlantı dizesi `appsettings.json` içindedir ve şifre taşımaz
(`Authentication=Active Directory Default`): yerelde `az login` hesabı,
Azure'da uygulamanın Managed Identity'si kullanılır.

Tohum verisindeki kişilerin şifresi boştur; uygulama ilk açılışta
`Tohum:BaslangicSifresi` değerinden özetini üretir. Bu değer depoda değil,
yerelde *user-secrets*, Azure'da uygulama ayarında tutulur.

**Saat kaydırma (yalnızca geliştirme):** tutanak ancak hafta başlamadan 24 saat
önce açılabilir. Akışı beklemeden denemek için
`$env:Gelistirme__SaatKaydirmaSaat = "48"` gibi bir değerle uygulamanın saati
ileri alınabilir. Canlı ortamda bu ayar yok sayılır.

## Testler

`testler/` klasöründeki betikler çalışan uygulamaya gerçek HTTP istekleri atar:

- `duman-testi.ps1` — bütün sayfalar, roller, yetkisiz erişim, CSRF, AJAX uçları, araç/kullanıcı/müsaitsizlik CRUD
- `tutanak-testi.ps1` — tutanak oluştur → sil → düzenle → AJAX onay → düzeltme akışı;
  sıradaki devri, tarafları ve km'yi veritabanından seçer, gereken saat kaydırmasını yazar
  ve yalnızca kendi açtığı kayıtları siler
- `sifre-sifirlama-testi.ps1` — şifremi unuttum: bilgi sızdırmama, geçersiz/süresi dolmuş/kullanılmış bağlantı, yeni şifre, eski oturumun kapanması

Eklenen test kayıtları betiklerin sonunda silinir.
