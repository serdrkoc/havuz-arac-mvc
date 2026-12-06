<#
  "Şifremi unuttum" akışının uçtan uca testi (PowerShell 7).

  E-posta kutusu okunamayacağı için gönderilen bağlantının yerine test, bilinen
  bir anahtarın SHA-256 özetini SQL ile dbo.SifreSifirlama'ya yazar; gerisi
  gerçek HTTP istekleriyle denenir:
    - kayıtlı ve kayıtsız e-posta için AYNI cevap; yalnızca kayıtlıya kayıt açılır
    - yanlış / süresi dolmuş / kullanılmış bağlantı reddedilir
    - şifreler eşleşmezse form hata verir
    - yeni şifre kaydedilir: eski şifre çalışmaz, yeni şifre çalışır,
      o kullanıcının açık oturumu kapanır

  Deneme için geçici bir hesap açılır (Kayıt ol), sonunda SQL ile silinir
  (sıfırlama kayıtları da ON DELETE CASCADE ile gider). `az login` gerekir.
  Hesabın adresi example.com'dadır: bu alan adı e-posta almaz (RFC 2606),
  canlıda gönderilen sıfırlama e-postası kimseye ulaşmaz.
  Aynı IP'den 15 dakikada en fazla 10 sıfırlama isteği kabul edildiği için
  betik peş peşe çok kez çalıştırılırsa 429 alınabilir.

  Kullanım:  .\testler\sifre-sifirlama-testi.ps1 [-Taban https://havuz-arac-mvc.azurewebsites.net]
#>
param(
    [string]$Taban = 'http://localhost:5080',
    [string]$Sunucu = 'sql-havuz-arac-ders-swc.database.windows.net',
    [string]$Kiraci = '54799ff8-e536-46cf-ab33-5098540fd369'
)
$ErrorActionPreference = 'Stop'
$script:hata = 0

function Iste($oturum, [string]$yol, [string]$yontem = 'GET', $govde = $null) {
    $p = @{ Uri = "$Taban$yol"; Method = $yontem; MaximumRedirection = 0; SkipHttpErrorCheck = $true }
    if ($oturum) { $p.WebSession = $oturum; $oturum.Headers.Clear() }
    if ($null -ne $govde) { $p.Body = $govde }
    $r = Invoke-WebRequest @p -ErrorAction SilentlyContinue -ErrorVariable ev
    if ($r) { return $r }
    [pscustomobject]@{ StatusCode = -1; Content = "$ev"; Headers = @{} }
}
function Kontrol([string]$ad, [bool]$kosul, [string]$ayrinti = '') {
    if ($kosul) { Write-Host "  ok   $ad" } else { $script:hata++; Write-Host "  HATA $ad  $ayrinti" -ForegroundColor Red }
}
function Yer($c) { if ($c.Headers -and $c.Headers['Location']) { [string]$c.Headers['Location'] } else { '' } }
function Jeton($html) {
    if ($html -match 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') { return $Matches[1] }
    throw 'antiforgery jetonu bulunamadı'
}
function Oturum { New-Object Microsoft.PowerShell.Commands.WebRequestSession }
function Sql([string]$sorgu, [hashtable]$parametreler = @{}) {
    $tok = az account get-access-token --tenant $Kiraci --resource https://database.windows.net/ --query accessToken -o tsv
    $cn = [System.Data.SqlClient.SqlConnection]::new("Server=tcp:$Sunucu,1433;Database=havuzarac;Encrypt=True;Connect Timeout=90")
    $cn.AccessToken = $tok; $cn.Open()
    try {
        $k = $cn.CreateCommand(); $k.CommandText = $sorgu
        foreach ($p in $parametreler.GetEnumerator()) { [void]$k.Parameters.AddWithValue("@$($p.Key)", $p.Value) }
        $t = [System.Data.DataTable]::new(); $t.Load($k.ExecuteReader()); return , $t
    } finally { $cn.Close() }
}
function Ozet([string]$s) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($s))).ToLowerInvariant()
}
function Giris([string]$eposta, [string]$parola) {
    $o = Oturum
    $s = Iste $o '/Hesap/Giris'
    $c = Iste $o '/Hesap/Giris' 'POST' @{ Eposta = $eposta; Sifre = $parola; __RequestVerificationToken = (Jeton $s.Content) }
    return @{ Oturum = $o; Cevap = $c }
}
function SifirlamaGonder($o, [string]$anahtar, [string]$s1, [string]$s2) {
    $s = Iste $o "/Hesap/SifreSifirla?anahtar=$anahtar"
    Iste $o '/Hesap/SifreSifirla' 'POST' @{ Anahtar = $anahtar; YeniSifre = $s1; YeniSifreTekrar = $s2; __RequestVerificationToken = (Jeton $s.Content) }
}

