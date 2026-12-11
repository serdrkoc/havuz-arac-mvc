<#
  Devir tutanağı akışının uçtan uca testi (PowerShell 7):
    oluştur (doğrulama hataları dahil) → sil → yeniden oluştur → düzenle
    → karşı taraf AJAX ile onaylar (aracın km'si güncellenir) → yönetici düzeltme tutanağı açar

  Senaryo veritabanından seçilir, çünkü canlı şirket verisi her hafta eşitlenir
  (veritabani/03-gercek-veri-aktar.ps1 -Esitle): son tamamlanan devirden sonra devir
  beklenen ilk hafta. Devreden son devrin devralanı, devralan o haftanın sürücüsüdür;
  ikisi dışında kalan bir sürücü "taraf olmayan", filo yöneticisi düzeltmeyi açandır.
  Hafta, kişiler ve km sabit yazılmaz.

  Devir zamanı ileri tarihli olamayacağı için uygulama, geliştirme ortamında saati
  ileri alınarak çalıştırılmalıdır; gereken saat test başında yazılır:

    $env:Gelistirme__SaatKaydirmaSaat = '<testin yazdığı saat>'
    dotnet run --project HavuzArac

  Test bittiğinde (hata olsa da) yalnızca testin açtığı tutanaklar SQL ile silinir ve
  aracın km'si başlangıçtaki değerine döner. Sorgular için `az login` gerekir.

  Kullanım:
    $env:HAVUZ_TEST_SIFRESI = '<ekip üyelerinin başlangıç şifresi>'
    .\testler\tutanak-testi.ps1
#>
param(
    [string]$Taban = 'http://localhost:5080',
    [string]$Sifre = $env:HAVUZ_TEST_SIFRESI,
    [string]$Sunucu = 'sql-havuz-arac-ders-swc.database.windows.net',
    [string]$Kiraci = '54799ff8-e536-46cf-ab33-5098540fd369'
)
$ErrorActionPreference = 'Stop'
if (-not $Sifre) { throw 'Başlangıç şifresini -Sifre ya da HAVUZ_TEST_SIFRESI ile verin.' }
$sifre = $Sifre
$script:hata = 0
$tr = [Globalization.CultureInfo]::GetCultureInfo('tr-TR')

function Sql([string]$sorgu) {
    $tok = az account get-access-token --tenant $Kiraci --resource https://database.windows.net/ --query accessToken -o tsv
    $cn = [System.Data.SqlClient.SqlConnection]::new("Server=tcp:$Sunucu,1433;Database=havuzarac;Encrypt=True;Connect Timeout=60")
    $cn.AccessToken = $tok; $cn.Open()
    try { $k = $cn.CreateCommand(); $k.CommandText = $sorgu; $t = [System.Data.DataTable]::new(); $t.Load($k.ExecuteReader()); return , $t } finally { $cn.Close() }
}

# ---------------------------------------------------------------- senaryo
$s = Sql @'
WITH SonDevir AS (
    SELECT TOP 1 t.DevralanId, a.HaftaBaslangic
    FROM dbo.Tutanak t JOIN dbo.Atama a ON a.Id = t.AtamaId
    WHERE t.Durum = 'Tamamlandi' AND t.Tip <> 'Duzeltme'
    ORDER BY t.DevirTarihi DESC, t.TutanakNo DESC)
SELECT TOP 1 a.Id AtamaId, a.HaftaBaslangic, s.DevralanId DevredenId, a.FiiliSurucuId DevralanId,
       (SELECT MAX(TutanakNo) FROM dbo.Tutanak) SonNo,
       (SELECT COUNT(*) FROM dbo.Tutanak) Sayi,
       (SELECT COUNT(*) FROM dbo.Tutanak WHERE Durum = 'OnayBekliyor') Bekleyen,
       (SELECT GuncelKm FROM dbo.Arac WHERE Id = 1) Km
FROM dbo.Atama a CROSS JOIN SonDevir s
WHERE a.HaftaBaslangic > s.HaftaBaslangic AND a.Durum IN ('Planlandi', 'TakasEdildi')
  AND a.FiiliSurucuId IS NOT NULL AND a.FiiliSurucuId <> s.DevralanId
  AND NOT EXISTS (SELECT 1 FROM dbo.Tutanak x WHERE x.AtamaId = a.Id AND x.Tip <> 'Duzeltme')
ORDER BY a.HaftaBaslangic
'@
if ($s.Rows.Count -ne 1) { throw 'Devir beklenen hafta bulunamadı (takvim uzatılmalı mı?).' }
$s = $s.Rows[0]
if ($s.Bekleyen -gt 0) { throw 'Onay bekleyen bir tutanak var; test ancak bekleyen tutanak yokken çalışır.' }
$atama = [int]$s.AtamaId
$sonNo = [int]$s.SonNo
$sayi  = [int]$s.Sayi
$km0   = [int]$s.Km
$devirZamani = ([datetime]$s.HaftaBaslangic).AddMinutes(30)
$devirMetni  = $devirZamani.ToString('yyyy-MM-ddTHH:mm')
function KmMetni([int]$km) { $km.ToString('N0', $tr) }

$kisiler = Sql "SELECT k.Id, k.AdSoyad, k.Eposta, r.Kod Rol FROM dbo.Kullanici k JOIN dbo.Rol r ON r.Id = k.RolId WHERE k.Aktif = 1 ORDER BY k.RotasyonSirasi"
function Kisi([scriptblock]$kosul) { @($kisiler.Rows | Where-Object $kosul)[0] }
$kDevreden = Kisi { $_.Id -eq $s.DevredenId }
$kDevralan = Kisi { $_.Id -eq $s.DevralanId }
$kTarafDegil = Kisi { $_.Rol -eq 'Surucu' -and $_.Id -notin $s.DevredenId, $s.DevralanId }
$kYonetici = Kisi { $_.Rol -eq 'FiloYoneticisi' }
# Yönetici her bekleyen tutanağı silebildiği için "oluşturan olmayan silemez" denetimi sürücüyle yapılır
$kSilemeyen = if ($kDevralan.Rol -eq 'Surucu') { $kDevralan } else { $kTarafDegil }
foreach ($k in $kDevreden, $kDevralan, $kTarafDegil, $kYonetici) { if (-not $k) { throw 'Senaryonun kişileri bulunamadı.' } }

$ad = { param($k) ($k.AdSoyad -split ' ')[0] }
$saat = [Math]::Ceiling(($devirZamani - [TimeZoneInfo]::ConvertTime([datetime]::UtcNow, [TimeZoneInfo]::FindSystemTimeZoneById('Europe/Istanbul'))).TotalHours)
Write-Host "senaryo: $($devirZamani.ToString('dd.MM.yyyy HH:mm')) devri, $(& $ad $kDevreden) → $(& $ad $kDevralan) (hafta Id $atama), son tutanak #$sonNo, km $(KmMetni $km0)"
Write-Host "taraf olmayan: $(& $ad $kTarafDegil), yönetici: $(& $ad $kYonetici)"
if ($saat -gt 0) { Write-Host "uygulama saati en az $saat saat ileri olmalı (Gelistirme__SaatKaydirmaSaat)" }

# Test fotoğrafları: gerçek fotoğraf gerekmez, her konum için küçük bir JPEG üretilir
Add-Type -AssemblyName System.Drawing
$fotoKlasoru = Join-Path ([IO.Path]::GetTempPath()) "havuz-tutanak-testi-$PID"
New-Item -ItemType Directory -Force $fotoKlasoru | Out-Null
function TestFotografi([string]$ad, [string]$renk) {
    $yol = Join-Path $fotoKlasoru "$ad.jpg"
    $bmp = [System.Drawing.Bitmap]::new(320, 240)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromName($renk))
    $g.DrawString($ad, [System.Drawing.Font]::new('Arial', 20), [System.Drawing.Brushes]::White, 10, 100)
    $g.Dispose(); $bmp.Save($yol, [System.Drawing.Imaging.ImageFormat]::Jpeg); $bmp.Dispose()
    return $yol
}
$renkler = @{ 'on' = 'SteelBlue'; 'arka' = 'IndianRed'; 'sol' = 'SeaGreen'; 'sag' = 'DarkOrange'
              'km-gostergesi' = 'SlateGray'; 'yakit-gostergesi' = 'Goldenrod'; 'hasar' = 'Firebrick'; 'yeni-on' = 'Teal' }
