<#
  Devir tutanağı akışının uçtan uca testi (PowerShell 7):
    oluştur (doğrulama hataları dahil) → sil → yeniden oluştur → düzenle
    → karşı taraf AJAX ile onaylar (aracın km'si güncellenir) → yönetici düzeltme tutanağı açar

  Senaryo, 15 numaralı tutanaktan sonraki devri kullanır: 07.12.2026 haftası,
  Muhammet (devreden) → Bekir (devralan); Seydi taraf olmayan sürücü, Serdar yönetici.
  Tutanak ancak hafta başlamadan 24 saat önce açılabildiği için uygulama, geliştirme
  ortamında saati ileri alınarak çalıştırılmalıdır:

    $env:Gelistirme__SaatKaydirmaSaat = '<uygulama saati 07.12.2026 18:00 sonrasına düşecek kadar saat>'
    dotnet run --project HavuzArac

  Test bittiğinde (hata olsa da) 15'ten sonraki tutanaklar SQL ile silinir ve aracın
  km'si 28000'e döndürülür. Sorgular için `az login` gerekir.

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
foreach ($ad in $renkler.Keys) { [void](TestFotografi $ad $renkler[$ad]) }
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
function Sql([string]$sorgu) {
    $tok = az account get-access-token --tenant $Kiraci --resource https://database.windows.net/ --query accessToken -o tsv
    $cn = [System.Data.SqlClient.SqlConnection]::new("Server=tcp:$Sunucu,1433;Database=havuzarac;Encrypt=True;Connect Timeout=60")
    $cn.AccessToken = $tok; $cn.Open()
    try { $k = $cn.CreateCommand(); $k.CommandText = $sorgu; $t = [System.Data.DataTable]::new(); $t.Load($k.ExecuteReader()); return , $t } finally { $cn.Close() }
}
function TemelForm([string]$jeton, [int]$atama, [int]$km) {
    $f = @{
        __RequestVerificationToken = $jeton; 'Form.AtamaId' = "$atama"; 'Form.DevirTarihi' = '2026-12-07T18:30'
        'Form.Km' = "$km"; 'Form.YakitSeviyesi' = 'Yarim'; 'Form.TemizlikDurumu' = 'Normal'
        'Form.HasarVarMi' = 'true'; 'Form.HasarAciklama' = 'Arka tamponda çizik (test)'; 'Form.Notlar' = 'duman testi'
    }
    foreach ($k in 'on', 'arka', 'sol', 'sag', 'km-gostergesi', 'yakit-gostergesi', 'hasar') { $f["foto_$k"] = Get-Item (Join-Path $fotoKlasoru "$k.jpg") }
    return $f
}

$sahte = Join-Path $fotoKlasoru 'sahte.jpg'
Set-Content -Path $sahte -Value 'bu bir resim degil' -NoNewline

$muhammet = Giris 'muhammet.duzenli@dtechcloud.com'   # devreden
$bekir    = Giris 'bekir.bilgin@dtechcloud.com'       # devralan
$seydi    = Giris 'seydi.ciplak@dtechcloud.com'       # taraf değil
$serdar   = Giris 'serdar.koc@dtechcloud.com'         # yönetici

try {
    Write-Host "`n[oluşturma ve doğrulama]"
    $c = Iste $muhammet '/Tutanak/Olustur'
    Kontrol 'devreden için form açılır' ($c.StatusCode -eq 200) "$($c.StatusCode) $(Yer $c)"
    $atama = 17
    Kontrol "form 07.12 haftasını (Atama 17) seçili getirir" ($c.Content -match 'selected="selected" value="17"|value="17" selected') ''
    $j = Jeton $c.Content

    $c = Iste $muhammet "/Tutanak/Baglam?atamaId=$atama" 'GET' $null $AJAX
    $b = $c.Content | ConvertFrom-Json
    Kontrol 'AJAX bağlam: Muhammet → Bekir, son km 28000' ($b.devreden -like 'Muhammet*' -and $b.devralan -like 'Bekir*' -and $b.sonKm -eq 28000 -and $b.olusturabilir) $c.Content

    $f = TemelForm $j $atama 27000
    $f.Remove('foto_sol')
    $c = Gonder $muhammet '/Tutanak/Olustur' $f
    Kontrol 'düşük km ve eksik foto reddedilir' ($c.StatusCode -eq 200 -and $c.Content -like '*az olamaz*' -and $c.Content -like '*Sol fotoğrafı zorunludur*') "$($c.StatusCode)"

    $f = TemelForm $j $atama 28350
    $f['foto_on'] = Get-Item $sahte
    $c = Gonder $muhammet '/Tutanak/Olustur' $f
    Kontrol 'resim olmayan dosya içeriğinden yakalanır' ($c.StatusCode -eq 200 -and $c.Content -like '*yalnızca JPEG*') "$($c.StatusCode)"

    Copy-Item (Join-Path $fotoKlasoru 'on.jpg') (Join-Path $fotoKlasoru 'on-kopya.jpg') -Force
    $f = TemelForm $j $atama 28350
    $f['foto_sag'] = Get-Item (Join-Path $fotoKlasoru 'on-kopya.jpg')
    $c = Gonder $muhammet '/Tutanak/Olustur' $f
    Kontrol 'aynı fotoğraf iki konuma yüklenemez (SHA-256)' ($c.StatusCode -eq 200 -and $c.Content -like '*Aynı fotoğraf birden çok yere*') "$($c.StatusCode)"

    $f = TemelForm $j $atama 28350
    $f['Form.YakitSeviyesi'] = 'Yuzde90'
    $c = Gonder $muhammet '/Tutanak/Olustur' $f
    Kontrol 'listede olmayan yakıt değeri reddedilir (500 değil)' ($c.StatusCode -eq 200 -and $c.Content -like '*Geçersiz yakıt*') "$($c.StatusCode)"

    $c = Iste $seydi '/Tutanak/Olustur'
    $c = Gonder $seydi '/Tutanak/Olustur' (TemelForm (Jeton $c.Content) $atama 28350)
    Kontrol 'taraf olmayan sürücü tutanak açamaz' (Reddedildi $c) "$($c.StatusCode) $(Yer $c)"

    $c = Gonder $muhammet '/Tutanak/Olustur' (TemelForm $j $atama 28350)
    Kontrol 'geçerli tutanak kaydedilir' ($c.StatusCode -eq 302 -and (Yer $c) -like '*/Tutanak/Detay/*') "$($c.StatusCode) $(Yer $c)"
    $id = [int]((Yer $c) -replace '.*/', '')
    $t = Sql "SELECT TutanakNo, Durum, DevredenOnayTarihi, DevralanOnayTarihi, (SELECT COUNT(*) FROM dbo.Fotograf WHERE TutanakId=$id) Foto FROM dbo.Tutanak WHERE Id=$id"
    Kontrol "#$($t.Rows[0].TutanakNo) onay bekliyor, devreden onayı otomatik, 7 foto" ($t.Rows[0].Durum -eq 'OnayBekliyor' -and $t.Rows[0].DevredenOnayTarihi -isnot [DBNull] -and $t.Rows[0].DevralanOnayTarihi -is [DBNull] -and $t.Rows[0].Foto -eq 7) ($t | Out-String)

    Write-Host "`n[silme: onay beklerken oluşturan silebilir]"
    $c = Iste $bekir "/Tutanak/Sil/$id"
    Kontrol 'devralan silme sayfasına giremez' (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $muhammet "/Tutanak/Sil/$id"
    $c = Iste $muhammet "/Tutanak/Sil/$id" 'POST' @{ __RequestVerificationToken = (Jeton $c.Content) }
    $kalan = (Sql "SELECT COUNT(*) n FROM dbo.Fotograf WHERE TutanakId=$id").Rows[0].n
    Kontrol 'oluşturan sildi, fotoğraflar da silindi (CASCADE)' ($c.StatusCode -eq 302 -and $kalan -eq 0) "$($c.StatusCode) foto:$kalan"

    $c = Gonder $muhammet '/Tutanak/Olustur' (TemelForm $j $atama 28350)
    $id = [int]((Yer $c) -replace '.*/', '')
    Kontrol 'yeniden oluşturuldu' ($c.StatusCode -eq 302 -and $id -gt 0)

    $c = Iste $seydi '/Tutanak/Olustur'
    Kontrol 'bekleyen varken yeni tutanak açılmaz' ($c.StatusCode -eq 302 -and (Yer $c) -like "*/Tutanak/Detay/$id") "$($c.StatusCode) $(Yer $c)"

    Write-Host "`n[düzenleme]"
    $c = Iste $muhammet "/Tutanak/Duzenle/$id"
    Kontrol 'oluşturan düzenleme formunu açar' ($c.StatusCode -eq 200)
    $onEski = (Sql "SELECT Id FROM dbo.Fotograf WHERE TutanakId=$id AND Konum='on'").Rows[0].Id
    $f = @{ __RequestVerificationToken = (Jeton $c.Content); 'Form.Id' = "$id"; 'Form.AtamaId' = "$atama"; 'Form.DevirTarihi' = '2026-12-07T18:30'
            'Form.Km' = '28400'; 'Form.YakitSeviyesi' = 'UcCeyrek'; 'Form.TemizlikDurumu' = 'Temiz'; 'Form.HasarVarMi' = 'false'
            foto_on = Get-Item (Join-Path $fotoKlasoru 'yeni-on.jpg') }
    $c = Gonder $muhammet "/Tutanak/Duzenle/$id" $f
    $t = Sql "SELECT Km, YakitSeviyesi, HasarVarMi, HasarAciklama, (SELECT COUNT(*) FROM dbo.Fotograf WHERE TutanakId=$id) Foto, (SELECT Id FROM dbo.Fotograf WHERE TutanakId=$id AND Konum='on') OnId FROM dbo.Tutanak WHERE Id=$id"
    Kontrol 'düzenleme: km 28400, hasar ve hasar fotoğrafı kalktı, ön foto yenilendi, toplam 6' ($c.StatusCode -eq 302 -and $t.Rows[0].Km -eq 28400 -and -not $t.Rows[0].HasarVarMi -and $t.Rows[0].HasarAciklama -is [DBNull] -and $t.Rows[0].Foto -eq 6 -and $t.Rows[0].OnId -ne $onEski) "$($c.StatusCode) $($t | Out-String)"

    Write-Host "`n[onay (AJAX)]"
    $c = Iste $muhammet "/Tutanak/Detay/$id"
    $basl = $AJAX + @{ RequestVerificationToken = (Jeton $c.Content) }
    $c = Iste $muhammet "/Tutanak/Onayla/$id" 'POST' $null $basl
    Kontrol 'devreden ikinci kez onaylayamaz' ($c.StatusCode -eq 400) "$($c.StatusCode) $($c.Content)"
    $c = Iste $seydi "/Tutanak/Detay/$id"
    $c = Iste $seydi "/Tutanak/Onayla/$id" 'POST' $null ($AJAX + @{ RequestVerificationToken = (Jeton $c.Content) })
    Kontrol 'taraf olmayan onaylayamaz' ($c.StatusCode -eq 400) "$($c.StatusCode)"
    $c = Iste $bekir '/Panel/Uyarilar' 'GET' $null $AJAX
    Kontrol 'devralanın panelinde onay uyarısı' ($c.Content -like "*Tutanak/Detay/$id*") ''
    $c = Iste $bekir "/Tutanak/Detay/$id"
    Kontrol 'devralan detayda Onayla düğmesini görür' ($c.Content -like '*Onayla*')
    $c = Iste $bekir "/Tutanak/Onayla/$id" 'POST' $null ($AJAX + @{ RequestVerificationToken = (Jeton $c.Content) })
    $o = $c.Content | ConvertFrom-Json
    Kontrol 'devralan onayı → tamamlandı (JSON)' ($c.StatusCode -eq 200 -and $o.tamamlandi -and $o.durum -eq 'Tamamlandi') $c.Content
    $km = (Sql 'SELECT GuncelKm FROM dbo.Arac WHERE Id=1').Rows[0].GuncelKm
    Kontrol 'aracın km''si 28400 oldu' ($km -eq 28400) "$km"

    $c = Iste $muhammet "/Tutanak/Duzenle/$id"
    Kontrol 'tamamlanan tutanak düzenlenemez' (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $serdar "/Tutanak/Duzenle/$id"
    Kontrol 'yönetici de düzenleyemez (yalnızca düzeltme)' (Reddedildi $c) "$($c.StatusCode)"

    Write-Host "`n[düzeltme (yönetici)]"
    $c = Iste $bekir "/Tutanak/Duzeltme/$id"
    Kontrol 'sürücü düzeltme açamaz' (Reddedildi $c) "$($c.StatusCode)"
    $c = Iste $serdar "/Tutanak/Duzeltme/$id"
    Kontrol 'yönetici düzeltme formu' ($c.StatusCode -eq 200)
    $f = @{ __RequestVerificationToken = (Jeton $c.Content); 'Form.Id' = "$id"; 'Form.AtamaId' = "$atama"; 'Form.Km' = '28420'
            'Form.YakitSeviyesi' = 'UcCeyrek'; 'Form.TemizlikDurumu' = 'Temiz'; 'Form.HasarVarMi' = 'false' }
    $c = Gonder $serdar "/Tutanak/Duzeltme/$id" $f
    Kontrol 'gerekçesiz düzeltme reddedilir' ($c.StatusCode -eq 200 -and $c.Content -like '*gerekçesini*') "$($c.StatusCode)"
    $f['Form.DuzeltmeGerekcesi'] = 'Km göstergesi yanlış okunmuş (test)'
    $c = Gonder $serdar "/Tutanak/Duzeltme/$id" $f
    $t = Sql "SELECT d.TutanakNo, d.Durum, d.Km, a.GuncelKm FROM dbo.Tutanak d CROSS JOIN dbo.Arac a WHERE d.DuzeltilenTutanakId=$id AND a.Id=1"
    Kontrol 'düzeltme tutanağı açıldı, aracın km''si 28420' ($c.StatusCode -eq 302 -and $t.Rows.Count -eq 1 -and $t.Rows[0].Durum -eq 'Tamamlandi' -and $t.Rows[0].GuncelKm -eq 28420) "$($c.StatusCode) $($t | Out-String)"
    $c = Iste $seydi "/Tutanak/Detay/$id"
    Kontrol 'detayda düzeltilmiş km görünür' ($c.StatusCode -eq 200 -and $c.Content -like '*28.420*') ''
    $c = Iste $seydi '/Tutanak'
    Kontrol 'listede 17 kayıt' (([regex]::Matches($c.Content, '/Tutanak/Detay/(\d+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique).Count -eq 17)
}
finally {
    Write-Host "`n[temizlik]"
    $t = Sql @'
SET XACT_ABORT ON;
BEGIN TRAN;
DELETE FROM dbo.Tutanak WHERE TutanakNo > 15 AND Tip = 'Duzeltme';
DELETE FROM dbo.Tutanak WHERE TutanakNo > 15;
UPDATE dbo.Arac SET GuncelKm = 28000 WHERE Id = 1;
COMMIT;
SELECT (SELECT COUNT(*) FROM dbo.Tutanak) Tutanak, (SELECT COUNT(*) FROM dbo.Fotograf) Foto, (SELECT GuncelKm FROM dbo.Arac WHERE Id=1) Km;
'@
    Write-Host "  $($t | Format-Table -AutoSize | Out-String)"
    Remove-Item $fotoKlasoru -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host "hata sayısı: $script:hata"
