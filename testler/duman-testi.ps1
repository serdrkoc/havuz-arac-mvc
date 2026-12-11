<#
  Duman testi: sayfalar, roller, yetkisiz erişim, CSRF, AJAX uçları ve CRUD.
  Çalışan uygulamaya gerçek HTTP istekleri atar (PowerShell 7).

  Ne denenir:
    • Girişsiz: her sayfa giriş ekranına yönlenir, AJAX 401 alır, CSRF jetonsuz POST 400 alır
    • Filo yöneticisi: bütün sayfalar, AJAX uçları, Araç ve Kullanıcı CRUD, Müsaitsizlik AJAX ekle/sil
    • Sürücü ve İzleyici: yetkisi olmayan sayfalar reddedilir (403 / Erişim reddedildi)
    • Kayıt ol → İzleyici; yönetici pasife alınca açık oturum bir sonraki istekte düşer

  Testin eklediği kayıtlar (deneme aracı, deneme kişisi, müsaitsizlik) test sonunda silinir.

  Kullanım:
    $env:HAVUZ_TEST_SIFRESI = '<ekip üyelerinin başlangıç şifresi>'
    .\testler\duman-testi.ps1 -Taban http://localhost:5080
#>
param(
    [string]$Taban = 'http://localhost:5080',
    [string]$Sifre = $env:HAVUZ_TEST_SIFRESI
)
$ErrorActionPreference = 'Stop'
if (-not $Sifre) { throw 'Başlangıç şifresini -Sifre ya da HAVUZ_TEST_SIFRESI ile verin.' }
$sifre = $Sifre
$script:hata = 0
$AJAX = @{ 'X-Requested-With' = 'XMLHttpRequest' }