# Sunucunun saati: Türkiye (UTC+3). Test kayıtları bu saate göre yazılır.
$TR = 'DATEADD(HOUR, 3, SYSUTCDATETIME())'
$eposta = 'sifirlama.deneme@example.com'
$eskiSifre = 'Eski-sifre-12345'
$yeniSifre = 'Yeni-sifre-67890'

try {
    Sql 'DELETE FROM dbo.Kullanici WHERE Eposta = @e' @{ e = $eposta } | Out-Null

    Write-Host "`n== Giriş sayfası"
    $c = Iste $null '/Hesap/Giris'
    Kontrol 'giriş sayfasında "Şifremi unuttum" bağlantısı var' ($c.Content -match 'href="/Hesap/SifremiUnuttum"')
    $c = Iste $null '/Hesap/SifremiUnuttum'
    Kontrol '"Şifremi unuttum" sayfası girişsiz açılır' ($c.StatusCode -eq 200 -and $c.Content -match 'Sıfırlama bağlantısı gönder')

    Write-Host "`n== Geçici hesap"
    $a = Oturum
    $s = Iste $a '/Hesap/Kayit'
    $c = Iste $a '/Hesap/Kayit' 'POST' @{ AdSoyad = 'Sıfırlama Deneme'; Eposta = $eposta; Sifre = $eskiSifre; SifreTekrar = $eskiSifre; __RequestVerificationToken = (Jeton $s.Content) }
    Kontrol 'geçici hesap açıldı (oturum A)' ($c.StatusCode -eq 302) "$($c.StatusCode)"
    $satir = (Sql 'SELECT Id FROM dbo.Kullanici WHERE Eposta = @e' @{ e = $eposta }).Rows
    if ($satir.Count -eq 0) { throw "geçici hesap açılamadı (HTTP $($c.StatusCode)); test durduruldu" }
    $kid = $satir[0].Id

    Write-Host "`n== Bağlantı isteme"
    $o = Oturum
    $s = Iste $o '/Hesap/SifremiUnuttum'
    # Türkçe klavyeyle büyük harf: "SİFİRLAMA.DENEME@EXAMPLE.COM" (noktalı İ)
    $kayitli = Iste $o '/Hesap/SifremiUnuttum' 'POST' @{ Eposta = $eposta.ToUpper([cultureinfo]'tr-TR'); __RequestVerificationToken = (Jeton $s.Content) }
    $s = Iste $o '/Hesap/SifremiUnuttum'
    $kayitsiz = Iste $o '/Hesap/SifremiUnuttum' 'POST' @{ Eposta = 'kimse.yok@example.com'; __RequestVerificationToken = (Jeton $s.Content) }
    Kontrol 'kayıtlı e-posta: giriş sayfasına döner' ($kayitli.StatusCode -eq 302 -and (Yer $kayitli) -like '*/Hesap/Giris*') "$($kayitli.StatusCode) $(Yer $kayitli)"
    Kontrol 'kayıtsız e-posta: AYNI cevap (bilgi sızmaz)' ($kayitsiz.StatusCode -eq $kayitli.StatusCode -and (Yer $kayitsiz) -eq (Yer $kayitli))
    $n = (Sql 'SELECT COUNT(*) AS n FROM dbo.SifreSifirlama WHERE KullaniciId = @k AND KullanimTarihi IS NULL' @{ k = $kid }).Rows[0].n
    Kontrol 'kayıtlı kullanıcıya sıfırlama kaydı açıldı (Türkçe büyük İ ile yazılan e-posta da bulundu)' ($n -eq 1) "kayıt: $n"
    $ham = (Sql 'SELECT TOP 1 AnahtarOzeti FROM dbo.SifreSifirlama WHERE KullaniciId = @k' @{ k = $kid }).Rows[0].AnahtarOzeti
    Kontrol 'veritabanında anahtarın kendisi değil 64 karakterlik özeti var' ($ham.Length -eq 64 -and $ham -match '^[0-9a-f]+$')
    $c = Iste $o '/Hesap/SifremiUnuttum' 'POST' @{ Eposta = 'eposta-degil'; __RequestVerificationToken = (Jeton (Iste $o '/Hesap/SifremiUnuttum').Content) }
    Kontrol 'geçersiz e-posta biçimi formda hata verir' ($c.StatusCode -eq 200 -and $c.Content -match 'Geçerli bir e-posta')

    Write-Host "`n== Bağlantıyı kullanma"
    # Bilinen anahtarlar: biri geçerli, biri süresi dolmuş. Geçerli olanın
    # oluşturma zamanı 1 dk geriye yazılır: SQL sunucusunun saati uygulamanın
    # çalıştığı makineninkinden birkaç saniye ileride olabilir.
    $gecerli = "test-gecerli-$([guid]::NewGuid().ToString('N'))"
    $eski = "test-eski-$([guid]::NewGuid().ToString('N'))"
    Sql "INSERT INTO dbo.SifreSifirlama (KullaniciId, AnahtarOzeti, OlusturmaTarihi, SonGecerlilik)
         VALUES (@k, @g, DATEADD(MINUTE, -1, $TR), DATEADD(MINUTE, 29, $TR)),
                (@k, @e, DATEADD(MINUTE, -40, $TR), DATEADD(MINUTE, -10, $TR))" @{ k = $kid; g = (Ozet $gecerli); e = (Ozet $eski) } | Out-Null

    $c = Iste $o '/Hesap/SifreSifirla?anahtar=uydurma-anahtar'
    Kontrol 'uydurma anahtar → "Bağlantı geçersiz"' ($c.StatusCode -eq 200 -and $c.Content -match 'Bağlantı geçersiz')
    $c = Iste $o "/Hesap/SifreSifirla?anahtar=$eski"
    Kontrol 'süresi dolmuş anahtar → "Bağlantı geçersiz"' ($c.Content -match 'Bağlantı geçersiz')
    $c = Iste $o "/Hesap/SifreSifirla?anahtar=$gecerli"
    Kontrol 'geçerli anahtar → yeni şifre formu, hesabın e-postası görünür' ($c.Content -match 'Yeni şifre belirle' -and $c.Content -match [regex]::Escape($eposta))
    Kontrol 'sayfa önbelleğe alınmaz, Referer sızmaz' ($c.Headers['Cache-Control'] -match 'no-store' -and $c.Headers['Referrer-Policy'] -match 'no-referrer')

    $c = SifirlamaGonder $o $gecerli $yeniSifre 'baska-sifre-1'
    Kontrol 'şifreler eşleşmezse form hata verir' ($c.StatusCode -eq 200 -and $c.Content -match 'Şifreler eşleşmiyor')
    $c = SifirlamaGonder $o $gecerli 'kisa'  'kisa'
    Kontrol '8 karakterden kısa şifre reddedilir' ($c.StatusCode -eq 200 -and $c.Content -match 'en az 8 karakter')

    $c = SifirlamaGonder $o $gecerli $yeniSifre $yeniSifre
    Kontrol 'yeni şifre kaydedildi → giriş sayfasına döner' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Hesap/Giris*') "$($c.StatusCode) $(Yer $c)"
    $c = Iste $o "/Hesap/SifreSifirla?anahtar=$gecerli"
    Kontrol 'kullanılmış anahtar ikinci kez çalışmaz' ($c.Content -match 'Bağlantı geçersiz')
    $acik = (Sql 'SELECT COUNT(*) AS n FROM dbo.SifreSifirlama WHERE KullaniciId = @k AND KullanimTarihi IS NULL' @{ k = $kid }).Rows[0].n
    Kontrol 'kullanıcının diğer açık bağlantıları da kapandı' ($acik -eq 0) "açık: $acik"

    Write-Host "`n== Sonuç"
    $c = Iste $a '/Panel'
    Kontrol 'şifre değişince eski oturum (A) kapandı' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Hesap/Giris*') "$($c.StatusCode) $(Yer $c)"
    $g = Giris $eposta $eskiSifre
    Kontrol 'eski şifreyle giriş yapılamaz' ($g.Cevap.StatusCode -eq 200 -and $g.Cevap.Content -match 'E-posta veya şifre hatalı')
    $g = Giris $eposta $yeniSifre
    Kontrol 'yeni şifreyle giriş yapılır' ($g.Cevap.StatusCode -eq 302) "$($g.Cevap.StatusCode)"
    $c = Iste $g.Oturum '/Panel'
    Kontrol 'yeni oturumla panel açılır' ($c.StatusCode -eq 200)
}
finally {
    Sql 'DELETE FROM dbo.Kullanici WHERE Eposta = @e' @{ e = $eposta } | Out-Null
    $kalan = (Sql 'SELECT (SELECT COUNT(*) FROM dbo.Kullanici WHERE Eposta = @e) + (SELECT COUNT(*) FROM dbo.SifreSifirlama s WHERE NOT EXISTS (SELECT 1 FROM dbo.Kullanici k WHERE k.Id = s.KullaniciId)) AS n' @{ e = $eposta }).Rows[0].n
    Write-Host "`nTemizlik: geçici hesap ve sıfırlama kayıtları silindi (kalan: $kalan)"
}

Write-Host ''
if ($script:hata -eq 0) { Write-Host 'BÜTÜN DENETİMLER GEÇTİ' -ForegroundColor Green } else { Write-Host "$($script:hata) DENETİM BAŞARISIZ" -ForegroundColor Red; exit 1 }