foreach ($r in $renkler.Keys) { [void](TestFotografi $r $renkler[$r]) }
$AJAX = @{ 'X-Requested-With' = 'XMLHttpRequest' }

function Iste($oturum, [string]$yol, [string]$yontem = 'GET', $govde = $null, [hashtable]$basliklar = @{}) {
    $p = @{ Uri = "$Taban$yol"; Method = $yontem; MaximumRedirection = 0; SkipHttpErrorCheck = $true; Headers = $basliklar }
    if ($oturum) { $p.WebSession = $oturum; $oturum.Headers.Clear() }
    if ($null -ne $govde) { $p.Body = $govde }
    $r = Invoke-WebRequest @p -ErrorAction SilentlyContinue -ErrorVariable ev
    if ($r) { return $r }
    [pscustomobject]@{ StatusCode = -1; Content = "$ev"; Headers = @{} }
}
function Gonder($oturum, [string]$yol, [hashtable]$form) {
    $oturum.Headers.Clear()
    $r = Invoke-WebRequest -Uri "$Taban$yol" -Method POST -Form $form -WebSession $oturum -MaximumRedirection 0 -SkipHttpErrorCheck -ErrorAction SilentlyContinue -ErrorVariable ev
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
function Giris([string]$eposta) {
    $o = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    $sayfa = Iste $o '/Hesap/Giris'
    $c = Iste $o '/Hesap/Giris' 'POST' @{ Eposta = $eposta; Sifre = $sifre; __RequestVerificationToken = (Jeton $sayfa.Content) }
    if ($c.StatusCode -ne 302) { throw "giriş olmadı: $eposta" }
    return $o
}
function Reddedildi($c) { $c.StatusCode -eq 403 -or ($c.StatusCode -eq 302 -and (Yer $c) -like '*ErisimReddedildi*') }
function TemelForm([string]$jeton, [int]$atama, [int]$km) {
    $f = @{
        __RequestVerificationToken = $jeton; 'Form.AtamaId' = "$atama"; 'Form.DevirTarihi' = $devirMetni
        'Form.Km' = "$km"; 'Form.YakitSeviyesi' = 'Yarim'; 'Form.TemizlikDurumu' = 'Normal'
        'Form.HasarVarMi' = 'true'; 'Form.HasarAciklama' = 'Arka tamponda çizik (test)'; 'Form.Notlar' = 'duman testi'
    }
    foreach ($k in 'on', 'arka', 'sol', 'sag', 'km-gostergesi', 'yakit-gostergesi', 'hasar') { $f["foto_$k"] = Get-Item (Join-Path $fotoKlasoru "$k.jpg") }
    return $f
}

$sahte = Join-Path $fotoKlasoru 'sahte.jpg'
Set-Content -Path $sahte -Value 'bu bir resim degil' -NoNewline

$devreden   = Giris $kDevreden.Eposta
$devralan   = Giris $kDevralan.Eposta
$tarafDegil = Giris $kTarafDegil.Eposta
$yonetici   = Giris $kYonetici.Eposta
$silemeyen  = Giris $kSilemeyen.Eposta

try {
    Write-Host "`n[oluşturma ve doğrulama]"
    $c = Iste $devreden '/Tutanak/Olustur'
    Kontrol 'devreden için form açılır' ($c.StatusCode -eq 200) "$($c.StatusCode) $(Yer $c)"
    Kontrol "form $($devirZamani.ToString('dd.MM')) haftasını (Atama $atama) seçili getirir" ($c.Content -match "selected=`"selected`" value=`"$atama`"|value=`"$atama`" selected") ''
    $j = Jeton $c.Content

    $c = Iste $devreden "/Tutanak/Baglam?atamaId=$atama" 'GET' $null $AJAX
    $b = $c.Content | ConvertFrom-Json
    Kontrol "AJAX bağlam: $(& $ad $kDevreden) → $(& $ad $kDevralan), son km $(KmMetni $km0)" ($b.devreden -like "$($kDevreden.AdSoyad)*" -and $b.devralan -like "$($kDevralan.AdSoyad)*" -and $b.sonKm -eq $km0 -and $b.olusturabilir) $c.Content

    $f = TemelForm $j $atama ($km0 - 1000)
    $f.Remove('foto_sol')
    $c = Gonder $devreden '/Tutanak/Olustur' $f
    Kontrol 'düşük km ve eksik foto reddedilir' ($c.StatusCode -eq 200 -and $c.Content -like '*az olamaz*' -and $c.Content -like '*Sol fotoğrafı zorunludur*') "$($c.StatusCode)"

    $f = TemelForm $j $atama ($km0 + 350)
    $f['foto_on'] = Get-Item $sahte
    $c = Gonder $devreden '/Tutanak/Olustur' $f
    Kontrol 'resim olmayan dosya içeriğinden yakalanır' ($c.StatusCode -eq 200 -and $c.Content -like '*yalnızca JPEG*') "$($c.StatusCode)"

    Copy-Item (Join-Path $fotoKlasoru 'on.jpg') (Join-Path $fotoKlasoru 'on-kopya.jpg') -Force
    $f = TemelForm $j $atama ($km0 + 350)
    $f['foto_sag'] = Get-Item (Join-Path $fotoKlasoru 'on-kopya.jpg')
    $c = Gonder $devreden '/Tutanak/Olustur' $f
    Kontrol 'aynı fotoğraf iki konuma yüklenemez (SHA-256)' ($c.StatusCode -eq 200 -and $c.Content -like '*Aynı fotoğraf birden çok yere*') "$($c.StatusCode)"

    $f = TemelForm $j $atama ($km0 + 350)
    $f['Form.YakitSeviyesi'] = 'Yuzde90'
    $c = Gonder $devreden '/Tutanak/Olustur' $f
    Kontrol 'listede olmayan yakıt değeri reddedilir (500 değil)' ($c.StatusCode -eq 200 -and $c.Content -like '*Geçersiz yakıt*') "$($c.StatusCode)"

    $c = Iste $tarafDegil '/Tutanak/Olustur'
    $c = Gonder $tarafDegil '/Tutanak/Olustur' (TemelForm (Jeton $c.Content) $atama ($km0 + 350))
    Kontrol 'taraf olmayan sürücü tutanak açamaz' (Reddedildi $c) "$($c.StatusCode) $(Yer $c)"

    $c = Gonder $devreden '/Tutanak/Olustur' (TemelForm $j $atama ($km0 + 350))
    Kontrol 'geçerli tutanak kaydedilir' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Tutanak/Detay/*') "$($c.StatusCode) $(Yer $c)"
    $id = [int]((Yer $c) -replace '.*/', '')
    $t = Sql "SELECT TutanakNo, Durum, DevredenOnayTarihi, DevralanOnayTarihi, (SELECT COUNT(*) FROM dbo.Fotograf WHERE TutanakId=$id) Foto FROM dbo.Tutanak WHERE Id=$id"
    Kontrol "#$($t.Rows[0].TutanakNo) onay bekliyor, devreden onayı otomatik, 7 foto" ($t.Rows[0].Durum -eq 'OnayBekliyor' -and $t.Rows[0].DevredenOnayTarihi -isnot [DBNull] -and $t.Rows[0].DevralanOnayTarihi -is [DBNull] -and $t.Rows[0].Foto -eq 7) ($t | Out-String)

    Write-Host "`n[silme: onay beklerken oluşturan silebilir]"
    $c = Iste $silemeyen "/Tutanak/Sil/$id"
    Kontrol "oluşturmayan sürücü ($(& $ad $kSilemeyen)) silme sayfasına giremez" (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $devreden "/Tutanak/Sil/$id"
    $c = Iste $devreden "/Tutanak/Sil/$id" 'POST' @{ __RequestVerificationToken = (Jeton $c.Content) }
    $kalan = (Sql "SELECT COUNT(*) n FROM dbo.Fotograf WHERE TutanakId=$id").Rows[0].n
    Kontrol 'oluşturan sildi, fotoğraflar da silindi (CASCADE)' ($c.StatusCode -eq 302 -and $kalan -eq 0) "$($c.StatusCode) foto:$kalan"

    $c = Gonder $devreden '/Tutanak/Olustur' (TemelForm $j $atama ($km0 + 350))
    $id = [int]((Yer $c) -replace '.*/', '')
    Kontrol 'yeniden oluşturuldu' ($c.StatusCode -eq 302 -and $id -gt 0)

    $c = Iste $tarafDegil '/Tutanak/Olustur'
    Kontrol 'bekleyen varken yeni tutanak açılmaz' ($c.StatusCode -eq 302 -and (Yer $c) -like "*/Tutanak/Detay/$id") "$($c.StatusCode) $(Yer $c)"

    Write-Host "`n[düzenleme]"
    $c = Iste $devreden "/Tutanak/Duzenle/$id"
    Kontrol 'oluşturan düzenleme formunu açar' ($c.StatusCode -eq 200)
    $onEski = (Sql "SELECT Id FROM dbo.Fotograf WHERE TutanakId=$id AND Konum='on'").Rows[0].Id
    $f = @{ __RequestVerificationToken = (Jeton $c.Content); 'Form.Id' = "$id"; 'Form.AtamaId' = "$atama"; 'Form.DevirTarihi' = $devirMetni
            'Form.Km' = "$($km0 + 400)"; 'Form.YakitSeviyesi' = 'UcCeyrek'; 'Form.TemizlikDurumu' = 'Temiz'; 'Form.HasarVarMi' = 'false'
            foto_on = Get-Item (Join-Path $fotoKlasoru 'yeni-on.jpg') }
    $c = Gonder $devreden "/Tutanak/Duzenle/$id" $f
    $t = Sql "SELECT Km, YakitSeviyesi, HasarVarMi, HasarAciklama, (SELECT COUNT(*) FROM dbo.Fotograf WHERE TutanakId=$id) Foto, (SELECT Id FROM dbo.Fotograf WHERE TutanakId=$id AND Konum='on') OnId FROM dbo.Tutanak WHERE Id=$id"
    Kontrol "düzenleme: km $(KmMetni ($km0 + 400)), hasar ve hasar fotoğrafı kalktı, ön foto yenilendi, toplam 6" ($c.StatusCode -eq 302 -and $t.Rows[0].Km -eq ($km0 + 400) -and -not $t.Rows[0].HasarVarMi -and $t.Rows[0].HasarAciklama -is [DBNull] -and $t.Rows[0].Foto -eq 6 -and $t.Rows[0].OnId -ne $onEski) "$($c.StatusCode) $($t | Out-String)"

    Write-Host "`n[onay (AJAX)]"
    $c = Iste $devreden "/Tutanak/Detay/$id"
    $basl = $AJAX + @{ RequestVerificationToken = (Jeton $c.Content) }
    $c = Iste $devreden "/Tutanak/Onayla/$id" 'POST' $null $basl
    Kontrol 'devreden ikinci kez onaylayamaz' ($c.StatusCode -eq 400) "$($c.StatusCode) $($c.Content)"
    $c = Iste $tarafDegil "/Tutanak/Detay/$id"
    $c = Iste $tarafDegil "/Tutanak/Onayla/$id" 'POST' $null ($AJAX + @{ RequestVerificationToken = (Jeton $c.Content) })
    Kontrol 'taraf olmayan onaylayamaz' ($c.StatusCode -eq 400) "$($c.StatusCode)"
    $c = Iste $devralan '/Panel/Uyarilar' 'GET' $null $AJAX
    Kontrol 'devralanın panelinde onay uyarısı' ($c.Content -like "*Tutanak/Detay/$id*") ''
    $c = Iste $devralan "/Tutanak/Detay/$id"
    Kontrol 'devralan detayda Onayla düğmesini görür' ($c.Content -like '*Onayla*')
    $c = Iste $devralan "/Tutanak/Onayla/$id" 'POST' $null ($AJAX + @{ RequestVerificationToken = (Jeton $c.Content) })
    $o = $c.Content | ConvertFrom-Json
    Kontrol 'devralan onayı → tamamlandı (JSON)' ($c.StatusCode -eq 200 -and $o.tamamlandi -and $o.durum -eq 'Tamamlandi') $c.Content
    $km = (Sql 'SELECT GuncelKm FROM dbo.Arac WHERE Id=1').Rows[0].GuncelKm
    Kontrol "aracın km'si $(KmMetni ($km0 + 400)) oldu" ($km -eq ($km0 + 400)) "$km"

    $c = Iste $devreden "/Tutanak/Duzenle/$id"
    Kontrol 'tamamlanan tutanak düzenlenemez' (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $yonetici "/Tutanak/Duzenle/$id"
    Kontrol 'yönetici de düzenleyemez (yalnızca düzeltme)' (Reddedildi $c) "$($c.StatusCode)"

    Write-Host "`n[düzeltme (yönetici)]"
    $c = Iste $silemeyen "/Tutanak/Duzeltme/$id"
    Kontrol 'sürücü düzeltme açamaz' (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $yonetici "/Tutanak/Duzeltme/$id"
    Kontrol 'yönetici düzeltme formu' ($c.StatusCode -eq 200)
    $f = @{ __RequestVerificationToken = (Jeton $c.Content); 'Form.Id' = "$id"; 'Form.AtamaId' = "$atama"; 'Form.Km' = "$($km0 + 420)"
            'Form.YakitSeviyesi' = 'UcCeyrek'; 'Form.TemizlikDurumu' = 'Temiz'; 'Form.HasarVarMi' = 'false' }
    $c = Gonder $yonetici "/Tutanak/Duzeltme/$id" $f
    Kontrol 'gerekçesiz düzeltme reddedilir' ($c.StatusCode -eq 200 -and $c.Content -like '*gerekçesini*') "$($c.StatusCode)"
    $f['Form.DuzeltmeGerekcesi'] = 'Km göstergesi yanlış okunmuş (test)'
    $c = Gonder $yonetici "/Tutanak/Duzeltme/$id" $f
    $t = Sql "SELECT d.TutanakNo, d.Durum, d.Km, a.GuncelKm FROM dbo.Tutanak d CROSS JOIN dbo.Arac a WHERE d.DuzeltilenTutanakId=$id AND a.Id=1"
    Kontrol "düzeltme tutanağı açıldı, aracın km'si $(KmMetni ($km0 + 420))" ($c.StatusCode -eq 302 -and $t.Rows.Count -eq 1 -and $t.Rows[0].Durum -eq 'Tamamlandi' -and $t.Rows[0].GuncelKm -eq ($km0 + 420)) "$($c.StatusCode) $($t | Out-String)"
    $c = Iste $tarafDegil "/Tutanak/Detay/$id"
    Kontrol 'detayda düzeltilmiş km görünür' ($c.StatusCode -eq 200 -and $c.Content -like "*$(KmMetni ($km0 + 420))*") ''
    $c = Iste $tarafDegil '/Tutanak'
    Kontrol "listede $($sayi + 2) kayıt" (([regex]::Matches($c.Content, '/Tutanak/Detay/(\d+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique).Count -eq ($sayi + 2))
}
finally {
    Write-Host "`n[temizlik]"
    # Yalnızca testin açtıkları: başlangıçtaki son numaradan sonrakiler
    $t = Sql @"
SET XACT_ABORT ON;
BEGIN TRAN;
DELETE FROM dbo.Tutanak WHERE TutanakNo > $sonNo AND Tip = 'Duzeltme';
DELETE FROM dbo.Tutanak WHERE TutanakNo > $sonNo;
UPDATE dbo.Arac SET GuncelKm = $km0 WHERE Id = 1;
COMMIT;
SELECT (SELECT COUNT(*) FROM dbo.Tutanak) Tutanak, (SELECT COUNT(*) FROM dbo.Fotograf) Foto, (SELECT GuncelKm FROM dbo.Arac WHERE Id=1) Km;
"@
    Write-Host "  $($t | Format-Table -AutoSize | Out-String)"
    Remove-Item $fotoKlasoru -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host "hata sayısı: $script:hata"