function Iste($oturum, [string]$yol, [string]$yontem = 'GET', $govde = $null, [hashtable]$basliklar = @{}) {
    $p = @{ Uri = "$Taban$yol"; Method = $yontem; MaximumRedirection = 0; SkipHttpErrorCheck = $true; Headers = $basliklar }
    if ($oturum) { $p.WebSession = $oturum }
    if ($null -ne $govde) { $p.Body = $govde }
    # PS 7: MaximumRedirection 0 iken 302 cevabı döner AMA bir de hata yazar
    if ($oturum) { $oturum.Headers.Clear() }   # oturum önceki isteklerin başlıklarını saklar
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
function Giris([string]$eposta, [string]$parola) {
    $o = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    $sayfa = Iste $o '/Hesap/Giris'
    $c = Iste $o '/Hesap/Giris' 'POST' @{ Eposta = $eposta; Sifre = $parola; __RequestVerificationToken = (Jeton $sayfa.Content) }
    return @{ Oturum = $o; Cevap = $c }
}
function JetonAl($o) { Jeton (Iste $o '/Panel').Content }
function Reddedildi($c) { $c.StatusCode -eq 403 -or ($c.StatusCode -eq 302 -and (Yer $c) -like '*ErisimReddedildi*') }

# ---------------------------------------------------------------- anonim
Write-Host "`n[anonim]"
$c = Iste $null '/'
Kontrol 'kök → giriş sayfasına yönlenir' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Hesap/Giris*') "$($c.StatusCode) $(Yer $c)"
$c = Iste $null '/Arac'
Kontrol 'Araçlar girişsiz açılmaz' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Hesap/Giris*') "$($c.StatusCode)"
$c = Iste $null '/Panel/Uyarilar' 'GET' $null $AJAX
Kontrol 'AJAX girişsiz → 401' ($c.StatusCode -eq 401) "$($c.StatusCode)"
$c = Iste $null '/Hesap/Giris'
Kontrol 'giriş sayfası 200' ($c.StatusCode -eq 200)
$c = Iste $null '/Hesap/Kayit'
Kontrol 'kayıt sayfası 200' ($c.StatusCode -eq 200)
$c = Iste $null '/Hesap/EpostaKontrol?eposta=muhammet.duzenli@dtechcloud.com'
Kontrol 'AJAX e-posta kontrolü: kayıtlı' (($c.Content | ConvertFrom-Json).uygun -eq $false) $c.Content
$c = Iste $null '/Hesap/EpostaKontrol?eposta=kimse@ornek.com'
Kontrol 'AJAX e-posta kontrolü: boş' (($c.Content | ConvertFrom-Json).uygun -eq $true) $c.Content
$c = Iste $null '/Hesap/Giris' 'POST' @{ Eposta = 'serdar.koc@dtechcloud.com'; Sifre = $sifre }
Kontrol 'jetonsuz POST → 400 (CSRF)' ($c.StatusCode -eq 400) "$($c.StatusCode)"
$g = Giris 'serdar.koc@dtechcloud.com' 'yanlis-sifre'
Kontrol 'yanlış şifre reddedilir' ($g.Cevap.StatusCode -eq 200 -and $g.Cevap.Content -like '*hatalı*') "$($g.Cevap.StatusCode)"
$c = Iste $null '/olmayan-sayfa'
Kontrol 'olmayan sayfa → 404 sayfası' ($c.StatusCode -eq 404 -and $c.Content -like '*404*') "$($c.StatusCode)"

# ---------------------------------------------------------------- yönetici
Write-Host "`n[filo yöneticisi: Serdar]"
$g = Giris 'serdar.koc@dtechcloud.com' $sifre
Kontrol 'giriş → panel' ($g.Cevap.StatusCode -eq 302) "$($g.Cevap.StatusCode) $(Yer $g.Cevap)"
$y = $g.Oturum
foreach ($yol in '/Panel', '/Takvim', '/Tutanak', '/Musaitsizlik', '/Arac', '/Kullanici', '/Arac/Olustur', '/Kullanici/Olustur', '/Hesap/SifreDegistir', '/Tutanak/Olustur') {
    $c = Iste $y $yol
    Kontrol "GET $yol" ($c.StatusCode -eq 200 -or ($yol -eq '/Tutanak/Olustur' -and $c.StatusCode -eq 302)) "$($c.StatusCode) $(Yer $c)"
}
$c = Iste $y '/Panel/Uyarilar' 'GET' $null $AJAX
Kontrol 'AJAX panel uyarıları' ($c.StatusCode -eq 200) "$($c.StatusCode)"
$c = Iste $y '/Takvim/Haftalar?oncesi=2026-10-05T18:00:00' 'GET' $null $AJAX
Kontrol 'AJAX önceki haftalar' ($c.StatusCode -eq 200 -and $c.Content -like '*<tr*') "$($c.StatusCode)"
$c = Iste $y '/Takvim/Haftalar?sonrasi=2026-12-28T18:00:00' 'GET' $null $AJAX
Kontrol 'AJAX sonraki haftalar' ($c.StatusCode -eq 200) "$($c.StatusCode)"

# Kayıt sayısı sabit yazılmaz: canlı şirket verisi her hafta büyür (03-gercek-veri-aktar.ps1 -Esitle).
# Bunun yerine değişmeyen kurallar denetlenir: tutanak numaraları 1'den başlar ve boşluksuz ilerler,
# her devir/açılış tutanağında altı zorunlu fotoğraf vardır (düzeltme tutanağının fotoğrafı olmaz).
$liste = (Iste $y '/Tutanak').Content
$detaylar = [regex]::Matches($liste, '/Tutanak/Detay/(\d+)') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique
$nolar = @([regex]::Matches($liste, '<td class="fw-semibold">#(\d+)</td>') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
Kontrol "tutanak listesinde $($detaylar.Count) kayıt, numaralar 1–$($nolar.Count) boşluksuz" ($detaylar.Count -gt 0 -and $nolar.Count -eq $detaylar.Count -and $nolar[-1] -eq $nolar.Count) "detay:$($detaylar.Count) no:$($nolar -join ',')"
$fotoIdleri = @()
$eksikFoto = @()
foreach ($id in $detaylar) {
    $c = Iste $y "/Tutanak/Detay/$id"
    if ($c.StatusCode -ne 200) { Kontrol "detay $id" $false "$($c.StatusCode)"; continue }
    $bu = @([regex]::Matches($c.Content, '/Tutanak/Fotograf/(\d+)') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
    if ($c.Content -cnotmatch '· Düzeltme tutanağı' -and $bu.Count -lt 6) { $eksikFoto += $id }
    $fotoIdleri += $bu
}
$fotoIdleri = $fotoIdleri | Sort-Object -Unique
Kontrol "detay sayfaları açılıyor, $($fotoIdleri.Count) fotoğraf bağlantısı (her devirde en az 6)" ($fotoIdleri.Count -gt 0 -and $eksikFoto.Count -eq 0) "eksik fotoğraflı tutanak Id: $($eksikFoto -join ',')"
$c = Iste $y "/Tutanak/Fotograf/$($fotoIdleri[0])"
Kontrol 'fotoğraf image/jpeg döner' ($c.StatusCode -eq 200 -and "$($c.Headers['Content-Type'])" -like 'image/*') "$($c.StatusCode) $($c.Headers['Content-Type'])"
$c = Iste $y "/Tutanak/Duzeltme/$($detaylar[0])"
Kontrol 'düzeltme formu (yönetici)' ($c.StatusCode -eq 200) "$($c.StatusCode)"
$c = Iste $y '/Tutanak/Detay/999999'
Kontrol 'olmayan tutanak → 404' ($c.StatusCode -eq 404) "$($c.StatusCode)"

# Müsaitsizlik: AJAX ekle + sil
$j = JetonAl $y
$basliklar = $AJAX + @{ RequestVerificationToken = $j }
$c = Iste $y '/Musaitsizlik/Ekle' 'POST' @{ BaslangicTarihi = '2027-03-01'; BitisTarihi = '2027-03-03'; Neden = 'Izin'; Aciklama = 'duman testi' } $basliklar
Kontrol 'AJAX müsaitsizlik ekle → satır HTML' ($c.StatusCode -eq 200 -and $c.Content -like '*<tr*') "$($c.StatusCode) $($c.Content)"
$mId = if ($c.Content -match 'data-id="(\d+)"') { $Matches[1] } else { $null }
$c = Iste $y '/Musaitsizlik/Ekle' 'POST' @{ BaslangicTarihi = '2027-03-05'; BitisTarihi = '2027-03-01'; Neden = 'Izin' } $basliklar
Kontrol 'AJAX hatalı tarih → 400 + hata listesi' ($c.StatusCode -eq 400 -and $c.Content -like '*hatalar*') "$($c.StatusCode) $($c.Content)"
$c = Iste $y '/Musaitsizlik/Ekle' 'POST' @{ BaslangicTarihi = '2027-03-01'; BitisTarihi = '2027-03-03'; Neden = 'Izin' } $AJAX
Kontrol 'AJAX jetonsuz → 400' ($c.StatusCode -eq 400 -and $c.Content -notlike '*hatalar*') "$($c.StatusCode)"
if ($mId) {
    $c = Iste $y "/Musaitsizlik/Duzenle/$mId"
    Kontrol 'müsaitsizlik düzenle formu' ($c.StatusCode -eq 200) "$($c.StatusCode)"
    $c = Iste $y "/Musaitsizlik/Sil/$mId" 'POST' $null $basliklar
    Kontrol 'AJAX müsaitsizlik sil' ($c.StatusCode -eq 200 -and $c.Content -like '*silindi*') "$($c.StatusCode) $($c.Content)"
} else { Kontrol 'eklenen satırda data-id' $false }

# Araç CRUD (pasif deneme aracı)
$sayfa = Iste $y '/Arac/Olustur'
$c = Iste $y '/Arac/Olustur' 'POST' @{ Plaka = '06 tst 99'; MarkaModel = 'Deneme Aracı'; ModelYili = '2020'; GuncelKm = '1000'; Aktif = 'false'; __RequestVerificationToken = (Jeton $sayfa.Content) }
Kontrol 'araç ekle → listeye döner' ($c.StatusCode -eq 302) "$($c.StatusCode)"
$liste = (Iste $y '/Arac').Content
Kontrol 'plaka normalleştirildi (06 TST 99)' ($liste -like '*06 TST 99*')
$sayfa = Iste $y '/Arac/Olustur'
$c = Iste $y '/Arac/Olustur' 'POST' @{ Plaka = '06 TST 99'; MarkaModel = 'Kopya'; GuncelKm = '0'; Aktif = 'false'; __RequestVerificationToken = (Jeton $sayfa.Content) }
Kontrol 'aynı plaka ikinci kez eklenemez' ($c.StatusCode -eq 200) "$($c.StatusCode)"
$sayfa = Iste $y '/Arac/Olustur'
$c = Iste $y '/Arac/Olustur' 'POST' @{ Plaka = 'ABC'; MarkaModel = 'x'; GuncelKm = '-5'; __RequestVerificationToken = (Jeton $sayfa.Content) }
Kontrol 'geçersiz plaka/km sunucuda reddedilir' ($c.StatusCode -eq 200 -and $c.Content -like '*biçiminde*') "$($c.StatusCode)"
$blok = [regex]::Match($liste, '06 TST 99[\s\S]{0,1500}?/Arac/Duzenle/(\d+)')
$aId = $blok.Groups[1].Value
if ($aId) {
    $sayfa = Iste $y "/Arac/Duzenle/$aId"
    $c = Iste $y "/Arac/Duzenle/$aId" 'POST' @{ Id = $aId; Plaka = '06 TST 99'; MarkaModel = 'Deneme Aracı 2'; GuncelKm = '1500'; Aktif = 'false'; __RequestVerificationToken = (Jeton $sayfa.Content) }
    Kontrol 'araç düzenle' ($c.StatusCode -eq 302 -and (Iste $y '/Arac').Content -like '*Deneme Aracı 2*') "$($c.StatusCode)"
    $sayfa = Iste $y "/Arac/Sil/$aId"
    $c = Iste $y "/Arac/Sil/$aId" 'POST' @{ __RequestVerificationToken = (Jeton $sayfa.Content) }
    Kontrol 'araç sil' ($c.StatusCode -eq 302 -and (Iste $y "/Arac/Duzenle/$aId").StatusCode -eq 404) "$($c.StatusCode)"
} else { Kontrol 'deneme aracının Idsi' $false }
$c = Iste $y '/Arac/Sil/1'
Kontrol 'tutanağı olan araç için silme engeli gösterilir' ($c.StatusCode -eq 200 -and $c.Content -notlike '*Evet, sil*') "$($c.StatusCode)"

# ------------------------------------------------------------- sürücü
Write-Host "`n[sürücü: Muhammet]"
$g = Giris 'muhammet.duzenli@dtechcloud.com' $sifre
Kontrol 'giriş' ($g.Cevap.StatusCode -eq 302)
$s = $g.Oturum
foreach ($yol in '/Panel', '/Takvim', '/Tutanak', '/Musaitsizlik') { $c = Iste $s $yol; Kontrol "GET $yol" ($c.StatusCode -eq 200) "$($c.StatusCode)" }
foreach ($yol in '/Arac', '/Kullanici', '/Arac/Olustur', "/Tutanak/Duzeltme/$($detaylar[0])") { $c = Iste $s $yol; Kontrol "$yol reddedilir" (Reddedildi $c) "$($c.StatusCode) $(Yer $c)" }
$j = JetonAl $s
$c = Iste $s '/Takvim/Uzat' 'POST' $null ($AJAX + @{ RequestVerificationToken = $j })
Kontrol 'AJAX takvim uzat → 403' ($c.StatusCode -eq 403) "$($c.StatusCode)"
# Başkası adına müsaitsizlik: KullaniciId yok sayılmalı
$c = Iste $s '/Musaitsizlik/Ekle' 'POST' @{ KullaniciId = '3'; BaslangicTarihi = '2027-04-01'; BitisTarihi = '2027-04-01'; Neden = 'Diger' } ($AJAX + @{ RequestVerificationToken = $j })
$silindi = $false
if ($c.StatusCode -eq 200 -and $c.Content -match 'data-id="(\d+)"') {
    # Kayıt Serdar'a açılmış olsaydı Muhammet onu silemezdi (403)
    $sc = Iste $s "/Musaitsizlik/Sil/$($Matches[1])" 'POST' $null ($AJAX + @{ RequestVerificationToken = $j })
    $silindi = $sc.StatusCode -eq 200
}
Kontrol 'sürücü başkası adına kayıt açamaz (kendi adına açılır)' $silindi "$($c.StatusCode)"

# ------------------------------------------------------------ izleyici
Write-Host "`n[izleyici: Barış]"
$g = Giris 'baris.ozturk@dtechcloud.com' $sifre
Kontrol 'giriş' ($g.Cevap.StatusCode -eq 302)
$i = $g.Oturum
foreach ($yol in '/Panel', '/Takvim', '/Tutanak', "/Tutanak/Detay/$($detaylar[0])") { $c = Iste $i $yol; Kontrol "GET $yol" ($c.StatusCode -eq 200) "$($c.StatusCode)" }
foreach ($yol in '/Musaitsizlik', '/Tutanak/Olustur', '/Arac', '/Kullanici') { $c = Iste $i $yol; Kontrol "$yol reddedilir" (Reddedildi $c) "$($c.StatusCode) $(Yer $c)" }
$j = JetonAl $i
$c = Iste $i "/Tutanak/Onayla/$($detaylar[0])" 'POST' $null ($AJAX + @{ RequestVerificationToken = $j })
Kontrol 'AJAX onayla → 403' ($c.StatusCode -eq 403) "$($c.StatusCode)"

# ------------------------------------------------------- kayıt + pasife alma
Write-Host "`n[kayıt ol → izleyici; yönetici pasife alınca oturum düşer]"
$o = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$sayfa = Iste $o '/Hesap/Kayit'
$c = Iste $o '/Hesap/Kayit' 'POST' @{ AdSoyad = 'Deneme Kişi'; Eposta = 'Deneme.Kisi@Ornek.com'; Sifre = 'deneme-12345'; SifreTekrar = 'deneme-12345'; __RequestVerificationToken = (Jeton $sayfa.Content) }
Kontrol 'kayıt → panel' ($c.StatusCode -eq 302) "$($c.StatusCode)"
$c = Iste $o '/Panel'
Kontrol 'yeni kullanıcı panelde, izleyici bilgisi' ($c.StatusCode -eq 200 -and $c.Content -like '*zleyici*') "$($c.StatusCode)"
$c = Iste $o '/Musaitsizlik'
Kontrol 'yeni kullanıcı müsaitsizliğe giremez' (Reddedildi $c) "$($c.StatusCode)"
$sayfa = Iste $null '/Hesap/Kayit'
$c = Iste (New-Object Microsoft.PowerShell.Commands.WebRequestSession) '/Hesap/EpostaKontrol?eposta=deneme.kisi@ornek.com'
Kontrol 'e-posta küçük harfe çevrilip kaydedildi' (($c.Content | ConvertFrom-Json).uygun -eq $false)

$kliste = (Iste $y '/Kullanici').Content
$kId = [regex]::Match($kliste, 'deneme\.kisi@ornek\.com[\s\S]{0,1500}?/Kullanici/Duzenle/(\d+)').Groups[1].Value
if ($kId) {
    $sayfa = Iste $y "/Kullanici/Duzenle/$kId"
    $c = Iste $y "/Kullanici/Duzenle/$kId" 'POST' @{ Id = $kId; AdSoyad = 'Deneme Kişi'; Eposta = 'deneme.kisi@ornek.com'; RolId = '3'; Aktif = 'false'; __RequestVerificationToken = (Jeton $sayfa.Content) }
    Kontrol 'yönetici kişiyi pasife aldı' ($c.StatusCode -eq 302) "$($c.StatusCode)"
    $c = Iste $o '/Panel'
    Kontrol 'pasif kişinin açık oturumu düştü' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Hesap/Giris*') "$($c.StatusCode) $(Yer $c)"
    $g = Giris 'deneme.kisi@ornek.com' 'deneme-12345'
    Kontrol 'pasif kişi giriş yapamaz' ($g.Cevap.StatusCode -eq 200 -and $g.Cevap.Content -like '*pasif*') "$($g.Cevap.StatusCode)"
    $sayfa = Iste $y "/Kullanici/Sil/$kId"
    $c = Iste $y "/Kullanici/Sil/$kId" 'POST' @{ __RequestVerificationToken = (Jeton $sayfa.Content) }
    Kontrol 'deneme kişisi silindi' ($c.StatusCode -eq 302 -and (Iste $y '/Kullanici').Content -notlike '*deneme.kisi*') "$($c.StatusCode)"
} else { Kontrol 'deneme kişisinin Idsi' $false }

# Kendini kilitleme koruması
$serdarId = [regex]::Match($kliste, 'serdar\.koc@dtechcloud\.com[\s\S]{0,1500}?/Kullanici/Duzenle/(\d+)').Groups[1].Value
$sayfa = Iste $y "/Kullanici/Duzenle/$serdarId"
$c = Iste $y "/Kullanici/Duzenle/$serdarId" 'POST' @{ Id = $serdarId; AdSoyad = 'Serdar Koç'; Eposta = 'serdar.koc@dtechcloud.com'; RolId = '2'; RotasyonSirasi = '3'; Aktif = 'true'; __RequestVerificationToken = (Jeton $sayfa.Content) }
Kontrol 'yönetici kendi rolünü düşüremez' ($c.StatusCode -eq 200) "$($c.StatusCode)"

# Çıkış
$j = JetonAl $y
$c = Iste $y '/Hesap/Cikis' 'POST' @{ __RequestVerificationToken = $j }
$c2 = Iste $y '/Panel'
Kontrol 'çıkış sonrası panel açılmaz' ($c.StatusCode -eq 302 -and $c2.StatusCode -eq 302) "$($c.StatusCode) $($c2.StatusCode)"

Write-Host "`nhata sayısı: $script:hata"
